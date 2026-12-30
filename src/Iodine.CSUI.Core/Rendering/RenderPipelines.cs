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
}

/// <summary>
/// The shaders, layouts and pipelines that every renderer of one device and target format draws with. The context makes
/// them for the first renderer and keeps them as long as the device, so a second window doesn't compile them again.
/// </summary>
/// <remarks>
/// On Linux, pool threads make the pipelines while the app builds its first window. A renderer that needs one sooner
/// makes it itself, or waits for the thread already making it: it never waits for a pool that has no thread to spare.
/// </remarks>
internal sealed unsafe class RenderPipelines
{
    const int Kinds = (int)PipelineKind.WideImage + 1;

    readonly WebGPU _api;
    readonly Device* _device;
    readonly TextureFormat _format;
    readonly bool _subpixel, _shortcuts, _ranged;
    readonly ShaderModule* _module;
    readonly PipelineLayout* _layout;
    readonly nint[] _made = new nint[Kinds];
    readonly Lock[] _making = new Lock[Kinds];
    readonly Lock _blurLock = new();
    ShaderModule* _blurModule;
    BindGroupLayout* _blurBindings;
    PipelineLayout* _blurLayout;
    ShaderModule* _glassModule;
    BindGroupLayout* _glassBindings;
    PipelineLayout* _glassLayout;
    ShaderModule* _wideModule;
    volatile bool _released;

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
    /// <param name="ahead">Whether pool threads make the pipelines from now on, rather than this thread before it returns.</param>
    public RenderPipelines(WebGPU api, Device* device, TextureFormat format, bool subpixel, bool shortcuts, bool ranged, bool ahead)
    {
        _api = api;
        _device = device;
        _format = format;
        (_subpixel, _shortcuts, _ranged) = (subpixel, shortcuts, ranged);
        for (int i = 0; i < Kinds; i++)
        {
            _making[i] = new Lock();
        }

        _module = Module(Shaders.For(subpixel, shortcuts, ranged));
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

        for (var kind = PipelineKind.Quad; kind <= PipelineKind.Backdrop; kind++)
        {
            if (!subpixel && kind is PipelineKind.SpriteRed or PipelineKind.SpriteGreen or PipelineKind.SpriteBlue)
            {
                continue;
            }

            if (ahead)
            {
                ThreadPool.UnsafeQueueUserWorkItem(static job => job.All.Get(job.Kind), (All: this, Kind: kind), preferLocal: false);
            }
            else
            {
                Get(kind);
            }
        }
    }

    /// <summary>Gets a pipeline, making it now if no thread has.</summary>
    /// <param name="kind">Which one.</param>
    /// <returns>The pipeline, or <see langword="null"/> once they are released.</returns>
    public RenderPipeline* Get(PipelineKind kind)
    {
        nint made = Volatile.Read(ref _made[(int)kind]);
        return made != 0 ? (RenderPipeline*)made : Make(kind);
    }

    RenderPipeline* Make(PipelineKind kind)
    {
        lock (_making[(int)kind])
        {
            if (_made[(int)kind] == 0 && !_released)
            {
                Volatile.Write(ref _made[(int)kind], (nint)Create(kind));
            }

            return (RenderPipeline*)_made[(int)kind];
        }
    }

    RenderPipeline* Create(PipelineKind kind) => kind switch
    {
        PipelineKind.Quad => Primitive("vs_quad", "fs_quad"),
        PipelineKind.Sprite => Primitive("vs_sprite", "fs_sprite"),
        PipelineKind.SpriteRed => Primitive("vs_sprite", "fs_sprite_r", ColorWriteMask.Red),
        PipelineKind.SpriteGreen => Primitive("vs_sprite", "fs_sprite_g", ColorWriteMask.Green),
        PipelineKind.SpriteBlue => Primitive("vs_sprite", "fs_sprite_b", ColorWriteMask.Blue | ColorWriteMask.Alpha),
        PipelineKind.Shadow => Primitive("vs_shadow", "fs_shadow"),
        PipelineKind.Image => Primitive("vs_image", "fs_image"),
        PipelineKind.ColorSprite => Primitive("vs_color_sprite", "fs_color_sprite"),
        PipelineKind.Backdrop => Primitive("vs_quad", "fs_backdrop"),
        PipelineKind.BlurBox => Blur("fs_box"),
        PipelineKind.Glass => Glass(),
        PipelineKind.Lay => Blur("fs_box", over: true),
        PipelineKind.WideImage => WideImage(),
        _ => Blur("fs_gauss"),
    };

    RenderPipeline* Glass()
    {
        _ = GlassBindings;
        return Primitive("vs_glass", "fs_glass", _glassModule, _glassLayout);
    }

    /// <summary>The pipeline of wide images, with a module of its own: an app without one compiles none of it.</summary>
    RenderPipeline* WideImage()
    {
        _wideModule = Module(Shaders.For(_subpixel, _shortcuts, _ranged) + Shaders.WideImage);
        return Primitive("vs_image", "fs_wide_image", _wideModule, _layout);
    }

    RenderPipeline* Primitive(string vertex, string fragment, ColorWriteMask writes = ColorWriteMask.All) =>
        Primitive(vertex, fragment, _module, _layout, writes);

    RenderPipeline* Primitive(string vertex, string fragment, ShaderModule* module, PipelineLayout* layout, ColorWriteMask writes = ColorWriteMask.All)
    {
        var over = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add };
        var blend = new BlendState { Color = over, Alpha = over };
        var target = new ColorTargetState { Format = _format, Blend = &blend, WriteMask = writes };
        return Pipeline(module, layout, vertex, fragment, PrimitiveTopology.TriangleStrip, &target);
    }

    RenderPipeline* Blur(string fragment, bool over = false)
    {
        var laid = new BlendComponent { SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha, Operation = BlendOperation.Add };
        var blend = new BlendState { Color = laid, Alpha = laid };
        var target = new ColorTargetState { Format = _format, Blend = over ? &blend : null, WriteMask = ColorWriteMask.All };
        _ = BlurBindings;
        return Pipeline(_blurModule, _blurLayout, "vs_full", fragment, PrimitiveTopology.TriangleList, &target);
    }

    /// <summary>Gets the layout of what a blur pass reads, made with the shader of those passes the first time it is asked for.</summary>
    /// <value>The layout of the passes' only bind group.</value>
    public BindGroupLayout* BlurBindings
    {
        get
        {
            lock (_blurLock)
            {
                if (_blurBindings != null || _released)
                {
                    return _blurBindings;
                }

                _blurModule = Module(SceneRenderer.BlurSource);
                var entries = stackalloc BindGroupLayoutEntry[3];
                entries[0] = new BindGroupLayoutEntry { Binding = 0, Visibility = ShaderStage.Fragment, Texture = new TextureBindingLayout { SampleType = TextureSampleType.Float, ViewDimension = TextureViewDimension.Dimension2D } };
                entries[1] = new BindGroupLayoutEntry { Binding = 1, Visibility = ShaderStage.Fragment, Sampler = new SamplerBindingLayout { Type = SamplerBindingType.Filtering } };
                entries[2] = new BindGroupLayoutEntry { Binding = 2, Visibility = ShaderStage.Fragment, Buffer = new BufferBindingLayout { Type = BufferBindingType.Uniform, HasDynamicOffset = true, MinBindingSize = 32 } };
                var bindings = new BindGroupLayoutDescriptor { EntryCount = 3, Entries = entries };
                var group = _api.DeviceCreateBindGroupLayout(_device, &bindings);
                var layout = new PipelineLayoutDescriptor { BindGroupLayoutCount = 1, BindGroupLayouts = &group };
                _blurLayout = _api.DeviceCreatePipelineLayout(_device, &layout);
                return _blurBindings = group;
            }
        }
    }

    /// <summary>Gets the layout of the three pictures a group of glass bends and blurs, made with the glass's shader the first time it is asked for.</summary>
    /// <value>The layout of bind group 1 while glass is drawn.</value>
    /// <remarks>A module of its own: an app without glass compiles none of it.</remarks>
    public BindGroupLayout* GlassBindings
    {
        get
        {
            lock (_blurLock)
            {
                if (_glassBindings != null || _released)
                {
                    return _glassBindings;
                }

                _glassModule = Module(GlassShader.Source);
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
        for (int i = 0; i < Kinds; i++)
        {
            lock (_making[i])
            {
                if (_made[i] != 0)
                {
                    _api.RenderPipelineRelease((RenderPipeline*)_made[i]);
                    _made[i] = 0;
                }
            }
        }

        lock (_blurLock)
        {
            if (_blurBindings != null)
            {
                _api.PipelineLayoutRelease(_blurLayout);
                _api.BindGroupLayoutRelease(_blurBindings);
                _api.ShaderModuleRelease(_blurModule);
                _blurBindings = null;
            }

            if (_glassBindings != null)
            {
                _api.PipelineLayoutRelease(_glassLayout);
                _api.BindGroupLayoutRelease(_glassBindings);
                _api.ShaderModuleRelease(_glassModule);
                _glassBindings = null;
            }
        }

        if (_wideModule != null)
        {
            _api.ShaderModuleRelease(_wideModule);
            _wideModule = null;
        }

        _api.PipelineLayoutRelease(_layout);
        _api.BindGroupLayoutRelease(ImageBindings);
        _api.BindGroupLayoutRelease(Bindings);
        _api.ShaderModuleRelease(_module);
    }
}
