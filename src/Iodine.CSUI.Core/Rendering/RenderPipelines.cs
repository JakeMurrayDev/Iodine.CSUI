using System.Runtime.InteropServices;

using Silk.NET.WebGPU;

namespace Iodine.CSUI.Rendering;

/// <summary>Specifies a pipeline of <see cref="RenderPipelines"/>, those a first frame needs first.</summary>
internal enum PipelineKind
{
    /// <summary>Specifies boxes and a canvas's shapes.</summary>
    Quad,

    /// <summary>Specifies glyphs and paths.</summary>
    Sprite,

    /// <summary>Specifies the red of glyphs with a coverage for each subpixel.</summary>
    SpriteRed,

    /// <summary>Specifies the green of glyphs with a coverage for each subpixel.</summary>
    SpriteGreen,

    /// <summary>Specifies the blue and the alpha of glyphs with a coverage for each subpixel.</summary>
    SpriteBlue,

    /// <summary>Specifies the edges and corners of a large box.</summary>
    LargeFrame,

    /// <summary>Specifies the inside of a large box of one color.</summary>
    LargeSolid,

    /// <summary>Specifies shadows.</summary>
    Shadow,

    /// <summary>Specifies images.</summary>
    Image,

    /// <summary>Specifies color glyphs.</summary>
    ColorSprite,

    /// <summary>Specifies the blurred box of a backdrop.</summary>
    Backdrop,

    /// <summary>Specifies the pass that shrinks what a backdrop covers.</summary>
    BlurBox,

    /// <summary>Specifies the pass that blurs what a backdrop covers, across or down.</summary>
    BlurGauss,

    /// <summary>Specifies a group of glass.</summary>
    Glass,

    /// <summary>Specifies the pass that lays what one level of a scene drew over what the levels under it did, for a blur or glass to read.</summary>
    Lay,

    /// <summary>Specifies images of colors beyond sRGB's.</summary>
    WideImage,

    /// <summary>Specifies the inside of a large box with a gradient.</summary>
    LargeGradient,

    /// <summary>Specifies the shadow of a piece of glass drawn alone.</summary>
    GlassShadow,

    /// <summary>Specifies the edge and the rim of a piece of glass drawn alone.</summary>
    GlassEdge,

    /// <summary>Specifies what is inside the rim of a piece of glass drawn alone.</summary>
    GlassMiddle,
}

/// <summary>
/// The shaders, layouts and pipelines that every renderer of one device and target format draws with. The context makes
/// them for the first renderer and keeps them as long as the device, so a second window doesn't compile them again.
/// </summary>
/// <remarks>
/// There are two sets, for scenes with continuous corners and for the others, and an app makes the one it needs. On Linux,
/// pool threads make it while the app builds its first window, whose theme says which it is. A renderer that needs a
/// pipeline sooner makes it itself, or waits for the thread already making it: it never waits for a pool that has no thread
/// to spare. Elsewhere the first scene drawn has them made. The other set follows with the first scene that needs it.
/// </remarks>
internal sealed unsafe class RenderPipelines
{
    const int Kinds = (int)PipelineKind.GlassMiddle + 1;

    readonly WebGPU _api;
    readonly Device* _device;
    readonly TextureFormat _format;
    readonly bool _subpixel, _shortcuts, _ranged;
    readonly PipelineLayout* _layout;
    readonly nint[] _made = new nint[2 * Kinds];
    readonly Lock[] _making = new Lock[2 * Kinds];
    readonly nint[] _modules = new nint[2 * ((int)Part.WideImage + 1)];
    readonly Lock _sharedLock = new();
    ShaderModule* _blurModule, _layModule;
    BindGroupLayout* _blurBindings, _intoBindings;
    PipelineLayout* _blurLayout, _layLayout;
    BindGroupLayout* _glassBindings;
    PipelineLayout* _glassLayout;
    readonly bool _ahead;
    readonly bool[] _begun = new bool[4];
    volatile bool _released, _started;

    /// <summary>Specifies the shaders that are compiled together, once with continuous corners and once without.</summary>
    enum Part
    {
        /// <summary>Specifies those of every primitive.</summary>
        Primitives,

        /// <summary>Specifies the glass's: an app without glass compiles none of them.</summary>
        Glass,

        /// <summary>Specifies those of images of colors beyond sRGB's: an app without one compiles none of them.</summary>
        WideImage,
    }

    /// <summary>Gets the layout of what every primitive reads: the globals, the primitives' buffers and the atlases.</summary>
    /// <value>The layout of bind group 0.</value>
    public BindGroupLayout* Bindings { get; }

    /// <summary>Gets the layout of an image's page.</summary>
    /// <value>The layout of bind group 1.</value>
    public BindGroupLayout* ImageBindings { get; }

    /// <summary>Initializes a new instance of the <see cref="RenderPipelines"/> class.</summary>
    /// <param name="api">The WebGPU API.</param>
    /// <param name="device">The device to make them on.</param>
    /// <param name="format">The texture format of the targets they draw into.</param>
    /// <param name="subpixel">Whether the glyph atlas has a coverage for each subpixel.</param>
    /// <param name="shortcuts">Whether pixels well inside a primitive skip what can't change them; see <see cref="Shaders"/>.</param>
    /// <param name="ranged">Whether a color drawn may lie outside 0 to 1.</param>
    /// <param name="ahead">Whether pool threads make a set once <see cref="Prepare"/> says which, rather than <see cref="Start"/>.</param>
    public RenderPipelines(WebGPU api, Device* device, TextureFormat format, bool subpixel, bool shortcuts, bool ranged, bool ahead)
    {
        _api = api;
        _device = device;
        _format = format;
        (_subpixel, _shortcuts, _ranged, _ahead) = (subpixel, shortcuts, ranged, ahead);
        for (int i = 0; i < _making.Length; i++)
        {
            _making[i] = new Lock();
        }

        var both = ShaderStage.Vertex | ShaderStage.Fragment;
        var entries = stackalloc BindGroupLayoutEntry[11];
        for (uint i = 0; i < 11; i++)
        {
            entries[i] = new BindGroupLayoutEntry { Binding = i, Visibility = both };
            if (i == 0)
            {
                entries[i].Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform };
            }
            else if (i is 4 or 7)
            {
                entries[i].Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D };
            }
            else if (i == 5)
            {
                entries[i].Visibility = ShaderStage.Fragment;
                entries[i].Sampler = new SamplerBindingLayout { Type = SamplerBindingType.Filtering };
            }
            else
            {
                entries[i].Buffer = new BufferBindingLayout { Type = BufferBindingType.ReadOnlyStorage };
            }
        }

        var bindings = new BindGroupLayoutDescriptor { EntryCount = 11, Entries = entries };
        Bindings = api.DeviceCreateBindGroupLayout(device, &bindings);
        var image = new BindGroupLayoutEntry { Binding = 0, Visibility = both, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
        var imageBindings = new BindGroupLayoutDescriptor { EntryCount = 1, Entries = &image };
        ImageBindings = api.DeviceCreateBindGroupLayout(device, &imageBindings);
        var groups = stackalloc BindGroupLayout*[2] { Bindings, ImageBindings };
        var layout = new PipelineLayoutDescriptor { BindGroupLayoutCount = 2, BindGroupLayouts = groups };
        _layout = api.DeviceCreatePipelineLayout(device, &layout);
    }

    bool Needs(PipelineKind kind) => kind switch
    {
        PipelineKind.SpriteRed or PipelineKind.SpriteGreen or PipelineKind.SpriteBlue => _subpixel,
        PipelineKind.LargeFrame or PipelineKind.LargeSolid => _shortcuts,
        _ => true,
    };

    /// <summary>Has pool threads make the pipelines any scene may need, where they do that, unless they have begun.</summary>
    /// <param name="curves">Whether the scenes to come look like having continuous corners.</param>
    public void Prepare(bool curves)
    {
        if (!Begins(curves ? 1 : 0))
        {
            return;
        }

        for (var kind = PipelineKind.Quad; kind <= PipelineKind.Backdrop; kind++)
        {
            if (Needs(kind))
            {
                Queue(kind, curves);
            }
        }
    }

    /// <summary>
    /// Has pool threads make the pipelines glass that stands alone is drawn with, where they do that, unless they have begun.
    /// The renderer asks as it takes a scene with glass, so that they are made side by side while it draws what lies under it.
    /// </summary>
    /// <param name="curves">Whether the scene has continuous corners.</param>
    public void PrepareGlass(bool curves)
    {
        if (!Begins(curves ? 3 : 2))
        {
            return;
        }

        foreach (var kind in (ReadOnlySpan<PipelineKind>)[PipelineKind.GlassEdge, PipelineKind.GlassMiddle, PipelineKind.GlassShadow])
        {
            Queue(kind, curves);
        }

        Queue(PipelineKind.BlurBox, curves: false);
        Queue(PipelineKind.BlurGauss, curves: false);
    }

    /// <summary>Determines whether pool threads are to make a set now: once, and only where they make any.</summary>
    bool Begins(int set)
    {
        ref bool begun = ref _begun[set];
        if (!_ahead || Volatile.Read(ref begun))
        {
            return false;
        }

        Volatile.Write(ref begun, true);
        return true;
    }

    void Queue(PipelineKind kind, bool curves) =>
        ThreadPool.UnsafeQueueUserWorkItem(static job => job.All.Make(job.Kind, job.Curves), (All: this, Kind: kind, Curves: curves), preferLocal: false);

    /// <summary>Makes, before the first scene is drawn, the pipelines any scene may need. Where pool threads do that, it sees that they have begun.</summary>
    /// <param name="curves">Whether the scene about to be drawn has continuous corners.</param>
    public void Start(bool curves)
    {
        Prepare(curves);
        if (_ahead || _started)
        {
            return;
        }

        _started = true;
        for (var kind = PipelineKind.Quad; kind <= PipelineKind.Backdrop; kind++)
        {
            if (Needs(kind))
            {
                Get(kind, curves);
            }
        }
    }

    /// <summary>Gets a pipeline, making it now if no thread has.</summary>
    /// <param name="kind">Which one.</param>
    /// <param name="curves">Whether what it draws, or is clipped to, has continuous corners. It draws the rest as the other does,
    /// more slowly, and is made for the first scene with such a corner.</param>
    /// <returns>The pipeline, or <see langword="null"/> once they are released.</returns>
    public RenderPipeline* Get(PipelineKind kind, bool curves)
    {
        nint made = Volatile.Read(ref _made[At(kind, curves)]);
        return (RenderPipeline*)(made != 0 ? made : Make(kind, curves));
    }

    /// <summary>Gets the pipeline of a step of a blur, making it now if there is none.</summary>
    /// <param name="kind">Which one: <see cref="PipelineKind.BlurBox"/> or <see cref="PipelineKind.BlurGauss"/>.</param>
    /// <returns>The pipeline, or <see langword="null"/> once they are released.</returns>
    public ComputePipeline* Blur(PipelineKind kind)
    {
        nint made = Volatile.Read(ref _made[At(kind, curves: false)]);
        return (ComputePipeline*)(made != 0 ? made : Make(kind, curves: false));
    }

    static bool IsBlur(PipelineKind kind) => kind is PipelineKind.BlurBox or PipelineKind.BlurGauss;

    /// <summary>Gets whether a pipeline has been made, for tests.</summary>
    /// <param name="kind">Which one.</param>
    /// <param name="curves">Whether the one with continuous corners.</param>
    /// <returns><see langword="true"/> once it has.</returns>
    internal bool Has(PipelineKind kind, bool curves) => Volatile.Read(ref _made[At(kind, curves)]) != 0;

    static int At(PipelineKind kind, bool curves) => curves ? Kinds + (int)kind : (int)kind;

    nint Make(PipelineKind kind, bool curves)
    {
        int at = At(kind, curves);
        lock (_making[at])
        {
            if (_made[at] == 0 && !_released)
            {
                Volatile.Write(ref _made[at], IsBlur(kind) ? (nint)Compute(kind == PipelineKind.BlurBox ? "cs_box" : "cs_gauss") : (nint)Create(kind, curves));
            }

            return _made[at];
        }
    }

    RenderPipeline* Create(PipelineKind kind, bool curves) => kind switch
    {
        PipelineKind.Quad => Primitive("vs_quad", "fs_quad", curves),
        PipelineKind.Sprite => Primitive("vs_sprite", "fs_sprite", curves),
        PipelineKind.SpriteRed => Primitive("vs_sprite", "fs_sprite_r", curves, ColorWriteMask.Red),
        PipelineKind.SpriteGreen => Primitive("vs_sprite", "fs_sprite_g", curves, ColorWriteMask.Green),
        PipelineKind.SpriteBlue => Primitive("vs_sprite", "fs_sprite_b", curves, ColorWriteMask.Blue | ColorWriteMask.Alpha),
        PipelineKind.Shadow => Primitive("vs_shadow", "fs_shadow", curves),
        PipelineKind.Image => Primitive("vs_image", "fs_image", curves),
        PipelineKind.ColorSprite => Primitive("vs_color_sprite", "fs_color_sprite", curves),
        PipelineKind.Backdrop => Primitive("vs_quad", "fs_backdrop", curves),
        PipelineKind.Glass => Glass("vs_glass", "fs_glass", curves),
        PipelineKind.GlassShadow => Glass("vs_glass_shadow", "fs_glass_shadow", curves),
        PipelineKind.GlassEdge => Glass("vs_glass_edge", "fs_glass_edge", curves),
        PipelineKind.GlassMiddle => Glass("vs_glass_middle", "fs_glass_middle", curves),
        PipelineKind.LargeFrame => Primitive("vs_frame", "fs_quad", curves),
        PipelineKind.LargeSolid => Primitive("vs_solid", "fs_solid", curves),
        PipelineKind.LargeGradient => Primitive("vs_gradient", "fs_gradient", curves),
        PipelineKind.WideImage => Primitive("vs_image", "fs_wide_image", Compiled(Part.WideImage, curves), _layout),
        _ => Lay(),
    };

    RenderPipeline* Glass(string vertex, string fragment, bool curves)
    {
        _ = GlassBindings;
        return Primitive(vertex, fragment, Compiled(Part.Glass, curves), _glassLayout);
    }

    RenderPipeline* Primitive(string vertex, string fragment, bool curves, ColorWriteMask writes = ColorWriteMask.All) =>
        Primitive(vertex, fragment, Compiled(Part.Primitives, curves), _layout, writes);

    /// <summary>The shaders of a part, compiled for the first pipeline that needs them.</summary>
    ShaderModule* Compiled(Part part, bool curves)
    {
        lock (_sharedLock)
        {
            ref nint module = ref _modules[2 * (int)part + (curves ? 1 : 0)];
            if (module == 0)
            {
                module = (nint)Module(part switch
                {
                    Part.Glass => curves ? Shaders.WithCurves(GlassShader.Source) : GlassShader.Source,
                    Part.WideImage => Shaders.For(_subpixel, _shortcuts, _ranged, curves) + Shaders.WideImage,
                    _ => Shaders.For(_subpixel, _shortcuts, _ranged, curves) + Shaders.LargeBox,
                });
            }

            return (ShaderModule*)module;
        }
    }

    RenderPipeline* Primitive(string vertex, string fragment, ShaderModule* module, PipelineLayout* layout, ColorWriteMask writes = ColorWriteMask.All)
    {
        var over = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add };
        var blend = new BlendState { Color = over, Alpha = over };
        var target = new ColorTargetState { Format = _format, Blend = &blend, WriteMask = writes };
        return Pipeline(module, layout, vertex, fragment, PrimitiveTopology.TriangleStrip, &target);
    }

    RenderPipeline* Lay()
    {
        var over = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add };
        var blend = new BlendState { Color = over, Alpha = over };
        var target = new ColorTargetState { Format = _format, Blend = &blend, WriteMask = ColorWriteMask.All };
        var group = ImageBindings;
        var layout = new PipelineLayoutDescriptor { BindGroupLayoutCount = 1, BindGroupLayouts = &group };
        _layLayout = _api.DeviceCreatePipelineLayout(_device, &layout);
        _layModule = Module(SceneRenderer.LaySource);
        return Pipeline(_layModule, _layLayout, "vs_full", "fs_lay", PrimitiveTopology.TriangleList, &target);
    }

    ComputePipeline* Compute(string entry)
    {
        _ = BlurBindings;
        var name = Marshal.StringToHGlobalAnsi(entry);
        var d = new ComputePipelineDescriptor { Layout = _blurLayout, Compute = new ProgrammableStageDescriptor { Module = _blurModule, EntryPoint = (byte*)name } };
        var made = _api.DeviceCreateComputePipeline(_device, &d);
        Marshal.FreeHGlobal(name);
        return made;
    }

    /// <summary>Gets the layout of what a blur pass reads, made with the shader of those passes the first time it is asked for.</summary>
    /// <value>The layout of the passes' first bind group.</value>
    public BindGroupLayout* BlurBindings
    {
        get
        {
            lock (_sharedLock)
            {
                if (_blurBindings != null || _released)
                {
                    return _blurBindings;
                }

                var into = SceneRenderer.BlurFormat(_format);
                _blurModule = Module(SceneRenderer.BlurSource(into));
                var entries = stackalloc BindGroupLayoutEntry[3];
                entries[0] = new BindGroupLayoutEntry { Binding = 0, Visibility = ShaderStage.Compute, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
                entries[1] = new BindGroupLayoutEntry { Binding = 1, Visibility = ShaderStage.Compute, Sampler = new SamplerBindingLayout { Type = SamplerBindingType.Filtering } };
                entries[2] = new BindGroupLayoutEntry { Binding = 2, Visibility = ShaderStage.Compute, Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = SceneRenderer.ParamBytes } };
                var bindings = new BindGroupLayoutDescriptor { EntryCount = 3, Entries = entries };
                var group = _api.DeviceCreateBindGroupLayout(_device, &bindings);
                var written = new BindGroupLayoutEntry { Binding = 0, Visibility = ShaderStage.Compute, StorageTexture = new StorageTextureBindingLayout { Access = StorageTextureAccess.WriteOnly, Format = into, ViewDimension = TextureViewDimension.Dimension2D } };
                var writtenBindings = new BindGroupLayoutDescriptor { EntryCount = 1, Entries = &written };
                _intoBindings = _api.DeviceCreateBindGroupLayout(_device, &writtenBindings);
                var groups = stackalloc BindGroupLayout*[2] { group, _intoBindings };
                var layout = new PipelineLayoutDescriptor { BindGroupLayoutCount = 2, BindGroupLayouts = groups };
                _blurLayout = _api.DeviceCreatePipelineLayout(_device, &layout);
                return _blurBindings = group;
            }
        }
    }

    /// <summary>Gets the layout of what a blur pass writes, made with <see cref="BlurBindings"/>.</summary>
    /// <value>The layout of the passes' second bind group.</value>
    public BindGroupLayout* IntoBindings
    {
        get
        {
            _ = BlurBindings;
            return _intoBindings;
        }
    }

    /// <summary>Gets the layout of the three pictures a group of glass bends and blurs, made the first time it is asked for.</summary>
    /// <value>The layout of bind group 1 while glass is drawn.</value>
    public BindGroupLayout* GlassBindings
    {
        get
        {
            lock (_sharedLock)
            {
                if (_glassBindings != null || _released)
                {
                    return _glassBindings;
                }

                var entries = stackalloc BindGroupLayoutEntry[3];
                for (uint i = 0; i < 3; i++)
                {
                    entries[i] = new BindGroupLayoutEntry { Binding = i, Visibility = ShaderStage.Fragment, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
                }

                var bindings = new BindGroupLayoutDescriptor { EntryCount = 3, Entries = entries };
                var pictures = _api.DeviceCreateBindGroupLayout(_device, &bindings);
                var groups = stackalloc BindGroupLayout*[2] { Bindings, pictures };
                var layout = new PipelineLayoutDescriptor { BindGroupLayoutCount = 2, BindGroupLayouts = groups };
                _glassLayout = _api.DeviceCreatePipelineLayout(_device, &layout);
                return _glassBindings = pictures;
            }
        }
    }

    ShaderModule* Module(string source)
    {
        var code = Marshal.StringToHGlobalAnsi(source);
        var wgsl = new ShaderModuleWGSLDescriptor { Chain = new ChainedStruct { SType = SType.ShaderModuleWgslDescriptor }, Code = (byte*)code };
        var d = new ShaderModuleDescriptor { NextInChain = (ChainedStruct*)&wgsl };
        var module = _api.DeviceCreateShaderModule(_device, &d);
        Marshal.FreeHGlobal(code);
        return module;
    }

    RenderPipeline* Pipeline(ShaderModule* module, PipelineLayout* layout, string vertex, string fragment, PrimitiveTopology topology, ColorTargetState* target)
    {
        var vertexName = Marshal.StringToHGlobalAnsi(vertex);
        var fragmentName = Marshal.StringToHGlobalAnsi(fragment);
        var state = new FragmentState { Module = module, EntryPoint = (byte*)fragmentName, TargetCount = 1, Targets = target };
        var d = new RenderPipelineDescriptor
        {
            Layout = layout,
            Vertex = new VertexState { Module = module, EntryPoint = (byte*)vertexName },
            Primitive = new PrimitiveState { Topology = topology, CullMode = CullMode.None, FrontFace = FrontFace.Ccw },
            Multisample = new MultisampleState { Count = 1, Mask = ~0u },
            Fragment = &state,
        };
        var made = _api.DeviceCreateRenderPipeline(_device, &d);
        Marshal.FreeHGlobal(vertexName);
        Marshal.FreeHGlobal(fragmentName);
        return made;
    }

    /// <summary>Releases them all, after any a pool thread is making; one not begun is never made.</summary>
    public void Release()
    {
        _released = true;
        for (int i = 0; i < _made.Length; i++)
        {
            lock (_making[i])
            {
                if (_made[i] != 0)
                {
                    if (IsBlur((PipelineKind)(i % Kinds)))
                    {
                        _api.ComputePipelineRelease((ComputePipeline*)_made[i]);
                    }
                    else
                    {
                        _api.RenderPipelineRelease((RenderPipeline*)_made[i]);
                    }

                    _made[i] = 0;
                }
            }
        }

        lock (_sharedLock)
        {
            for (int i = 0; i < _modules.Length; i++)
            {
                if (_modules[i] != 0)
                {
                    _api.ShaderModuleRelease((ShaderModule*)_modules[i]);
                    _modules[i] = 0;
                }
            }

            if (_blurBindings != null)
            {
                _api.PipelineLayoutRelease(_blurLayout);
                _api.BindGroupLayoutRelease(_blurBindings);
                _api.BindGroupLayoutRelease(_intoBindings);
                _api.ShaderModuleRelease(_blurModule);
                _blurBindings = null;
            }

            if (_layModule != null)
            {
                _api.PipelineLayoutRelease(_layLayout);
                _api.ShaderModuleRelease(_layModule);
                _layModule = null;
            }

            if (_glassBindings != null)
            {
                _api.PipelineLayoutRelease(_glassLayout);
                _api.BindGroupLayoutRelease(_glassBindings);
                _glassBindings = null;
            }
        }

        _api.PipelineLayoutRelease(_layout);
        _api.BindGroupLayoutRelease(ImageBindings);
        _api.BindGroupLayoutRelease(Bindings);
    }
}
