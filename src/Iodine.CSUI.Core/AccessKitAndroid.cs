using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Iodine.CSUI;

/// <summary>AccessKit's low-level adapter for Android. Java's side of it is in Iodine.CSUI.Android, which hands over the JNI environment and the view.</summary>
internal static unsafe partial class AccessKit
{
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_x")] public static partial void NodeSetScrollX(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_x_min")] public static partial void NodeSetScrollXMin(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_x_max")] public static partial void NodeSetScrollXMax(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_y")] public static partial void NodeSetScrollY(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_y_min")] public static partial void NodeSetScrollYMin(IntPtr node, double value);
    [LibraryImport(Lib, EntryPoint = "accesskit_node_set_scroll_y_max")] public static partial void NodeSetScrollYMax(IntPtr node, double value);

    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_new")] public static partial IntPtr AndroidAdapterNew();
    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_free")] public static partial void AndroidAdapterFree(IntPtr adapter);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_update_if_active")]
    public static partial IntPtr AndroidUpdateIfActive(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> factory, IntPtr data);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_create_accessibility_node_info")]
    public static partial IntPtr AndroidCreateNodeInfo(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr data, IntPtr env, IntPtr host, int virtualId);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_platform_action_from_java")]
    public static partial IntPtr AndroidActionFromJava(IntPtr env, int action, IntPtr arguments);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_platform_action_free")] public static partial void AndroidActionFree(IntPtr action);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_perform_action")]
    public static partial IntPtr AndroidPerformAction(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void> handler, IntPtr data, int virtualId, IntPtr action);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_adapter_on_hover_event")]
    public static partial IntPtr AndroidOnHover(IntPtr adapter, delegate* unmanaged[Cdecl]<IntPtr, IntPtr> activation, IntPtr data, int action, float x, float y);
    [LibraryImport(Lib, EntryPoint = "accesskit_android_queued_events_raise")]
    public static partial void AndroidRaise(IntPtr events, IntPtr env, IntPtr host);
}

/// <summary>
/// One adapter of AccessKit's for Android, on Android's main thread only. It has a whole tree from the start: one that has
/// none makes up a window without content, and ends the app if it is then sent less than a whole tree.
/// </summary>
internal sealed unsafe class AndroidAdapter : IDisposable
{
    const int HoverEnter = 9;
    const float Nowhere = -1e9f;

    [ThreadStatic] static AccessRequest? t_asked;

    readonly IntPtr _focus;
    readonly Dictionary<ulong, int> _virtual = [];
    readonly Dictionary<int, ulong> _ids = [];
    IntPtr _adapter;
    int _next;

    /// <summary>Makes an adapter that holds a whole tree.</summary>
    /// <param name="tree">The update with the tree, which it frees.</param>
    /// <param name="env">The thread's JNI environment.</param>
    /// <param name="host">The view, as a JNI reference.</param>
    public AndroidAdapter(IntPtr tree, IntPtr env, IntPtr host)
    {
        _adapter = AccessKit.AndroidAdapterNew();
        _focus = AccessKit.AndroidActionFromJava(env, AndroidActions.Focus, 0);
        Raise(AccessKit.AndroidOnHover(_adapter, &Same, tree, HoverEnter, Nowhere, Nowhere), env, host);
    }

    /// <summary>Takes an update in, frees it, and tells Android what changed.</summary>
    public void Update(IntPtr update, IntPtr env, IntPtr host)
    {
        var events = AccessKit.AndroidUpdateIfActive(_adapter, &Same, update);
        Learn(env, host);
        Raise(events, env, host);
    }

    /// <summary>What Android is told of a node: a local reference to an <c>AccessibilityNodeInfo</c>, or 0 if the node is gone.</summary>
    /// <param name="virtualId">Android's number for the node, or -1 for the window.</param>
    /// <param name="env">The thread's JNI environment.</param>
    /// <param name="host">The view, as a JNI reference.</param>
    public IntPtr CreateNodeInfo(int virtualId, IntPtr env, IntPtr host)
    {
        var info = AccessKit.AndroidCreateNodeInfo(_adapter, &Same, 0, env, host, virtualId);
        Learn(env, host);
        return info;
    }

    /// <summary>Does what AccessKit does itself: moves TalkBack's cursor, or the caret by a letter or a word.</summary>
    /// <param name="virtualId">Android's number for the node.</param>
    /// <param name="action">Android's number for the action.</param>
    /// <param name="arguments">The action's bundle, as a JNI reference, or 0.</param>
    /// <param name="env">The thread's JNI environment.</param>
    /// <param name="host">The view, as a JNI reference.</param>
    /// <param name="asked">What the app is to do for it, if anything.</param>
    /// <returns>Whether it was done.</returns>
    public bool Perform(int virtualId, int action, IntPtr arguments, IntPtr env, IntPtr host, out AccessRequest? asked)
    {
        asked = null;
        var what = AccessKit.AndroidActionFromJava(env, action, arguments);
        if (what == 0)
        {
            return false;
        }

        t_asked = null;
        var events = AccessKit.AndroidPerformAction(_adapter, &Note, 0, virtualId, what);
        AccessKit.AndroidActionFree(what);
        asked = t_asked;
        Raise(events, env, host);
        NativeCallback.Rethrow();
        return events != 0;
    }

    /// <summary>The framework's id for a node by Android's number for it, or 0 if there is none.</summary>
    public ulong IdOf(int virtualId) => virtualId < 0 ? WindowAccessibility.RootId : _ids.GetValueOrDefault(virtualId);

    /// <summary>Android's number for a node, or <see langword="null"/> if AccessKit has given it none yet.</summary>
    public int? VirtualOf(ulong id) => id == WindowAccessibility.RootId ? -1 : _virtual.TryGetValue(id, out int found) ? found : null;

    /// <summary>
    /// Finds which nodes AccessKit's new numbers stand for. It gives them out in order, and says a node's own id only to
    /// whoever is to carry out an action on it, so each new number is asked to take the focus and nothing is done about it.
    /// </summary>
    void Learn(IntPtr env, IntPtr host)
    {
        while (true)
        {
            t_asked = null;
            var events = AccessKit.AndroidPerformAction(_adapter, &Note, 0, _next, _focus);
            Raise(events, env, host);
            NativeCallback.Rethrow();
            if (t_asked is not { } asked)
            {
                return;
            }

            _ids[_next] = asked.Target;
            _virtual[asked.Target] = _next++;
        }
    }

    static void Raise(IntPtr events, IntPtr env, IntPtr host)
    {
        if (events != 0)
        {
            AccessKit.AndroidRaise(events, env, host);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static IntPtr Same(IntPtr update) => update;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    static void Note(IntPtr request, IntPtr data)
    {
        try
        {
            var (action, target, text, number) = AccessKit.ReadRequest(request);
            t_asked = new AccessRequest(target)
            {
                Action = action,
                Text = text,
                Number = number,
                Selection = action == AccessKit.ActionSetTextSelection ? AccessKit.ReadSelection(request) : default,
            };
            AccessKit.ActionRequestFree(request);
        }
        catch (Exception e) { NativeCallback.Keep(e); }
    }

    public void Dispose()
    {
        if (_adapter != 0)
        {
            AccessKit.AndroidActionFree(_focus);
            AccessKit.AndroidAdapterFree(_adapter);
            _adapter = 0;
        }
    }
}

/// <summary>
/// Android's side of a window's accessibility, which the package Iodine.CSUI.Android carries out. Android asks and listens on
/// its main thread and the app's thread draws, and neither waits for the other: updates go one way in order, and what is
/// asked of the app the other. Nothing is made or sent while no assistive technology listens.
/// </summary>
internal abstract class AndroidAccess
{
    readonly Lock _gate = new();
    readonly Queue<AccessNews> _sent = new();
    volatile WindowAccessibility? _window;
    bool _draining, _listening, _open;

    /// <summary>Runs something on Android's main thread, after what was asked for before. Any thread may call.</summary>
    protected abstract void Post(Action run);

    /// <summary>Runs something on the app's thread. Any thread may call.</summary>
    protected virtual void PostToApp(Action run) => Platform.Post(run);

    /// <summary>Makes the adapter, with a whole tree. On Android's main thread, as are the ones below.</summary>
    protected abstract void Open(AccessNews first);

    /// <summary>Hands the adapter an update.</summary>
    protected abstract void Take(AccessNews news);

    /// <summary>Lets go of the adapter.</summary>
    protected abstract void Close();

    /// <summary>Gives Android a window's tree. On the app's thread.</summary>
    internal void Attach(WindowAccessibility window)
    {
        _window = window;
        Post(() => { if (_listening) { AskForTree(true); } });
    }

    /// <summary>The window closed. On the app's thread.</summary>
    internal void Detach(WindowAccessibility window)
    {
        if (_window == window)
        {
            _window = null;
            Post(Shut);
        }
    }

    /// <summary>Sends an update to the main thread. On the app's thread.</summary>
    internal void Send(AccessNews news)
    {
        lock (_gate)
        {
            _sent.Enqueue(news);
            if (_draining)
            {
                return;
            }

            _draining = true;
        }

        Post(Drain);
    }

    /// <summary>Assistive technology came or went, on Android's main thread.</summary>
    protected void Listen(bool listening)
    {
        if (listening == _listening)
        {
            return;
        }

        _listening = listening;
        AskForTree(listening);
        if (!listening)
        {
            Shut();
        }
    }

    /// <summary>Has the app do what assistive technology asked for.</summary>
    protected void Ask(AccessRequest request)
    {
        if (_window is { } window)
        {
            PostToApp(() => window.Do(request));
        }
    }

    void AskForTree(bool listening)
    {
        if (_window is { } window)
        {
            PostToApp(() => window.Listened(listening));
        }
    }

    void Shut()
    {
        if (_open)
        {
            _open = false;
            Close();
        }
    }

    void Drain()
    {
        while (true)
        {
            AccessNews? news;
            lock (_gate)
            {
                if (!_sent.TryDequeue(out news))
                {
                    _draining = false;
                    return;
                }
            }

            try
            {
                if (!_listening || _window is null || (!_open && !news.IsFull))
                {
                    continue;
                }

                if (_open)
                {
                    Take(news);
                }
                else
                {
                    Open(news);
                    _open = true;
                }
            }
            catch (Exception e) { WindowAccessibility.Report(e); }
            finally { news.Drop(); }
        }
    }
}

internal sealed partial class WindowAccessibility
{
    /// <summary>
    /// How long to leave between updates that nothing waits for, in milliseconds. Each has Android's main thread raise
    /// events, and Android's own views leave as long between those of a list that scrolls.
    /// </summary>
    const long RestMs = 100;

    AndroidAccess? _android;
    List<ulong>? _clicked;
    long _sentAt;

    /// <summary>Gets a value indicating whether an update went out a moment ago, so that one nothing waits for is better left for later.</summary>
    /// <value>Always <see langword="false"/> off Android.</value>
    public bool Rests => _android is not null && Environment.TickCount64 - _sentAt < RestMs;

    /// <summary>A window's accessibility on Android, whose adapter is Android's main thread's to make.</summary>
    internal static WindowAccessibility ForAndroid(AndroidAccess android, Func<string> title, Func<float> scale)
    {
        var a = new WindowAccessibility(title, scale) { _android = android };
        android.Attach(a);
        return a;
    }

    /// <summary>Assistive technology came or went: it is sent the whole tree, or nothing more.</summary>
    internal void Listened(bool listening)
    {
        if (_disposed)
        {
            return;
        }

        _active = listening;
        if (listening)
        {
            _full = true;
            Update();
        }
    }

    void Send(AndroidAccess android)
    {
        var news = new AccessNews { IsFull = _full };
        try
        {
            news.Hold(Build(_full, news));
            _full = false;
            news.Clicked = _clicked?.ToArray();
            _clicked = null;
            _sentAt = Environment.TickCount64;
        }
        catch (Exception e)
        {
            Report(e);
            return;
        }

        android.Send(news);
    }

    /// <summary>Does what assistive technology asked for on Android.</summary>
    internal void Do(AccessRequest request)
    {
        if (_disposed || _source is not { } source)
        {
            return;
        }

        try
        {
            if (request.Escapes)
            {
                source.Escape();
            }
            else if (request.Name is { } name)
            {
                source.Perform(request.Target, name);
            }
            else if (request.Edit is { } edit)
            {
                source.Edit(request.Target, edit);
            }
            else if (request.Action == AccessKit.ActionSetTextSelection)
            {
                var (anchor, focus) = (request.Selection.Anchor, request.Selection.Focus);
                source.SelectText(request.Target, anchor.Node, (int)anchor.CharacterIndex, focus.Node, (int)focus.CharacterIndex);
            }
            else
            {
                source.Perform(request.Action, request.Target, request.Text, request.Number);
            }
        }
        finally
        {
            if (request.Clicks)
            {
                (_clicked ??= []).Add(request.Target);
            }
        }
    }
}
