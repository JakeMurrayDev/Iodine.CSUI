using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Silk.NET.Core.Loader;
using Silk.NET.WebGPU;
using Silk.NET.WebGPU.Extensions.WGPU;

using WgpuBuffer = Silk.NET.WebGPU.Buffer;
using WgpuColor = Silk.NET.WebGPU.Color;

namespace Iodine.CSUI.Rendering;

/// <summary>Represents a WebGPU instance, with the adapter, device and queue that windows and offscreen targets draw through.</summary>
/// <remarks>WebGPU comes from wgpu-native, which drives Metal on macOS and Vulkan or Direct3D 12 elsewhere.</remarks>
public sealed unsafe partial class GpuContext : IDisposable
{
    /// <summary>Gets the WebGPU API the context calls.</summary>
    /// <value>Silk.NET's WebGPU bindings.</value>
    internal WebGPU Api { get; }

    /// <summary>Gets wgpu-native's extensions to the WebGPU API.</summary>
    /// <value>Silk.NET's bindings to wgpu-native's extensions, such as polling the device.</value>
    internal Wgpu Ext { get; }

    /// <summary>Gets the WebGPU instance.</summary>
    /// <value>The instance, made when the context is, or <see langword="null"/> once the context is disposed.</value>
    internal Instance* Instance { get; private set; }

    /// <summary>Gets the adapter the device was requested from.</summary>
    /// <value>The adapter, or <see langword="null"/> before <see cref="Initialize"/>.</value>
    internal Adapter* Adapter { get; private set; }

    /// <summary>Gets the device everything is drawn with.</summary>
    /// <value>The device, or <see langword="null"/> before <see cref="Initialize"/>.</value>
    internal Device* Device { get; private set; }

    /// <summary>Gets the device's queue, which work is submitted to.</summary>
    /// <value>The queue, or <see langword="null"/> before <see cref="Initialize"/>.</value>
    internal Queue* Queue { get; private set; }

    /// <summary>Gets the adapter's name, as its driver reports it.</summary>
    /// <value>The name, or an empty string before the context has a device.</value>
    public string AdapterName { get; private set; } = "";

    /// <summary>Gets the graphics API the adapter runs on.</summary>
    /// <value>The backend's name, such as <c>Metal</c> or <c>Vulkan</c>, or an empty string before the context has a device.</value>
    public string Backend { get; private set; } = "";

    /// <summary>Gets what kind of device the adapter is.</summary>
    /// <value>
    /// A discrete or integrated GPU, or a CPU (a software rasterizer such as WARP or lavapipe), by name; or an empty
    /// string before the context has a device.
    /// </value>
    public string AdapterType { get; private set; } = "";

    const int MessageBytes = 512;

    static int s_uncaptured;
    static readonly Lock s_lock = new();
    static readonly Dictionary<nint, WeakReference<GpuContext>> s_contexts = [];
    static nint s_nextId;

    /// <summary>The instances on Linux whose contexts are gone, for the next contexts: none is released there.</summary>
    /// <remarks>
    /// <para>wgpu's OpenGL backend shuts the process's EGL display down as an instance is released, whoever else is
    /// using it. The next adapter asked for from another instance then ends the process, on any thread, even where
    /// Vulkan does the drawing.</para>
    /// <para>Two contexts can't share an instance either. wgpu tells a device's own queue by its number, and an instance
    /// numbers devices and queues apart. The numbers agree only while it makes and frees one device at a time: contexts
    /// made at the same moment get them crossed, and so does one made after another was disposed before what it drew
    /// with, or after one that lost a device. The next submission then ends the process. So an instance has one context at
    /// a time, and goes to the next only if it never lost a device and nothing made on it is left.</para>
    /// </remarks>
    static readonly Stack<nint> s_idleInstances = [];

    static (WebGPU Api, Wgpu Ext)? s_native;

    nint _id;
    int _errors;
    volatile bool _lost;
    bool _disposed, _fallback;
    int _generation, _failures, _quickLosses;
    long _retryAt, _recoveredAt;
    readonly Lock _holdLock = new();
    readonly Dictionary<int, int> _holders = [];
    readonly Dictionary<int, (nint Queue, nint Device, nint Adapter)> _retired = [];
    readonly HashSet<int> _unsent = [];
    readonly List<(nint Queue, nint Device, nint Adapter)> _kept = [];
    readonly Dictionary<(int Generation, TextureFormat Format, bool Subpixel, bool Shortcuts, bool Ranged), RenderPipelines> _pipelines = [];

    /// <summary>How long a recovered device must last for a loss after it to count as a fresh one, in milliseconds.</summary>
    const long QuickLossMs = 10_000;

    /// <summary>The longest wait between attempts to get a device again, in milliseconds.</summary>
    const long LongestWaitMs = 30_000;

    /// <summary>Occurs when the device reports an error that nothing captured, or a renderer refuses a frame the device
    /// can't hold.</summary>
    /// <remarks>
    /// It is raised on the thread whose call found the error, which for drawing is the UI thread. The error is also
    /// posted to <see cref="Diagnostics.Message"/>. A handler that throws has its error reported there in turn.
    /// </remarks>
    public event Action<GpuError>? Error;

    /// <summary>Occurs when the device is lost: its driver crashed or reset, the GPU was removed, or the device was
    /// destroyed.</summary>
    /// <remarks>
    /// <para>Until the context has a device again, renderers and windows drawing with it draw nothing and make no WebGPU
    /// calls, and <see cref="IsLost"/> is <see langword="true"/>. The next frame a window or <see cref="HeadlessHost"/>
    /// draws asks for a new adapter and device; once it has one, <see cref="Recovered"/> is raised, and every window
    /// and host on the context makes its renderer again and draws all of its scene, so the app need do nothing.</para>
    /// <para>It is raised once for each device lost, on whichever thread WebGPU tells the loss on, usually the one
    /// polling or drawing. It is not raised for disposing the context. The loss is also posted to
    /// <see cref="Diagnostics.Message"/>.</para>
    /// </remarks>
    public event Action<GpuDeviceLoss>? DeviceLost;

    /// <summary>Occurs when the context has a device again after <see cref="DeviceLost"/>.</summary>
    /// <remarks>
    /// <para>It is raised on the thread that drew the frame which got the new device. Windows and hosts on the context
    /// make their renderers again as they next draw; glyphs, paths and images are uploaded again from what the text
    /// system keeps, so nothing has to be loaded twice.</para>
    /// <para>When no device can be had, as when the GPU was removed and no other is there, each later frame waits
    /// longer before asking again: half a second, then twice as long each time, up to 30 seconds. A device lost again
    /// within 10 seconds of being recovered waits the same way, so a GPU that keeps failing isn't asked every frame.
    /// The recovery is also posted to <see cref="Diagnostics.Message"/>.</para>
    /// </remarks>
    public event Action? Recovered;

    /// <summary>Gets a value indicating whether the device has been lost and not yet recovered.</summary>
    /// <value><see langword="true"/> from <see cref="DeviceLost"/> until <see cref="Recovered"/>; otherwise,
    /// <see langword="false"/>.</value>
    public bool IsLost => _lost;

    /// <summary>Gets which device the context is on: 0 for the first, and one more each time it recovers.</summary>
    /// <value>The count of recoveries. A renderer made on one device draws nothing once the context is on another.</value>
    internal int Generation => Volatile.Read(ref _generation);

    /// <summary>Gets how many errors <see cref="Error"/> has reported for this context.</summary>
    /// <value>The count since the context was made.</value>
    public int ErrorCount => Volatile.Read(ref _errors);

    /// <summary>Gets the largest storage buffer the device can bind, which bounds how many primitives of a kind one
    /// frame can draw.</summary>
    /// <value>Bytes; WebGPU's default of 128 MiB before <see cref="Initialize"/>.</value>
    internal ulong MaxStorageBytes { get; private set; } = 128UL << 20;

    /// <summary>Gets the widest or tallest texture the device can make, which a window's surface can't exceed.</summary>
    /// <value>The side in pixels; WebGPU's default of 8192 before <see cref="Initialize"/>.</value>
    internal uint MaxTextureSide { get; private set; } = 8192;

    /// <summary>Gets how many errors devices have reported that nothing captured, since the process started.</summary>
    /// <value>The count, across every context.</value>
    internal static int UncapturedErrors => Volatile.Read(ref s_uncaptured);

    static GpuContext()
    {
        if (PathResolver.Default is DefaultPathResolver d)
        {
            d.Resolvers.Add(static name => RuntimesFolder(name));
        }
    }

    static IEnumerable<string> RuntimesFolder(string name)
    {
        string os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        yield return Path.Combine(AppContext.BaseDirectory, "runtimes", $"{os}-{arch}", "native", Path.GetFileName(name));
    }

    /// <summary>Initializes a new instance of the <see cref="GpuContext"/> class.</summary>
    /// <remarks>This makes the WebGPU instance only. Call <see cref="Initialize"/> to get an adapter and a device.</remarks>
    /// <exception cref="InvalidOperationException">WebGPU could not make an instance.</exception>
    internal GpuContext()
    {
        (Api, Ext) = Native();
        Instance = OperatingSystem.IsLinux() ? TakeInstance(Api) : MakeInstance(Api);
        if (Instance == null)
        {
            throw new InvalidOperationException("Iodine: WebGPU could not make an instance.");
        }
    }

    /// <summary>
    /// The bindings to wgpu-native, loaded once: finding the library and its functions takes milliseconds. Silk.NET has
    /// no name for the library on iOS or Android, so there it is given the path, or the name Android finds in the app's package.
    /// </summary>
    static (WebGPU Api, Wgpu Ext) Native()
    {
        lock (s_lock)
        {
            if (s_native is { } native)
            {
                return native;
            }

            var api = Platform.IsPhone
                ? new WebGPU(new Silk.NET.Core.Contexts.DefaultNativeContext(OperatingSystem.IsAndroid() ? "libwgpu_native.so" : AppFrameworks.PathOf("libwgpu_native")))
                : WebGPU.GetApi();
            native = (api, new Wgpu(api.Context));
            s_native = native;
            return native;
        }
    }

    static Instance* MakeInstance(WebGPU api)
    {
        var desc = new InstanceDescriptor();
        return api.CreateInstance(&desc);
    }

    static Instance* TakeInstance(WebGPU api)
    {
        lock (s_lock)
        {
            return s_idleInstances.TryPop(out nint idle) ? (Instance*)idle : MakeInstance(api);
        }
    }

    /// <summary>Ends the context's use of its instance: released, or on Linux kept for the next context.</summary>
    /// <param name="spoiled">Whether a renderer or target made on it is still there, or a device made on it was lost.
    /// The instance is then given up, since the next device made on it might not draw.</param>
    void ReturnInstance(bool spoiled)
    {
        if (!OperatingSystem.IsLinux())
        {
            Api.InstanceRelease(Instance);
        }
        else if (!spoiled)
        {
            lock (s_lock)
            {
                s_idleInstances.Push((nint)Instance);
            }
        }

        Instance = null;
    }

    /// <summary>Creates a context for rendering offscreen, with no surface to present to.</summary>
    /// <returns>A context with its adapter and device ready.</returns>
    /// <exception cref="InvalidOperationException">No adapter or device is available.</exception>
    public static GpuContext CreateHeadless() => CreateOffscreen(forceFallbackAdapter: false);

    /// <summary>Creates a context for rendering offscreen, accepting only a fallback (software) adapter if <paramref name="forceFallbackAdapter"/> is set.</summary>
    /// <param name="forceFallbackAdapter"><see langword="true"/> to accept only a fallback adapter.</param>
    /// <returns>A context with its adapter and device ready.</returns>
    /// <exception cref="InvalidOperationException">No adapter or device is available.</exception>
    internal static GpuContext CreateOffscreen(bool forceFallbackAdapter)
    {
        var g = new GpuContext { _fallback = forceFallbackAdapter };
        try
        {
            g.Request(null, forceFallbackAdapter);
            return g;
        }
        catch
        {
            g.Dispose();
            throw;
        }
    }

    /// <summary>Requests a high-performance adapter and a device from it.</summary>
    /// <param name="compatibleSurface">A surface the adapter must be able to present to, or <see langword="null"/> for offscreen rendering.</param>
    /// <exception cref="InvalidOperationException">No adapter or device is available, or the context already has a device.</exception>
    /// <exception cref="ObjectDisposedException">The context is disposed.</exception>
    /// <remarks>
    /// <para>The device is asked for the adapter's own limits rather than WebGPU's defaults, so a frame can use storage
    /// buffers as large as the hardware binds.</para>
    /// <para>When the request fails, the context holds no adapter or device and can be disposed as usual. Errors the
    /// device reports later that nothing captured raise <see cref="Error"/>, and a lost device raises
    /// <see cref="DeviceLost"/>.</para>
    /// </remarks>
    internal void Initialize(Surface* compatibleSurface) => Request(compatibleSurface, forceFallbackAdapter: false);

    void Request(Surface* compatibleSurface, bool forceFallbackAdapter)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Device != null)
        {
            throw new InvalidOperationException("Iodine: The GPU context already has a device.");
        }

        Answer answer = default;
        var opts = new RequestAdapterOptions
        {
            CompatibleSurface = compatibleSurface,
            PowerPreference = PowerPreference.HighPerformance,
            ForceFallbackAdapter = forceFallbackAdapter,
        };
        Api.InstanceRequestAdapter(Instance, &opts, new PfnRequestAdapterCallback(&AdapterAnswered), &answer);
        NativeCallback.Rethrow();
        var adapter = (Adapter*)answer.Result;
        if ((!answer.Answered || answer.Status != (int)RequestAdapterStatus.Success || adapter == null) && !forceFallbackAdapter)
        {
            if (adapter != null)
            {
                Api.AdapterRelease(adapter);
            }

            answer = default;
            opts.ForceFallbackAdapter = true;
            Api.InstanceRequestAdapter(Instance, &opts, new PfnRequestAdapterCallback(&AdapterAnswered), &answer);
            NativeCallback.Rethrow();
            adapter = (Adapter*)answer.Result;
            if (answer.Answered && answer.Status == (int)RequestAdapterStatus.Success && adapter != null)
            {
                _fallback = true;
            }
        }

        if (!answer.Answered || answer.Status != (int)RequestAdapterStatus.Success || adapter == null)
        {
            if (adapter != null)
            {
                Api.AdapterRelease(adapter);
            }

            throw new InvalidOperationException("Iodine: No WebGPU adapter: " + answer.Describe() + Refusals(compatibleSurface));
        }

        AdapterProperties props = default;
        Api.AdapterGetProperties(adapter, &props);
        string name = Marshal.PtrToStringUTF8((nint)props.Name) ?? "?";

        answer = default;
        lock (s_lock)
        {
            _id = ++s_nextId;
            s_contexts[_id] = new WeakReference<GpuContext>(this);
        }

        SupportedLimits offered = default;
        var required = new RequiredLimits();
        bool limited = Api.AdapterGetLimits(adapter, &offered);
        if (limited)
        {
            required.Limits = offered.Limits;
        }

        var dd = new DeviceDescriptor
        {
            RequiredLimits = limited ? &required : null,
            DeviceLostCallback = new PfnDeviceLostCallback(&Lost),
            DeviceLostUserdata = (void*)_id,
        };
        lock (s_handles)
        {
            Api.AdapterRequestDevice(adapter, &dd, new PfnRequestDeviceCallback(&DeviceAnswered), &answer);
        }

        NativeCallback.Rethrow();
        var device = (Device*)answer.Result;
        if (!answer.Answered || answer.Status != (int)RequestDeviceStatus.Success || device == null)
        {
            Release((0, (nint)device, (nint)adapter), 0);
            throw new InvalidOperationException("Iodine: No WebGPU device from " + name + ": " + answer.Describe());
        }

        var queue = Api.DeviceGetQueue(device);
        if (queue == null)
        {
            Release((0, (nint)device, (nint)adapter), 0);
            throw new InvalidOperationException("Iodine: The WebGPU device from " + name + " has no queue.");
        }

        Api.DeviceSetUncapturedErrorCallback(device, new PfnErrorCallback(&Uncaptured), (void*)_id);
        SupportedLimits limits = default;
        if (Api.DeviceGetLimits(device, &limits))
        {
            if (limits.Limits.MaxTextureDimension2D > 0)
            {
                MaxTextureSide = limits.Limits.MaxTextureDimension2D;
            }

            ulong binding = Math.Min(limits.Limits.MaxStorageBufferBindingSize, limits.Limits.MaxBufferSize);
            if (binding > 0)
            {
                MaxStorageBytes = binding;
            }
        }

        Adapter = adapter;
        Device = device;
        Queue = queue;
        AdapterName = name;
        Backend = props.BackendType.ToString();
        AdapterType = props.AdapterType.ToString();
    }

    /// <summary>
    /// Gets a device again after a loss, if it is time to ask: on the thread that draws, before it draws.
    /// </summary>
    /// <param name="compatibleSurface">A surface the new adapter must be able to present to, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the context has a device that isn't lost; otherwise, <see langword="false"/>,
    /// and the frame should draw nothing.</returns>
    /// <remarks>
    /// The lost device's callbacks are cut off before it is released, so its own end isn't taken for a loss of the new
    /// one. What the old device made is released by its owners as they make their renderers again: WebGPU keeps a
    /// released device alive until the last thing it made is released.
    /// </remarks>
    internal bool TryRecover(Surface* compatibleSurface)
    {
        ReleaseFinished();
        if (!_lost)
        {
            return true;
        }

        long now = Environment.TickCount64;
        if (_disposed || now < _retryAt)
        {
            return false;
        }

        lock (s_lock)
        {
            s_contexts.Remove(_id);
        }

        Retire(_generation, ((nint)Queue, (nint)Device, (nint)Adapter));
        Queue = null;
        Device = null;
        Adapter = null;
        try
        {
            Request(compatibleSurface, _fallback);
        }
        catch (InvalidOperationException e)
        {
            _failures++;
            _retryAt = now + Wait(_failures);
            Diagnostics.Report(DiagnosticOrigin.Gpu, "Getting a GPU device again failed, attempt " + _failures + ": " + e.Message, e);
            return false;
        }

        _failures = 0;
        _recoveredAt = now;
        _lost = false;
        Interlocked.Increment(ref _generation);
        Diagnostics.Report(DiagnosticOrigin.Gpu, "The GPU device was recovered on " + AdapterName + " (" + Backend + ").");
        if (Recovered is { } handlers)
        {
            try
            {
                handlers();
            }
            catch (Exception e)
            {
                Diagnostics.Report(DiagnosticOrigin.Gpu, "A GpuContext.Recovered handler threw: " + e.Message, e);
            }
        }

        return true;
    }

    /// <summary>Gets or sets a value indicating whether pool threads make pipelines while the app builds its window, ahead of its first frame.</summary>
    /// <value><see langword="true"/> on Linux and Android, whose drivers take long; elsewhere, <see langword="false"/> unless a test sets it.</value>
    internal bool MakesAhead { get; set; } = OperatingSystem.IsLinux() || OperatingSystem.IsAndroid();

    /// <summary>Gets what renderers of a format draw with on the device there is now, made for the first that asks.</summary>
    /// <param name="format">The texture format of the targets drawn into.</param>
    /// <param name="subpixel">Whether the glyph atlas has a coverage for each subpixel.</param>
    /// <param name="shortcuts">Whether pixels well inside a primitive skip what can't change them.</param>
    /// <param name="ranged">Whether a color drawn may lie outside 0 to 1.</param>
    /// <returns>The pipelines, which last as long as anything holds their device.</returns>
    internal RenderPipelines Pipelines(TextureFormat format, bool subpixel, bool shortcuts, bool ranged = false)
    {
        lock (_holdLock)
        {
            var key = (Generation, format, subpixel, shortcuts, ranged);
            if (!_pipelines.TryGetValue(key, out var made))
            {
                made = new RenderPipelines(Api, Device, format, subpixel, shortcuts, ranged, MakesAhead);
                _pipelines.Add(key, made);
            }

            return made;
        }
    }

    /// <summary>Releases the pipelines made on a device, before its own handles are.</summary>
    /// <param name="generation">The device's <see cref="Generation"/>, or <see langword="null"/> for every device's.</param>
    void ReleasePipelines(int? generation)
    {
        var gone = new List<RenderPipelines>();
        lock (_holdLock)
        {
            foreach (var (key, made) in _pipelines)
            {
                if (generation is null || key.Generation == generation)
                {
                    gone.Add(made);
                    _pipelines.Remove(key);
                }
            }
        }

        foreach (var made in gone)
        {
            made.Release();
        }
    }

    /// <summary>Counts a renderer or target made on a device, which keeps that device's handles until it is disposed.</summary>
    /// <param name="generation">The device's <see cref="Generation"/>.</param>
    internal void Hold(int generation)
    {
        lock (_holdLock)
        {
            _holders[generation] = _holders.GetValueOrDefault(generation) + 1;
        }
    }

    /// <summary>Lets go of a renderer or target made on a device; the last one on a lost device releases its handles.</summary>
    /// <param name="generation">The device's <see cref="Generation"/>.</param>
    /// <param name="unsent">Whether it wrote to the device's queue and no submission followed.</param>
    internal void Let(int generation, bool unsent = false)
    {
        (nint Queue, nint Device, nint Adapter) handles = default;
        lock (_holdLock)
        {
            if (unsent)
            {
                _unsent.Add(generation);
            }

            if (!_holders.TryGetValue(generation, out int held))
            {
                return;
            }

            if (held > 1)
            {
                _holders[generation] = held - 1;
                return;
            }

            _holders.Remove(generation);
            if (!_retired.Remove(generation, out handles))
            {
                return;
            }
        }

        End(generation, handles);
    }

    /// <summary>Gets how many devices the context has replaced while something made on them is left, for checks that a
    /// recovery lets go of the old device.</summary>
    /// <value>The count of lost devices that a renderer or target still holds.</value>
    internal int RetiredDevices
    {
        get
        {
            lock (_holdLock)
            {
                return _retired.Count;
            }
        }
    }

    /// <summary>
    /// Puts a lost device's handles aside until the last renderer and target made on it is disposed, or lets go of them
    /// now if there are none.
    /// </summary>
    /// <param name="generation">The lost device's <see cref="Generation"/>.</param>
    /// <param name="handles">Its queue, device and adapter.</param>
    /// <remarks>
    /// wgpu-native, as shipped, breaks the next device's submissions if a device's queue and device handles are both
    /// released while things it made are still alive, so a recovered context holds them until those are gone.
    /// </remarks>
    void Retire(int generation, (nint Queue, nint Device, nint Adapter) handles)
    {
        lock (_holdLock)
        {
            if (_holders.GetValueOrDefault(generation) > 0)
            {
                _retired[generation] = handles;
                return;
            }
        }

        End(generation, handles);
    }

    /// <summary>Releases a lost device's handles once nothing made on it is left, or keeps them until the context is
    /// disposed if something was written to its queue and never submitted.</summary>
    /// <param name="generation">The lost device's <see cref="Generation"/>.</param>
    /// <param name="handles">Its queue, device and adapter.</param>
    /// <remarks>
    /// wgpu matches a queue to its device by the numbers it gives them, and gives a released one's number to the next. A
    /// device whose queue has writes that no submission followed never gives its number back, though the queue does, and
    /// nothing can be submitted to a lost device. The next device would get another number than its queue, and its first
    /// submission would end the process. While both handles are kept, neither number is given again.
    /// </remarks>
    void End(int generation, (nint Queue, nint Device, nint Adapter) handles)
    {
        ReleasePipelines(generation);
        lock (_holdLock)
        {
            if (_unsent.Remove(generation))
            {
                _kept.Add(handles);
                return;
            }
        }

        Release(handles, 0);
    }

    /// <summary>Gets how long to wait before asking for a device again: half a second, doubling, up to 30 seconds.</summary>
    /// <param name="attempts">How many attempts in a row have failed, or losses come quickly; at least 1.</param>
    /// <returns>The wait, in milliseconds.</returns>
    internal static long Wait(int attempts) => Math.Min(LongestWaitMs, 500L << Math.Clamp(attempts - 1, 0, 6));

    /// <summary>Reports an error the renderer found itself, as <see cref="Error"/> does the device's.</summary>
    /// <param name="kind">What went wrong.</param>
    /// <param name="message">What happened, for a developer.</param>
    internal void Report(GpuErrorKind kind, string message)
    {
        Interlocked.Increment(ref _errors);
        Diagnostics.Report(DiagnosticOrigin.Gpu, message);
        var handlers = Error;
        if (handlers is null)
        {
            return;
        }

        try
        {
            handlers(new GpuError(kind, message));
        }
        catch (Exception e)
        {
            Diagnostics.Report(DiagnosticOrigin.Gpu, "A GpuContext.Error handler threw: " + e.Message, e);
        }
    }

    /// <summary>Marks the device lost and tells <see cref="DeviceLost"/>, once; nothing after a dispose.</summary>
    /// <param name="reason">Why, as WebGPU tells it.</param>
    /// <param name="message">WebGPU's message.</param>
    internal void Lose(GpuLossReason reason, string message)
    {
        if (_disposed || _lost)
        {
            return;
        }

        _lost = true;
        long now = Environment.TickCount64;
        if (_generation > 0 && now - _recoveredAt < QuickLossMs)
        {
            _quickLosses++;
            _retryAt = now + Wait(_quickLosses);
        }
        else
        {
            _quickLosses = 0;
            _retryAt = 0;
        }

        Diagnostics.Report(DiagnosticOrigin.Gpu, "The GPU device was lost (" + reason + "): " + message);
        var handlers = DeviceLost;
        if (handlers is null)
        {
            return;
        }

        try
        {
            handlers(new GpuDeviceLoss(reason, message));
        }
        catch (Exception e)
        {
            Diagnostics.Report(DiagnosticOrigin.Gpu, "A GpuContext.DeviceLost handler threw: " + e.Message, e);
        }
    }

    static GpuContext? Find(void* id)
    {
        lock (s_lock)
        {
            return s_contexts.TryGetValue((nint)id, out var weak) && weak.TryGetTarget(out var gpu) ? gpu : null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (s_lock)
        {
            s_contexts.Remove(_id);
        }

        (nint, nint, nint)[] replaced;
        bool spoiled;
        lock (_holdLock)
        {
            replaced = [.. _retired.Values, .. _kept];
            spoiled = _lost || _generation > 0 || _holders.Count > 0;
            _retired.Clear();
            _kept.Clear();
        }

        ReleasePipelines(null);
        ReleaseFinished();
        foreach (var handles in replaced)
        {
            Release(handles, 0);
        }

        spoiled |= !Release(((nint)Queue, (nint)Device, (nint)Adapter), _lost ? 0 : PartingMs);
        Queue = null;
        Device = null;
        Adapter = null;
        if (Instance != null)
        {
            ReturnInstance(spoiled);
        }
    }

    /// <summary>
    /// Asks for an adapter once more, to hear why there is none. wgpu passes over a driver it takes to be broken, and says so
    /// in its log alone, which is off otherwise.
    /// </summary>
    /// <param name="compatibleSurface">The surface of the request that failed, or <see langword="null"/>.</param>
    /// <returns>What it said, to go after the answer; or nothing.</returns>
    string Refusals(Surface* compatibleSurface)
    {
        lock (s_lock)
        {
            s_refusals = new System.Text.StringBuilder();
            Ext.SetLogCallback(new PfnLogCallback(&Logged), null);
            Ext.SetLogLevel(LogLevel.Warn);
            Answer answer = default;
            var opts = new RequestAdapterOptions { CompatibleSurface = compatibleSurface };
            Api.InstanceRequestAdapter(Instance, &opts, new PfnRequestAdapterCallback(&AdapterAnswered), &answer);
            Ext.SetLogLevel(LogLevel.Off);
            if (answer.Result != null)
            {
                Api.AdapterRelease((Adapter*)answer.Result);
            }

            NativeCallback.Rethrow();
            string said = s_refusals.ToString();
            s_refusals = null;
            return said;
        }
    }

    static System.Text.StringBuilder? s_refusals;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Logged(LogLevel level, byte* message, void* data)
    {
        try
        {
            s_refusals?.Append("\nwgpu: ").Append(Marshal.PtrToStringUTF8((nint)message));
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void AdapterAnswered(RequestAdapterStatus status, Adapter* adapter, byte* message, void* answer)
    {
        try
        {
            ((Answer*)answer)->Take((int)status, adapter, message);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void DeviceAnswered(RequestDeviceStatus status, Device* device, byte* message, void* answer)
    {
        try
        {
            ((Answer*)answer)->Take((int)status, device, message);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Uncaptured(ErrorType type, byte* message, void* userdata)
    {
        Interlocked.Increment(ref s_uncaptured);
        try
        {
            string text = "wgpu " + type + ": " + Marshal.PtrToStringUTF8((nint)message);
            if (type == ErrorType.DeviceLost && Find(userdata) is { } lost)
            {
                lost.Lose(GpuLossReason.Unknown, text);
            }
            else if (Find(userdata) is { } gpu)
            {
                gpu.Report(type switch
                {
                    ErrorType.Validation => GpuErrorKind.Validation,
                    ErrorType.OutOfMemory => GpuErrorKind.OutOfMemory,
                    ErrorType.Internal => GpuErrorKind.Internal,
                    _ => GpuErrorKind.Unknown,
                }, text);
            }
            else
            {
                Diagnostics.Report(DiagnosticOrigin.Gpu, text);
            }
        }
        catch (Exception e)
        {
            Debug.WriteLine(e);
        }
    }

    /// <summary>The entry WebGPU calls when the device is lost, for tests to call as it would.</summary>
    internal static delegate* unmanaged[Cdecl]<DeviceLostReason, byte*, void*, void> LostEntry => &Lost;

    /// <summary>The value WebGPU passes back to this context's callbacks.</summary>
    internal nint CallbackId => _id;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Lost(DeviceLostReason reason, byte* message, void* userdata)
    {
        try
        {
            Find(userdata)?.Lose(reason == DeviceLostReason.Destroyed ? GpuLossReason.Destroyed : GpuLossReason.Unknown,
                Marshal.PtrToStringUTF8((nint)message) ?? "");
        }
        catch (Exception e)
        {
            Debug.WriteLine(e);
        }
    }

    struct Answer
    {
        public bool Answered;
        public int Status;
        public void* Result;
        public int Length;
        public fixed byte Message[MessageBytes];

        public void Take(int status, void* result, byte* message)
        {
            Answered = true;
            Status = status;
            Result = result;
            Length = 0;
            if (message == null)
            {
                return;
            }

            int length = 0;
            while (length < MessageBytes && message[length] != 0)
            {
                length++;
            }

            fixed (byte* into = Message)
            {
                Unsafe.CopyBlockUnaligned(into, message, (uint)length);
            }

            Length = length;
        }

        public readonly string Describe()
        {
            if (!Answered)
            {
                return "WebGPU never answered the request.";
            }

            if (Length == 0)
            {
                return "status " + Status + ".";
            }

            fixed (byte* text = Message)
            {
                return System.Text.Encoding.UTF8.GetString(text, Length);
            }
        }
    }
}

/// <summary>Specifies what kind of error a GPU context reported.</summary>
public enum GpuErrorKind
{
    /// <summary>Represents a call WebGPU rejected as invalid.</summary>
    Validation,

    /// <summary>Represents the device running out of memory.</summary>
    OutOfMemory,

    /// <summary>Represents an error inside the WebGPU implementation or the driver.</summary>
    Internal,

    /// <summary>Represents an error WebGPU did not classify.</summary>
    Unknown,

    /// <summary>Represents a frame with more primitives of one kind than the device's largest storage buffer holds,
    /// which the renderer did not draw.</summary>
    SceneTooLarge,
}

/// <summary>Represents an error a GPU context reported through <see cref="GpuContext.Error"/>.</summary>
/// <param name="Kind">What kind of error it is.</param>
/// <param name="Message">What happened, for a developer.</param>
public readonly record struct GpuError(GpuErrorKind Kind, string Message);

/// <summary>Specifies why a GPU device was lost.</summary>
public enum GpuLossReason
{
    /// <summary>Represents a loss WebGPU gave no reason for: a driver crash or reset, or the GPU going away.</summary>
    Unknown,

    /// <summary>Represents the device having been destroyed.</summary>
    Destroyed,
}

/// <summary>Represents a lost GPU device, as <see cref="GpuContext.DeviceLost"/> tells it.</summary>
/// <param name="Reason">Why the device was lost.</param>
/// <param name="Message">WebGPU's message.</param>
public readonly record struct GpuDeviceLoss(GpuLossReason Reason, string Message);

/// <summary>Represents the timing and the work of the GPU part of a frame.</summary>
internal record struct GpuFrameStats
{
    /// <summary>Represents the CPU time, in milliseconds, taken to upload the frame's data, encode its commands and submit them.</summary>
    public double EncodeMs;

    /// <summary>Represents the time, in milliseconds, from submitting the frame until the GPU finished it; 0 unless the renderer waited.</summary>
    public double GpuWaitMs;

    /// <summary>Represents the time, in milliseconds, a window waited for a surface to draw on; 0 for a target of the app's own.</summary>
    public double SurfaceWaitMs;

    /// <summary>Represents how many draw calls the frame made.</summary>
    public int DrawCalls;

    /// <summary>Represents how many bytes of primitives were written to the GPU: everything after a repaint, only the edits otherwise.</summary>
    public long UploadedBytes;

    /// <summary>Represents how many errors the frame caused, as <see cref="GpuContext.Error"/> reported them: errors the device
    /// raised that nothing captured, and a scene too large to draw.</summary>
    public int Errors;
}

/// <summary>Draws a <see cref="Scene"/> into a texture view.</summary>
/// <remarks>
/// When the scene changed, the renderer uploads its primitive arrays and its layer, clip and gradient tables to
/// storage buffers; when it was only edited in place, it uploads the edits. It then issues one instanced draw per
/// batch, with an image batch split where its page changes. Glyph atlases and image pages are uploaded as they
/// change.
/// <para>
/// At a backdrop's place in draw order the renderer ends its pass and copies the region under the backdrop out of the
/// target. It shrinks the copy by a box filter until the blur is a few texels wide, blurs it with a Gaussian across and
/// then down, and goes on drawing; the backdrop's shape samples the small blur where it draws.
/// </para>
/// <para>
/// Each kind of primitive has one storage buffer. It doubles to fit a frame, but never past the largest buffer the
/// device binds, and after 120 frames in a row that needed a quarter of it or less it shrinks to twice what they need.
/// A frame with more of one kind than that largest buffer holds is not drawn: it only clears the target, and
/// <see cref="GpuContext.Error"/> reports it, once until a frame fits again. Once the context's device is lost, the
/// renderer draws nothing and makes no WebGPU calls.
/// </para>
/// </remarks>
internal sealed unsafe partial class SceneRenderer : IDisposable
{
    readonly GpuContext _gpu;
    readonly int _generation;
    readonly WebGPU _api;
    readonly GlyphAtlas _atlas, _colorAtlas;
    readonly ImagePages _images;
    RenderPipelines _pipelines;
    readonly bool _subpixel, _shortcuts;
    readonly Texture* _atlasTex, _colorAtlasTex;
    readonly TextureView* _atlasView, _colorAtlasView;
    readonly Sampler* _sampler;
    readonly WgpuBuffer* _globals;
    GrowBuffer _quads, _shadows, _sprites, _layers, _clips, _gradients, _stops;
    BindGroup* _bindGroup;
    bool _disposed, _unsent = true;

    sealed class PageTexture
    {
        public Texture* Texture;
        public TextureView* View;
        public BindGroup* BindGroup;
        public int Generation, Uploaded;
        public Texels Texels;
        public long StreamFrame;
        public ImagePages.Page? Source;
        public nint[]? LayerViews, LayerGroups;

        public BindGroup* Group => LayerGroups is { } g ? (BindGroup*)g[Source!.Layer] : BindGroup;
    }
    readonly Dictionary<int, PageTexture> _pages = new();
    readonly List<int> _gone = new();
    int _pagesVersion = -1;
    readonly PageTexture _noImage;

    /// <summary>The format of targets that hold colors beyond sRGB's, and brighter than white: they are drawn in the same
    /// encoding as in 8 bits, so what lies within sRGB blends and looks as it does there.</summary>
    internal const TextureFormat WideFormat = TextureFormat.Rgba16float;

    static int s_live;

    /// <summary>How many renderers have been made and not disposed, for checks that closing a window frees its own.</summary>
    internal static int Live => Volatile.Read(ref s_live);

    /// <summary>Gets a value indicating whether the renderer can't draw: its device is lost, or the context has
    /// recovered onto another device, and what it made belongs to the old one.</summary>
    /// <value><see langword="true"/> when its owner should make a new renderer, or wait for the device.</value>
    internal bool Stale => _gpu.IsLost || _gpu.Generation != _generation;

    /// <summary>Gets the texture format of the targets the renderer draws into.</summary>
    /// <value>The format its pipelines were made for.</value>
    public TextureFormat Format { get; private set; }

    /// <summary>Has threads make the pipelines of the scenes to come before the first of them is drawn, on a platform where they do.</summary>
    /// <param name="curves">Whether those scenes look like having continuous corners.</param>
    public void Prepare(bool curves) => _pipelines.Prepare(curves);

    /// <summary>Represents the color the target is cleared to before the scene is drawn.</summary>
    /// <remarks>Subpixel text is drawn only over an opaque clear color; over a translucent one, glyphs are drawn in grayscale.</remarks>
    public Rgba ClearColor = Rgba.Hex(0x16181D);

    /// <summary>Initializes a new instance of the <see cref="SceneRenderer"/> class.</summary>
    /// <param name="gpu">The GPU context to draw with.</param>
    /// <param name="format">The texture format of the targets it will draw into.</param>
    /// <param name="text">The text system whose glyph atlases and image pages the scenes draw from.</param>
    /// <param name="shortcuts"><see langword="false"/> to work out every pixel in full, for tests that check the shader's shortcuts change none.</param>
    /// <param name="ranged">Whether a color drawn may lie outside 0 to 1, up to <see cref="Headroom"/>.</param>
    public SceneRenderer(GpuContext gpu, TextureFormat format, TextSystem text, bool shortcuts = true, bool ranged = false)
    {
        _gpu = gpu;
        _generation = gpu.Generation;
        gpu.Hold(_generation);
        _api = gpu.Api;
        _atlas = text.Atlas;
        _colorAtlas = text.ColorAtlas;
        _images = text.Images;
        var atlas = _atlas;
        Format = format;
        var device = gpu.Device;

        _subpixel = atlas.BytesPerPixel == 4;
        _shortcuts = shortcuts;
        IsRanged = ranged;
        _pipelines = gpu.Pipelines(format, _subpixel, shortcuts, ranged);
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.TextureBinding | TextureUsage.CopyDst,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D((uint)atlas.Size, (uint)atlas.Size, 1),
            Format = _subpixel ? TextureFormat.Rgba8Unorm : TextureFormat.R8Unorm,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        _atlasTex = GpuBytes.Create(_api, device, &td);
        _atlasView = _api.TextureCreateView(_atlasTex, null);
        td.Size = new Extent3D((uint)_colorAtlas.Size, (uint)_colorAtlas.Size, 1);
        td.Format = TextureFormat.Rgba8Unorm;
        _colorAtlasTex = GpuBytes.Create(_api, device, &td);
        _colorAtlasView = _api.TextureCreateView(_colorAtlasTex, null);
        var sd = new SamplerDescriptor
        {
            AddressModeU = AddressMode.ClampToEdge,
            AddressModeV = AddressMode.ClampToEdge,
            AddressModeW = AddressMode.ClampToEdge,
            MagFilter = FilterMode.Linear,
            MinFilter = FilterMode.Linear,
            MipmapFilter = MipmapFilterMode.Linear,
            LodMaxClamp = 32,
            MaxAnisotropy = 1,
        };
        _sampler = _api.DeviceCreateSampler(device, &sd);

        var gd = new BufferDescriptor { Size = 16, Usage = BufferUsage.Uniform | BufferUsage.CopyDst };
        _globals = GpuBytes.Create(_api, device, &gd);
        StorageLimit = gpu.MaxStorageBytes;
        _quads = new GrowBuffer(_api, device, 1024 * (ulong)sizeof(QuadPrim));
        _shadows = new GrowBuffer(_api, device, 64 * (ulong)sizeof(ShadowPrim));
        _sprites = new GrowBuffer(_api, device, 8192 * (ulong)sizeof(SpritePrim));
        _layers = new GrowBuffer(_api, device, 64 * (ulong)sizeof(LayerPrim));
        _clips = new GrowBuffer(_api, device, 16 * (ulong)sizeof(ClipPrim));
        _gradients = new GrowBuffer(_api, device, 16 * (ulong)sizeof(GradientPrim));
        _stops = new GrowBuffer(_api, device, 64 * (ulong)sizeof(GradientStop));
        RebuildBindGroup();
        _noImage = CreatePageTexture(1, 1, 1, 1, Texels.Srgb8);
        var clear = stackalloc byte[4];
        WriteTexels(_noImage, 0, 0, 0, 1, 1, clear, 4);
        Interlocked.Increment(ref s_live);
    }

    PageTexture CreatePageTexture(int w, int h, int levels, int layers, Texels texels)
    {
        var format = texels switch { Texels.Wide10 => TextureFormat.Rgb10A2Unorm, Texels.Float16 => TextureFormat.Rgba16float, _ => TextureFormat.Rgba8Unorm };
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.TextureBinding | TextureUsage.CopyDst,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D((uint)w, (uint)h, (uint)layers),
            Format = format,
            MipLevelCount = (uint)levels,
            SampleCount = 1,
        };
        var t = new PageTexture { Texture = GpuBytes.Create(_api, _gpu.Device, &td), Texels = texels };
        if (layers == 1)
        {
            t.View = _api.TextureCreateView(t.Texture, null);
            t.BindGroup = ImageGroup(t.View);
            return t;
        }
        t.LayerViews = new nint[layers];
        t.LayerGroups = new nint[layers];
        for (int i = 0; i < layers; i++)
        {
            var vd = new TextureViewDescriptor
            {
                Format = format,
                Dimension = TextureViewDimension.Dimension2D,
                BaseMipLevel = 0,
                MipLevelCount = (uint)levels,
                BaseArrayLayer = (uint)i,
                ArrayLayerCount = 1,
                Aspect = TextureAspect.All,
            };
            var view = _api.TextureCreateView(t.Texture, &vd);
            t.LayerViews[i] = (nint)view;
            t.LayerGroups[i] = (nint)ImageGroup(view);
        }
        t.View = (TextureView*)t.LayerViews[0];
        t.BindGroup = (BindGroup*)t.LayerGroups[0];
        return t;
    }

    BindGroup* ImageGroup(TextureView* view)
    {
        var e = new BindGroupEntry { Binding = 0, TextureView = view };
        var d = new BindGroupDescriptor { Layout = _pipelines.ImageBindings, EntryCount = 1, Entries = &e };
        return _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    void ReleasePageTexture(PageTexture t)
    {
        if (t.LayerGroups is { } groups)
        {
            for (int i = 0; i < groups.Length; i++)
            {
                _api.BindGroupRelease((BindGroup*)groups[i]);
                _api.TextureViewRelease((TextureView*)t.LayerViews![i]);
            }
        }
        else
        {
            _api.BindGroupRelease(t.BindGroup);
            _api.TextureViewRelease(t.View);
        }
        GpuBytes.Releasing(_api, t.Texture);
        _api.TextureDestroy(t.Texture);
        _api.TextureRelease(t.Texture);
    }

    void WriteTexels(PageTexture to, int level, int x, int y, int w, int h, byte* px, int length, int layer = 0) =>
        WriteTexels(new TextureWrite((nint)to.Texture, level, layer, x, y, w, h), to.Texels.Bytes(), px, length);

    void WriteTexels(in TextureWrite to, int texel, byte* px, int length)
    {
        Written?.Add(to);
        var dst = new ImageCopyTexture { Texture = (Texture*)to.Texture, MipLevel = (uint)to.Level, Origin = new Origin3D((uint)to.X, (uint)to.Y, (uint)to.Layer), Aspect = TextureAspect.All };
        var layout = new TextureDataLayout { BytesPerRow = (uint)(to.W * texel), RowsPerImage = (uint)to.H };
        var size = new Extent3D((uint)to.W, (uint)to.H, 1);
        _api.QueueWriteTexture(_gpu.Queue, &dst, px, (nuint)length, &layout, &size);
    }

    /// <summary>Gets or sets where every write to a texture is noted, for tests that no frame writes to a <see cref="TextureBlocks">block</see> twice.</summary>
    /// <value>The list written to, or <see langword="null"/> to note none.</value>
    internal List<TextureWrite>? Written { get; set; }

    /// <summary>Bring this renderer's page textures in step with the image pages: new pages, emptied ones, new texels.</summary>
    void UploadImages()
    {
        if (_images.Version != _pagesVersion)
        {
            _gone.Clear();
            foreach (var id in _pages.Keys)
            {
                if (!_images.HasPage(id))
                {
                    _gone.Add(id);
                }
            }

            foreach (var id in _gone)
            {
                ReleasePageTexture(_pages[id]);
                _pages.Remove(id);
            }
            _pagesVersion = _images.Version;
        }
        for (int i = 0; i < _images.PageCount; i++)
        {
            var page = _images.PageAt(i);
            int id = page.Id;
            if (!_pages.TryGetValue(id, out var t))
            {
                t = CreatePageTexture(page.Width, page.Height, page.Levels, page.Layers, page.Texels);
                t.Generation = page.Generation;
                t.Source = page;
                _pages.Add(id, t);
            }
            if (page.Image is ImageStream stream)
            {
                lock (stream.Reading)
                {
                    if (stream.FramesWritten != t.StreamFrame)
                    {
                        t.StreamFrame = stream.FramesWritten;
                        fixed (byte* p = stream.Show())
                        {
                            WriteTexels(t, 0, 0, 0, page.Width, page.Height, p, page.Width * page.Height * 4);
                        }
                    }
                }

                continue;
            }

            if (t.Generation != page.Generation) { t.Generation = page.Generation; t.Uploaded = 0; }
            var uploads = page.Uploads;
            for (; t.Uploaded < uploads.Count; t.Uploaded++)
            {
                var (level, layer, x, y, w, h, px) = uploads[t.Uploaded];
                fixed (byte* p = px)
                {
                    WriteTexels(t, level, x, y, w, h, p, px.Length, layer);
                }
            }
        }
    }

    void RebuildBindGroup()
    {
        if (_bindGroup != null)
        {
            _api.BindGroupRelease(_bindGroup);
        }

        var e = stackalloc BindGroupEntry[11];
        e[0] = new BindGroupEntry { Binding = 0, Buffer = _globals, Size = 16 };
        e[1] = new BindGroupEntry { Binding = 1, Buffer = _quads.Buffer, Size = _quads.Size };
        e[2] = new BindGroupEntry { Binding = 2, Buffer = _shadows.Buffer, Size = _shadows.Size };
        e[3] = new BindGroupEntry { Binding = 3, Buffer = _sprites.Buffer, Size = _sprites.Size };
        e[4] = new BindGroupEntry { Binding = 4, TextureView = _atlasView };
        e[5] = new BindGroupEntry { Binding = 5, Sampler = _sampler };
        e[6] = new BindGroupEntry { Binding = 6, Buffer = _stops.Buffer, Size = _stops.Size };
        e[7] = new BindGroupEntry { Binding = 7, TextureView = _colorAtlasView };
        e[8] = new BindGroupEntry { Binding = 8, Buffer = _layers.Buffer, Size = _layers.Size };
        e[9] = new BindGroupEntry { Binding = 9, Buffer = _clips.Buffer, Size = _clips.Size };
        e[10] = new BindGroupEntry { Binding = 10, Buffer = _gradients.Buffer, Size = _gradients.Size };
        var d = new BindGroupDescriptor { Layout = _pipelines.Bindings, EntryCount = 11, Entries = e };
        _bindGroup = _api.DeviceCreateBindGroup(_gpu.Device, &d);
    }

    int _uploadedTiles, _uploadedColorTiles;
    int _atlasGeneration, _colorAtlasGeneration;

    int _heldScene, _heldVersion = -1;

    /// <summary>Write the scene's gradients and their stops, side colours among them, and say how many bytes that was.</summary>
    long UploadFills(Scene scene)
    {
        fixed (GradientPrim* p = scene.Gradients)
        {
            _api.QueueWriteBuffer(_gpu.Queue, _gradients.Buffer, 0, p, (nuint)(scene.GradientCount * sizeof(GradientPrim)));
        }

        if (scene.GradientStopCount > 0)
        {
            fixed (GradientStop* p = scene.GradientStops)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _stops.Buffer, 0, p, (nuint)(scene.GradientStopCount * sizeof(GradientStop)));
            }
        }

        return (long)scene.GradientCount * sizeof(GradientPrim) + (long)scene.GradientStopCount * sizeof(GradientStop);
    }

    void UploadAtlas()
    {
        Upload(_atlas, _atlasTex, ref _uploadedTiles, ref _atlasGeneration);
        Upload(_colorAtlas, _colorAtlasTex, ref _uploadedColorTiles, ref _colorAtlasGeneration);
    }

    /// <summary>The most bytes of an atlas put together for one write, unless a row of blocks takes more.</summary>
    const int BandBytes = 256 * 1024;

    /// <summary>
    /// Writes the tiles added since the last frame as one area, with what lies between them, or all of an atlas that was
    /// emptied. A large area goes in bands of whole rows of <see cref="TextureBlocks"/>, so no two writes share a block, as
    /// a write for each tile did.
    /// </summary>
    void Upload(GlyphAtlas atlas, Texture* texture, ref int uploaded, ref int generation)
    {
        bool emptied = generation != atlas.Generation;
        if (!emptied && uploaded == atlas.RasterizedCount)
        {
            return;
        }

        var (x, y, w, h) = emptied ? (0, 0, atlas.Size, atlas.Size) : atlas.AreaFrom(uploaded);
        generation = atlas.Generation;
        uploaded = atlas.RasterizedCount;
        int band = Math.Max(1, BandBytes / (w * atlas.BytesPerPixel * TextureBlocks.Side)) * TextureBlocks.Side;
        for (int end = y + h; y < end;)
        {
            int rows = Math.Min(end, y / TextureBlocks.Side * TextureBlocks.Side + band) - y;
            var px = atlas.Texels(x, y, w, rows);
            fixed (byte* p = px)
            {
                WriteTexels(new TextureWrite((nint)texture, 0, 0, x, y, w, rows), atlas.BytesPerPixel, p, px.Length);
            }

            y += rows;
        }
    }

    /// <summary>Draws a scene into a texture view, clearing it to <see cref="ClearColor"/> first.</summary>
    /// <param name="scene">The finished scene to draw.</param>
    /// <param name="target">The texture view to draw into, in the renderer's <see cref="Format"/>.</param>
    /// <param name="wait"><see langword="true"/> to block until the GPU has finished the frame; <see langword="false"/> to return once it is submitted.</param>
    /// <returns>The frame's timing, draw calls and uploaded bytes.</returns>
    /// <remarks>The scene's in-place edits are marked uploaded, so the next frame of the same scene uploads only what changes after this one.</remarks>
    public GpuFrameStats Render(Scene scene, TextureView* target, bool wait) => Render(scene, null, target, wait);

    /// <summary>Draws a scene into a target, clearing it to <see cref="ClearColor"/> first, and blurring behind its backdrops.</summary>
    /// <param name="scene">The finished scene to draw.</param>
    /// <param name="targetTexture">The texture <paramref name="target"/> views, which backdrop blurs copy from; it needs <see cref="TextureUsage.CopySrc"/>. Without it the scene's backdrops draw nothing.</param>
    /// <param name="target">The view to draw into.</param>
    /// <param name="wait"><see langword="true"/> to wait for the GPU to finish, so the stats include its time.</param>
    /// <returns>What the frame took and drew, with the errors it caused; all zero, without drawing, once the device is
    /// lost.</returns>
    public GpuFrameStats Render(Scene scene, Texture* targetTexture, TextureView* target, bool wait)
    {
        var one = new SceneTarget { Texture = targetTexture, View = target };
        return Render(scene, &one, 1, wait);
    }

    /// <summary>Draws a scene whose levels go into targets of their own, which the system shows its views between.</summary>
    /// <param name="scene">The finished scene to draw.</param>
    /// <param name="targets">The targets of the levels, the window's own first. Each after it is cleared to nothing; a level without one is drawn into the target before it.</param>
    /// <param name="targetCount">The number of targets.</param>
    /// <param name="wait"><see langword="true"/> to wait for the GPU to finish, so the stats include its time.</param>
    /// <returns>What the frame took and drew, as the other overloads return it.</returns>
    public GpuFrameStats Render(Scene scene, SceneTarget* targets, int targetCount, bool wait)
    {
        var targetTexture = targets[0].Texture;
        var target = targets[0].View;
        ObjectDisposedException.ThrowIf(_disposed, this);
        var stats = new GpuFrameStats();
        if (Stale)
        {
            return stats;
        }

        _unsent = true;
        int errors = _gpu.ErrorCount;
        _pipelines.Start(scene.HasCurves);
        long t0 = Stopwatch.GetTimestamp();
        UploadAtlas();
        UploadImages();

        ulong quads = (ulong)(scene.QuadCount + scene.BackdropCount + 2 * scene.GlassCount + scene.GlassGroupCount) * (ulong)sizeof(QuadPrim);
        ulong shadows = (ulong)scene.ShadowCount * (ulong)sizeof(ShadowPrim);
        ulong sprites = (ulong)(scene.SpriteCount + scene.ColorSpriteCount + scene.ImageCount) * (ulong)sizeof(SpritePrim);
        ulong layers = (ulong)scene.LayerCount * (ulong)sizeof(LayerPrim);
        ulong clips = (ulong)scene.ClipCount * (ulong)sizeof(ClipPrim);
        ulong gradients = (ulong)scene.GradientCount * (ulong)sizeof(GradientPrim);
        ulong stops = (ulong)scene.GradientStopCount * (ulong)sizeof(GradientStop);
        ulong limit = StorageLimit & ~15UL;
        bool draw = quads <= limit && shadows <= limit && sprites <= limit && layers <= limit && clips <= limit
            && gradients <= limit && stops <= limit;
        bool grew = false;
        if (draw)
        {
            _tooLarge = false;
            grew = _quads.Fit(quads, limit) | _shadows.Fit(shadows, limit) | _sprites.Fit(sprites, limit)
                | _layers.Fit(layers, limit) | _clips.Fit(clips, limit) | _gradients.Fit(gradients, limit)
                | _stops.Fit(stops, limit);
        }
        else
        {
            RefuseTooLarge(scene, limit);
        }

        if (grew)
        {
            RebuildBindGroup();
        }

        var vp = scene.ViewportDevice;
        var globals = stackalloc float[4] { vp.Width, vp.Height, Headroom, IsWide ? 1 : 0 };
        _api.QueueWriteBuffer(_gpu.Queue, _globals, 0, globals, 16);
        if (!draw)
        {
            _heldVersion = -1;
        }
        else if (grew || scene.Id != _heldScene || scene.Version != _heldVersion)
        {
            if (scene.QuadCount > 0)
            {
                fixed (QuadPrim* p = scene.SortedQuads)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, 0, p, (nuint)(scene.QuadCount * sizeof(QuadPrim)));
                }
            }

            if (scene.ShadowCount > 0)
            {
                fixed (ShadowPrim* p = scene.SortedShadows)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _shadows.Buffer, 0, p, (nuint)(scene.ShadowCount * sizeof(ShadowPrim)));
                }
            }

            if (scene.SpriteCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, 0, p, (nuint)(scene.SpriteCount * sizeof(SpritePrim)));
                }
            }

            if (scene.ColorSpriteCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedColorSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)(scene.SpriteCount * sizeof(SpritePrim)), p, (nuint)(scene.ColorSpriteCount * sizeof(SpritePrim)));
                }
            }

            if (scene.ImageCount > 0)
            {
                fixed (SpritePrim* p = scene.SortedImages)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)((scene.SpriteCount + scene.ColorSpriteCount) * sizeof(SpritePrim)), p, (nuint)(scene.ImageCount * sizeof(SpritePrim)));
                }
            }

            fixed (LayerPrim* p = scene.Layers)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _layers.Buffer, 0, p, (nuint)(scene.LayerCount * sizeof(LayerPrim)));
            }

            fixed (ClipPrim* p = scene.Clips)
            {
                _api.QueueWriteBuffer(_gpu.Queue, _clips.Buffer, 0, p, (nuint)(scene.ClipCount * sizeof(ClipPrim)));
            }

            long fills = UploadFills(scene);

            _heldScene = scene.Id;
            _heldVersion = scene.Version;
            if (IsRanged)
            {
                _sceneBrightest = BrightestOf(scene);
            }

            stats.UploadedBytes = (long)scene.QuadCount * sizeof(QuadPrim) + (long)scene.ShadowCount * sizeof(ShadowPrim)
                + (long)(scene.SpriteCount + scene.ColorSpriteCount + scene.ImageCount) * sizeof(SpritePrim)
                + (long)scene.LayerCount * sizeof(LayerPrim) + (long)scene.ClipCount * sizeof(ClipPrim) + fills;
        }
        else
        {
            if (scene.TryGetEditedQuads(out int start, out int count))
            {
                fixed (QuadPrim* p = scene.SortedQuads)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _quads.Buffer, (ulong)(start * sizeof(QuadPrim)), p + start, (nuint)(count * sizeof(QuadPrim)));
                }

                stats.UploadedBytes = (long)count * sizeof(QuadPrim);
            }
            if (scene.TryGetEditedSprites(out int sStart, out int sCount))
            {
                fixed (SpritePrim* p = scene.SortedSprites)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _sprites.Buffer, (ulong)(sStart * sizeof(SpritePrim)), p + sStart, (nuint)(sCount * sizeof(SpritePrim)));
                }

                stats.UploadedBytes += (long)sCount * sizeof(SpritePrim);
            }
            if (scene.LayersEdited)
            {
                fixed (LayerPrim* p = scene.Layers)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _layers.Buffer, 0, p, (nuint)(scene.LayerCount * sizeof(LayerPrim)));
                }

                stats.UploadedBytes += (long)scene.LayerCount * sizeof(LayerPrim);
            }
            if (scene.ClipsEdited)
            {
                fixed (ClipPrim* p = scene.Clips)
                {
                    _api.QueueWriteBuffer(_gpu.Queue, _clips.Buffer, 0, p, (nuint)(scene.ClipCount * sizeof(ClipPrim)));
                }

                stats.UploadedBytes += (long)scene.ClipCount * sizeof(ClipPrim);
            }
            if (scene.FillsEdited)
            {
                stats.UploadedBytes += UploadFills(scene);
            }

            if (IsRanged && stats.UploadedBytes > 0)
            {
                _sceneBrightest = BrightestOf(scene);
            }
        }
        scene.ClearEdits();
        if (IsRanged)
        {
            Brightest = MathF.Max(draw ? _sceneBrightest : 1, BrightnessOf(ClearColor));
        }

        int slot = 0;
        _blurFrame++;
        bool blurs = draw && scene.ReadsTarget && PrepareUnder(scene, targetTexture != null);

        var enc = _api.DeviceCreateCommandEncoder(_gpu.Device, null);
        var c = ShownClear();
        var ca = new RenderPassColorAttachment { View = target, LoadOp = LoadOp.Clear, StoreOp = StoreOp.Store, ClearValue = new WgpuColor(c.R, c.G, c.B, c.A) };
        var rp = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &ca };
        var pass = _api.CommandEncoderBeginRenderPass(enc, &rp);
        _api.RenderPassEncoderSetBindGroup(pass, 0, _bindGroup, 0, null);
        _api.RenderPassEncoderSetBindGroup(pass, 1, _noImage.BindGroup, 0, null);
        PrimitiveKind? current = null;
        var images = scene.SortedImages;
        BindGroup* boundGroup = null;
        uint colorBase = (uint)scene.SpriteCount, imageBase = (uint)(scene.SpriteCount + scene.ColorSpriteCount);
        bool subpixel = _subpixel && ClearColor.A >= 1;
        int level = 0;
        _under = targets;
        _underCount = 0;
        var batches = draw ? scene.Batches : s_noBatches;
        for (int at = 0; at < batches.Count; at++)
        {
            var b = batches[at];
            while (level + 1 < scene.LevelCount && at >= scene.LevelStart(level + 1))
            {
                level++;
                if (level < targetCount && targets[level].View != null)
                {
                    _api.RenderPassEncoderEnd(pass);
                    _api.RenderPassEncoderRelease(pass);
                    targetTexture = targets[level].Texture;
                    target = targets[level].View;
                    _underCount = level;
                    pass = Resume(enc, target, clear: true);
                    _api.RenderPassEncoderSetBindGroup(pass, 1, _noImage.BindGroup, 0, null);
                    subpixel = false;
                    current = null;
                    boundGroup = null;
                }
            }

            if (b.Kind == PrimitiveKind.Glass)
            {
                pass = DrawGlass(scene, enc, pass, targetTexture, target, b, ref slot, ref stats);
                current = null;
                boundGroup = null;
                continue;
            }

            if (b.Kind == PrimitiveKind.Backdrop)
            {
                for (int i = b.Start; blurs && i < b.Start + b.Count; i++)
                {
                    _api.RenderPassEncoderEnd(pass);
                    _api.RenderPassEncoderRelease(pass);
                    var group = EncodeBlur(enc, targetTexture, i, ref slot);
                    pass = Resume(enc, target);
                    if (group == null)
                    {
                        _api.RenderPassEncoderSetBindGroup(pass, 1, _noImage.BindGroup, 0, null);
                        continue;
                    }

                    _api.RenderPassEncoderSetBindGroup(pass, 1, group, 0, null);
                    _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.Backdrop, scene.HasCurves));
                    _api.RenderPassEncoderDraw(pass, 4, 1, 0, (uint)(scene.QuadCount + i));
                    stats.DrawCalls++;
                }

                current = null;
                boundGroup = null;
                continue;
            }

            if (subpixel && b.Kind == PrimitiveKind.Sprite)
            {
                _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.SpriteRed, scene.HasCurves));
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.SpriteGreen, scene.HasCurves));
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(PipelineKind.SpriteBlue, scene.HasCurves));
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, (uint)b.Start);
                stats.DrawCalls += 3;
                current = null;
                continue;
            }
            if (b.Kind != current)
            {
                _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(b.Kind switch
                {
                    PrimitiveKind.Quad => PipelineKind.Quad,
                    PrimitiveKind.Shadow => PipelineKind.Shadow,
                    PrimitiveKind.ColorSprite => PipelineKind.ColorSprite,
                    PrimitiveKind.Image => PipelineKind.Image,
                    _ => PipelineKind.Sprite,
                }, scene.HasCurves));
                current = b.Kind;
            }
            if (b.Kind == PrimitiveKind.Quad && _shortcuts && DrawQuads(scene, pass, b, ref stats))
            {
                current = null;
                continue;
            }

            if (b.Kind != PrimitiveKind.Image)
            {
                uint first = b.Kind switch { PrimitiveKind.ColorSprite => colorBase, _ => 0 } + (uint)b.Start;
                _api.RenderPassEncoderDraw(pass, 4, (uint)b.Count, 0, first);
                stats.DrawCalls++;
                continue;
            }
            int end = b.Start + b.Count;
            bool wideImages = false;
            for (int i = b.Start; i < end;)
            {
                int page = (int)images[i].Texture;
                int j = i + 1;
                while (j < end && images[j].Texture == page)
                {
                    j++;
                }

                if (!_pages.TryGetValue(page, out var t)) { i = j; continue; }
                if (t.Texels != Texels.Srgb8 != wideImages)
                {
                    wideImages = !wideImages;
                    _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(wideImages ? PipelineKind.WideImage : PipelineKind.Image, scene.HasCurves));
                }

                var group = t.Group;
                if (group != boundGroup)
                {
                    _api.RenderPassEncoderSetBindGroup(pass, 1, group, 0, null);
                    boundGroup = group;
                }
                _api.RenderPassEncoderDraw(pass, 4, (uint)(j - i), 0, imageBase + (uint)i);
                stats.DrawCalls++;
                i = j;
            }

            if (wideImages)
            {
                current = null;
            }
        }
        _api.RenderPassEncoderEnd(pass);
        _under = null;
        UploadBlurParams(slot);

        var cb = _api.CommandEncoderFinish(enc, null);
        _api.QueueSubmit(_gpu.Queue, 1, &cb);
        _unsent = false;
        Submissions++;
        _api.CommandBufferRelease(cb);
        _api.RenderPassEncoderRelease(pass);
        _api.CommandEncoderRelease(enc);
        TrimScratch(ScratchFrames);
        long t1 = Stopwatch.GetTimestamp();
        stats.EncodeMs = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds;
        if (wait)
        {
            _gpu.WaitIdle();
            stats.GpuWaitMs = Stopwatch.GetElapsedTime(t1).TotalMilliseconds;
        }

        stats.Errors = _gpu.ErrorCount - errors;
        return stats;
    }

    /// <summary>The points of a frame between two boxes, as the shaders draw it.</summary>
    const uint FramePoints = 10;

    /// <summary>How many device pixels a box covers from which on its inside is drawn apart from its edges.</summary>
    const float LargeBox = 128 * 128;

    /// <summary>The pipeline for the inside of a box that is worth drawing in two parts, or <see cref="PipelineKind.Quad"/> for any other.</summary>
    static PipelineKind InsideOf(Scene scene, in QuadPrim q)
    {
        if (q.Bounds.Width * q.Bounds.Height < LargeBox || q.Shape != QuadShape.Box)
        {
            return PipelineKind.Quad;
        }

        if (q.Gradient is 0 or >= QuadPrim.GradientCovered)
        {
            return PipelineKind.LargeSolid;
        }

        ref readonly var g = ref scene.Gradients[q.Gradient];
        return g.Kind != GradientPrim.TwoCircles && g.Spread == 0 && g.StopCount is > 0 and <= 4
            && (g.I11, g.I12, g.I21, g.I22, g.I31, g.I32) == (1, 0, 0, 1, 0, 0) ? PipelineKind.LargeGradient : PipelineKind.Quad;
    }

    /// <summary>Draws a batch of boxes, the large ones in two parts each. False, having drawn nothing, where none is large.</summary>
    bool DrawQuads(Scene scene, RenderPassEncoder* pass, PrimitiveBatch batch, ref GpuFrameStats stats)
    {
        int end = batch.Start + batch.Count, from = batch.Start;
        for (int i = from; i < end; i++)
        {
            var inside = InsideOf(scene, in scene.SortedQuads[i]);
            if (inside == PipelineKind.Quad)
            {
                continue;
            }

            Draw(PipelineKind.Quad, 4, from, i, ref stats);
            Draw(PipelineKind.LargeFrame, FramePoints, i, i + 1, ref stats);
            Draw(inside, 4, i, i + 1, ref stats);
            from = i + 1;
        }

        if (from == batch.Start)
        {
            return false;
        }

        Draw(PipelineKind.Quad, 4, from, end, ref stats);
        return true;

        void Draw(PipelineKind kind, uint points, int first, int until, ref GpuFrameStats stats)
        {
            if (first < until)
            {
                _api.RenderPassEncoderSetPipeline(pass, _pipelines.Get(kind, scene.HasCurves));
                _api.RenderPassEncoderDraw(pass, points, (uint)(until - first), 0, (uint)first);
                stats.DrawCalls++;
            }
        }
    }

    /// <summary>Goes on drawing over what a pass before drew.</summary>
    RenderPassEncoder* Resume(CommandEncoder* enc, TextureView* target, bool clear = false)
    {
        var over = new RenderPassColorAttachment { View = target, LoadOp = clear ? LoadOp.Clear : LoadOp.Load, StoreOp = StoreOp.Store };
        var resumed = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &over };
        var pass = _api.CommandEncoderBeginRenderPass(enc, &resumed);
        _api.RenderPassEncoderSetBindGroup(pass, 0, _bindGroup, 0, null);
        return pass;
    }

    static readonly List<PrimitiveBatch> s_noBatches = [];

    bool _tooLarge;

    /// <summary>Gets or sets the largest storage buffer the renderer makes, which is the device's limit unless a
    /// test lowers it.</summary>
    /// <value>Bytes.</value>
    internal ulong StorageLimit { get; set; }

    /// <summary>Gets how many frames the renderer has submitted, for tests that check a lost device gets none.</summary>
    /// <value>The count since the renderer was made.</value>
    internal int Submissions { get; private set; }

    /// <summary>Gets the size of the quad buffer, for tests of its growing and shrinking.</summary>
    /// <value>Bytes.</value>
    internal ulong QuadBufferBytes => _quads.Size;

    void RefuseTooLarge(Scene scene, ulong limit)
    {
        if (_tooLarge)
        {
            return;
        }

        _tooLarge = true;
        _gpu.Report(GpuErrorKind.SceneTooLarge,
            "The scene has more primitives of one kind than the GPU's largest storage buffer, " + limit
            + " bytes, holds (" + scene.QuadCount + " quads, " + scene.ShadowCount + " shadows, "
            + (scene.SpriteCount + scene.ColorSpriteCount + scene.ImageCount) + " glyphs and images, " + scene.LayerCount
            + " layers, " + scene.ClipCount + " clips, " + scene.GradientStopCount + " gradient stops), so it was not "
            + "drawn. Frames are drawn again once one fits; this is reported once until then.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Interlocked.Decrement(ref s_live);
        if (!Stale)
        {
            _api.QueueSubmit(_gpu.Queue, 0, null);
            _unsent = false;
        }

        DisposeGlass();
        DisposeBackdrops();
        if (_bindGroup != null)
        {
            _api.BindGroupRelease(_bindGroup);
        }

        _quads.Dispose(); _shadows.Dispose(); _sprites.Dispose();
        _layers.Dispose(); _clips.Dispose(); _gradients.Dispose(); _stops.Dispose();
        foreach (var t in _pages.Values)
        {
            ReleasePageTexture(t);
        }

        _pages.Clear();
        ReleasePageTexture(_noImage);
        GpuBytes.Releasing(_api, _globals);
        _api.BufferRelease(_globals);
        _api.TextureViewRelease(_atlasView);
        GpuBytes.Releasing(_api, _atlasTex);
        _api.TextureRelease(_atlasTex);
        _api.TextureViewRelease(_colorAtlasView);
        GpuBytes.Releasing(_api, _colorAtlasTex);
        _api.TextureRelease(_colorAtlasTex);
        _api.SamplerRelease(_sampler);
        _gpu.Let(_generation, _unsent);
    }

    struct GrowBuffer : IDisposable
    {
        const int ShrinkAfter = 120;

        readonly WebGPU _api;
        readonly Device* _device;
        readonly ulong _initial;
        public WgpuBuffer* Buffer;
        public ulong Size;
        int _small;

        public GrowBuffer(WebGPU api, Device* device, ulong size)
        {
            _api = api; _device = device; Size = 0; Buffer = null; _initial = size; _small = 0;
            Allocate(size);
        }

        void Allocate(ulong size)
        {
            if (Buffer != null) { GpuBytes.Releasing(_api, Buffer); _api.BufferDestroy(Buffer); _api.BufferRelease(Buffer); }
            var d = new BufferDescriptor { Size = size, Usage = BufferUsage.Storage | BufferUsage.CopyDst };
            Buffer = GpuBytes.Create(_api, _device, &d);
            Size = size;
        }

        /// <summary>
        /// Fit <paramref name="needed"/> bytes, which the caller has checked is within <paramref name="limit"/>:
        /// grow by doubling but never past the limit, and after <see cref="ShrinkAfter"/> frames in a row that needed
        /// a quarter of the buffer or less, shrink to twice what the last one needed. Returns true if reallocated,
        /// which loses the contents.
        /// </summary>
        public bool Fit(ulong needed, ulong limit)
        {
            if (needed > Size)
            {
                ulong s = Size;
                while (s < needed)
                {
                    s *= 2;
                }

                _small = 0;
                Allocate(Math.Max(needed, Math.Min(s, limit)));
                return true;
            }

            if (Size <= _initial || needed > Size / 4)
            {
                _small = 0;
                return false;
            }

            if (++_small < ShrinkAfter)
            {
                return false;
            }

            _small = 0;
            ulong to = _initial;
            while (to < needed * 2)
            {
                to *= 2;
            }

            if (to >= Size)
            {
                return false;
            }

            Allocate(to);
            return true;
        }

        public void Dispose()
        {
            if (Buffer != null) { GpuBytes.Releasing(_api, Buffer); _api.BufferDestroy(Buffer); _api.BufferRelease(Buffer); Buffer = null; }
        }
    }
}

/// <summary>Represents what one level of a scene is drawn into.</summary>
internal unsafe struct SceneTarget
{
    /// <summary>Represents the texture, which blurs and glass copy from; <see langword="null"/> if it can't be copied from.</summary>
    public Texture* Texture;

    /// <summary>Represents the view of the texture that is drawn into; <see langword="null"/> for a level that has no target of its own.</summary>
    public TextureView* View;
}

/// <summary>Represents a texture to render into offscreen and read back to the CPU, for benchmarks, tests and screenshots.</summary>
internal sealed unsafe class OffscreenTarget : IDisposable
{
    readonly GpuContext _gpu;
    readonly int _generation;
    bool _disposed;

    /// <summary>Gets a value indicating whether the texture belongs to a device the context no longer draws with.</summary>
    /// <value><see langword="true"/> while the device is lost and after the context recovers onto another.</value>
    internal bool Stale => _gpu.IsLost || _gpu.Generation != _generation;

    /// <summary>Gets the texture rendered into.</summary>
    /// <value>The texture, in <see cref="Format"/>.</value>
    public Texture* Texture { get; }

    /// <summary>Gets a view of the texture, to pass to <see cref="SceneRenderer.Render(Scene, Texture*, TextureView*, bool)"/>.</summary>
    /// <value>The texture's view.</value>
    public TextureView* View { get; }

    /// <summary>Gets the texture's width.</summary>
    /// <value>The width in pixels.</value>
    public uint Width { get; }

    /// <summary>Gets the texture's height.</summary>
    /// <value>The height in pixels.</value>
    public uint Height { get; }

    /// <summary>Represents the format of a texture that isn't given one: 8-bit RGBA, not sRGB-encoded.</summary>
    public const TextureFormat Format = TextureFormat.Rgba8Unorm;

    /// <summary>Gets the texture's own format.</summary>
    /// <value><see cref="Format"/>, or <see cref="SceneRenderer.WideFormat"/>, which holds colors beyond sRGB's too.</value>
    public TextureFormat Holds { get; }

    /// <summary>Initializes a new instance of the <see cref="OffscreenTarget"/> class.</summary>
    /// <param name="gpu">The GPU context to make the texture on.</param>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="format">The texture's format, which is that of the renderer that draws into it.</param>
    public OffscreenTarget(GpuContext gpu, uint width, uint height, TextureFormat format = Format)
    {
        Holds = format;
        _gpu = gpu;
        _generation = gpu.Generation;
        gpu.Hold(_generation);
        Width = width; Height = height;
        var td = new TextureDescriptor
        {
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySrc,
            Dimension = TextureDimension.Dimension2D,
            Size = new Extent3D(width, height, 1),
            Format = format,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        Texture = GpuBytes.Create(gpu.Api, gpu.Device, &td);
        View = gpu.Api.TextureCreateView(Texture, null);
    }

    /// <summary>Copies the texture back to the CPU, waiting for the GPU to finish.</summary>
    /// <returns>The pixels as tightly packed 8-bit RGBA, rows top to bottom. Colors beyond sRGB's are held to it.</returns>
    /// <exception cref="InvalidOperationException">The GPU could not map the copy for reading, or its device is lost.</exception>
    /// <exception cref="ObjectDisposedException">The target is disposed.</exception>
    public byte[] ReadPixels()
    {
        var pixels = new byte[Width * Height * 4];
        ReadPixels(0, 0, Width, Height, pixels);
        return pixels;
    }

    /// <summary>Copies a part of the texture back to the CPU, waiting for the GPU to finish.</summary>
    /// <param name="x">The part's left edge.</param>
    /// <param name="y">Its top edge.</param>
    /// <param name="width">Its width, no further than the texture's right edge.</param>
    /// <param name="height">Its height, no further than the texture's bottom edge.</param>
    /// <param name="pixels">
    /// Takes the pixels, 4 bytes each, tightly packed, rows top to bottom: in the texture's format, and in RGBA for one of
    /// 16-bit floats, whose colors beyond sRGB's are held to it.
    /// </param>
    /// <exception cref="InvalidOperationException">The GPU could not map the copy for reading, or its device is lost.</exception>
    /// <exception cref="ObjectDisposedException">The target is disposed.</exception>
    public void ReadPixels(uint x, uint y, uint width, uint height, Span<byte> pixels)
    {
        if (!IsWide)
        {
            ReadBytes(x, y, width, height, 4, pixels);
            return;
        }

        var colors = new Half[width * height * 4];
        ReadBytes(x, y, width, height, 8, MemoryMarshal.AsBytes(colors.AsSpan()));
        for (int i = 0; i < colors.Length; i++)
        {
            pixels[i] = (byte)(Math.Clamp((float)colors[i], 0, 1) * 255 + 0.5f);
        }
    }

    /// <summary>Copies the texture back to the CPU as it is, waiting for the GPU to finish.</summary>
    /// <returns>The pixels as tightly packed RGBA, rows top to bottom, in extended sRGB: below 0 and above 1 where the
    /// texture holds a color beyond sRGB's, or one brighter than white.</returns>
    /// <exception cref="InvalidOperationException">The GPU could not map the copy for reading, or its device is lost.</exception>
    /// <exception cref="ObjectDisposedException">The target is disposed.</exception>
    public Half[] ReadColors()
    {
        var colors = new Half[Width * Height * 4];
        if (IsWide)
        {
            ReadBytes(0, 0, Width, Height, 8, MemoryMarshal.AsBytes(colors.AsSpan()));
            return colors;
        }

        var pixels = ReadPixels();
        for (int i = 0; i < pixels.Length; i++)
        {
            colors[i] = (Half)(pixels[i] / 255f);
        }

        return colors;
    }

    bool IsWide => Holds == SceneRenderer.WideFormat;

    void ReadBytes(uint x, uint y, uint width, uint height, uint texel, Span<byte> pixels)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Stale)
        {
            throw new InvalidOperationException("Iodine: The GPU device was lost, so the texture has no pixels to read.");
        }

        var api = _gpu.Api;
        uint row = (width * texel + 255) / 256 * 256;
        var bd = new BufferDescriptor { Size = row * height, Usage = BufferUsage.MapRead | BufferUsage.CopyDst };
        var buf = GpuBytes.Create(api, _gpu.Device, &bd);
        var enc = api.DeviceCreateCommandEncoder(_gpu.Device, null);
        var src = new ImageCopyTexture { Texture = Texture, Origin = new Origin3D(x, y, 0), Aspect = TextureAspect.All };
        var dst = new ImageCopyBuffer { Buffer = buf, Layout = new TextureDataLayout { BytesPerRow = row, RowsPerImage = height } };
        var ext = new Extent3D(width, height, 1);
        api.CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &ext);
        var cb = api.CommandEncoderFinish(enc, null);
        api.QueueSubmit(_gpu.Queue, 1, &cb);
        var answer = GpuContext.Asking();
        api.BufferMapAsync(buf, MapMode.Read, 0, row * height, new PfnBufferMapCallback(&GpuContext.Mapped), answer);
        var status = (BufferMapAsyncStatus?)_gpu.Await(answer);
        if (status != BufferMapAsyncStatus.Success)
        {
            GpuBytes.Releasing(api, buf);
            api.BufferDestroy(buf);
            api.BufferRelease(buf);
            throw new InvalidOperationException(status is { } failed
                ? $"Iodine: The GPU could not map the pixels for reading: {failed}."
                : "Iodine: The GPU device was lost while its pixels were being read.");
        }

        var mapped = (byte*)api.BufferGetConstMappedRange(buf, 0, row * height);
        for (int line = 0; line < height; line++)
        {
            new ReadOnlySpan<byte>(mapped + line * row, (int)(width * texel)).CopyTo(pixels[(line * (int)(width * texel))..]);
        }

        api.BufferUnmap(buf);
        GpuBytes.Releasing(api, buf);
        api.BufferDestroy(buf);
        api.BufferRelease(buf);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _gpu.Api.TextureViewRelease(View);
        GpuBytes.Releasing(_gpu.Api, Texture);
        _gpu.Api.TextureRelease(Texture);
        _gpu.Let(_generation);
    }
}
