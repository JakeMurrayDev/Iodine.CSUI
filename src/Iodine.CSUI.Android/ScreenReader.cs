using System.Runtime.Versioning;

using Android.AccessibilityServices;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Views.Accessibility;

using Act = Android.Views.Accessibility.Action;
using Action = System.Action;
using Rect = Android.Graphics.Rect;
using Selects = Android.Views.Accessibility.SelectionMode;
using Step = Android.Views.Accessibility.AccessibilityNodeInfo.AccessibilityAction;
using Told = Android.Views.Accessibility.AccessibilityNodeInfo;

namespace Iodine.CSUI;

/// <summary>
/// The window's tree for TalkBack and whatever else reads the screen, as nodes of the view the window draws on. AccessKit
/// makes each node, keeps the caret and TalkBack's cursor and says what changed, and what it leaves out is added here. All
/// of it is on Android's main thread, and there is an adapter only while Android says that something listens.
/// </summary>
internal sealed class ScreenReader : AndroidAccess
{
    /// <summary>The keys of a node's extras where Android's own library, and TalkBack, keep what the version of Android has no member for.</summary>
    const string Extra = "androidx.view.accessibility.AccessibilityNodeInfoCompat.";

    const int HeadingBit = 0x2, PartlyChecked = 2;
    const int Announces = 0x4000, Traversed = 0x20000;

    readonly AccessibilityManager? _manager;
    readonly Handler _main = new(Looper.MainLooper!);
    readonly AccessMirror _mirror = new();
    View? _view;
    Nodes? _nodes;
    AndroidAdapter? _adapter;
    ulong _cursor, _hovered, _read;
    int _readAt = -1;

    public ScreenReader(Context context) => _manager = context.GetSystemService(Context.AccessibilityService) as AccessibilityManager;

    /// <summary>Answers for the view from now on.</summary>
    internal void Follow(View view)
    {
        _view = view;
        _manager?.AddAccessibilityStateChangeListener(new Listener(this));
        Listen(_manager is { IsEnabled: true });
    }

    sealed class Listener(ScreenReader reader) : Java.Lang.Object, AccessibilityManager.IAccessibilityStateChangeListener
    {
        public void OnAccessibilityStateChanged(bool enabled) => reader.Listen(enabled);
    }

    /// <summary>Gets what Android asks for the window's nodes, or <see langword="null"/> while nothing listens.</summary>
    internal AccessibilityNodeProvider? Provider => _manager is { IsEnabled: true } ? _nodes ??= new Nodes(this) : null;

    protected override void Post(Action run) => _main.Post(run);

    protected override void Open(AccessNews first)
    {
        _mirror.Apply(first);
        _adapter = new AndroidAdapter(first.Take(), JNIEnv.Handle, _view!.Handle);
        Check();
        TellAll();
    }

    /// <summary>Has Android forget the nodes it asked for.</summary>
    void TellAll() => Send(-1, EventTypes.WindowContentChanged, static e => e.ContentChangeTypes = ContentChangeTypes.Subtree);

    protected override void Take(AccessNews news)
    {
        var changes = _mirror.Apply(news);
        _adapter!.Update(news.Take(), JNIEnv.Handle, _view!.Handle);
        Check();
        if (_mirror.ChangedUnsaid)
        {
            TellAll();
        }

        foreach (var change in changes)
        {
            Tell(change);
        }

        foreach (ulong id in news.Clicked ?? [])
        {
            if (VirtualOf(id) is { } clicked)
            {
                Send(clicked, EventTypes.ViewClicked);
            }
        }

        if (news.Announcement is { } message)
        {
            Send(-1, (EventTypes)Announces, e => e.Text?.Add(new Java.Lang.String(message)));
        }
    }

    protected override void Close()
    {
        _adapter?.Dispose();
        _adapter = null;
        _mirror.Clear();
        (_cursor, _hovered, _read, _readAt) = (0, 0, 0, -1);
    }

    /// <summary>
    /// Tells of a change TalkBack says something about. It says those of the node its cursor is on, and errors and what
    /// opens wherever they are.
    /// </summary>
    void Tell(AccessChange change)
    {
        const AccessChanges Anywhere = AccessChanges.Subtree | AccessChanges.Error | AccessChanges.PaneAppeared | AccessChanges.PaneDisappeared | AccessChanges.PaneTitle;
        if (((change.Ways & Anywhere) == 0 && change.Id != _cursor) || VirtualOf(change.Id) is not { } node)
        {
            return;
        }

        bool pane = (change.Ways & (AccessChanges.PaneAppeared | AccessChanges.PaneDisappeared | AccessChanges.PaneTitle)) != 0;
        Send(node, pane ? EventTypes.WindowStateChanged : EventTypes.WindowContentChanged, e =>
        {
            e.ContentChangeTypes = (ContentChangeTypes)(int)change.Ways;
            if (pane)
            {
                e.Text?.Add(new Java.Lang.String(change.Text!));
            }
            else if (change.Text is { } name)
            {
                e.ContentDescription = name;
            }
        });
    }

    /// <summary>Sends an event about a node, as a view does: Android throws if nothing listens any more.</summary>
    void Send(int node, EventTypes type, Action<AccessibilityEvent>? fill = null)
    {
        if (_manager is not { IsEnabled: true } || _view is not { Parent: { } parent } view)
        {
            return;
        }

        var e = OperatingSystem.IsAndroidVersionAtLeast(30) ? new AccessibilityEvent((int)type) : AccessibilityEvent.Obtain(type)!;
        e.PackageName = view.Context!.PackageName;
        e.SetSource(view, node);
        fill?.Invoke(e);
        parent.RequestSendAccessibilityEvent(view, e);
    }

    /// <summary>AccessKit leaves what Java throws for whoever calls Java next, which the runtime doesn't look for. It is reported, and what was asked is left undone.</summary>
    static void Check()
    {
        if (JNIEnv.ExceptionOccurred() is var thrown and not 0)
        {
            JNIEnv.ExceptionClear();
            using var error = Java.Lang.Object.GetObject<Java.Lang.Throwable>(thrown, JniHandleOwnership.TransferLocalRef);
            WindowAccessibility.Report(new InvalidOperationException("Iodine: Android failed to describe the window: " + error));
        }
    }

    /// <summary>Android's number for a node. AccessKit gives a node one as its parent is described, so those above it are, if it has none yet.</summary>
    int? VirtualOf(ulong id)
    {
        if (_adapter is not { } adapter || _mirror.Find(id) is null)
        {
            return null;
        }

        if (adapter.VirtualOf(id) is { } known)
        {
            return known;
        }

        foreach (ulong above in _mirror.PathTo(id))
        {
            if (adapter.VirtualOf(above) is { } node && above != id)
            {
                JNIEnv.DeleteLocalRef(adapter.CreateNodeInfo(node, JNIEnv.Handle, _view!.Handle));
                Check();
            }
        }

        return adapter.VirtualOf(id);
    }

    /// <summary>A finger moves over the screen while TalkBack reads what is under it.</summary>
    /// <returns>Whether the window took it.</returns>
    internal bool Hover(MotionEvent e)
    {
        if (_adapter is null || _manager is not { IsTouchExplorationEnabled: true })
        {
            return false;
        }

        ulong under = e.ActionMasked is MotionEventActions.HoverEnter or MotionEventActions.HoverMove ? _mirror.Under(new Point(e.GetX(), e.GetY())) : 0;
        if (under == _hovered)
        {
            return true;
        }

        ulong left = _hovered;
        _hovered = under;
        if (under != 0 && VirtualOf(under) is { } entered)
        {
            Send(entered, EventTypes.ViewHoverEnter);
        }

        if (left != 0 && VirtualOf(left) is { } exited)
        {
            Send(exited, EventTypes.ViewHoverExit);
        }

        return true;
    }

    Told? Describe(int node)
    {
        if (_adapter is not { } adapter || _view is not { } view)
        {
            return node == -1 ? Host() : null;
        }

        if (adapter.IdOf(node) is not (var id and not 0) || _mirror.Find(id) is not { } facts)
        {
            return null;
        }

        var handle = adapter.CreateNodeInfo(node, JNIEnv.Handle, view.Handle);
        Check();
        var info = Java.Lang.Object.GetObject<Told>(handle, JniHandleOwnership.TransferLocalRef);
        if (info is not null)
        {
            Place(info, id);
            Word(info, facts);
            Offer(info, facts);
            info.LiveRegion = (AccessibilityLiveRegion)_mirror.LiveOf(id);
            if (id == WindowAccessibility.RootId)
            {
                (info.Focusable, info.Focused) = (false, false);
                info.SetParent(view.ParentForAccessibility.JavaCast<View>());
                info.RemoveAction(Step.ActionAccessibilityFocus);
            }
        }

        return info;
    }

    /// <summary>The view on its own, until the app's thread has sent what is in the window.</summary>
    Told? Host()
    {
        if (_view is not { } view)
        {
            return null;
        }

        var info = OperatingSystem.IsAndroidVersionAtLeast(30) ? new Told(view) : Told.Obtain(view);
        view.OnInitializeAccessibilityNodeInfo(info);
        return info;
    }

    /// <summary>Says where the node shows. One that is scrolled away is there, but not to be seen: TalkBack scrolls to it before it goes there.</summary>
    void Place(Told info, ulong id)
    {
        var shown = _mirror.Shown(id);
        var at = shown.IsEmpty ? _mirror.BoundsOf(id) : shown;
        int[] corner = [0, 0];
        _view!.GetLocationOnScreen(corner);
        using var rect = new Rect((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y), (int)MathF.Ceiling(at.Right), (int)MathF.Ceiling(at.Bottom));
        rect.Offset(corner[0], corner[1]);
        info.SetBoundsInScreen(rect);
        info.VisibleToUser = !shown.IsEmpty;
    }

    void Word(Told info, AccessFacts f)
    {
        info.ClassName = AccessWording.Class(f);
        info.ContentDescription = AccessWording.Label(f);
        if (AccessWording.Text(f) is { } text)
        {
            info.Text = text;
        }

        if (AccessWording.Hint(f) is { } hint)
        {
            info.HintText = hint;
            if (AccessWording.ShowsHint(f))
            {
                info.ShowingHintText = true;
                info.Text = hint;
            }
        }

        if (AccessWording.Error(f) is { } error)
        {
            info.Error = error;
        }

        info.ContentInvalid = f.Is(AccessTraits.Invalid);
        info.MultiLine = f.Role == AccessKit.RoleMultilineTextInput;
        info.SetCanOpenPopup(f.Role is AccessKit.RoleComboBox or AccessKit.RoleEditableComboBox);
        info.Dismissable = AccessWording.IsPane(f.Role);
        if (_mirror.GridOf(f) is { } grid)
        {
            info.SetCollectionInfo(OperatingSystem.IsAndroidVersionAtLeast(30)
                ? new Told.CollectionInfo(grid.Rows, grid.Columns, grid.HasLevels, grid.Selects)
                : Told.CollectionInfo.Obtain(grid.Rows, grid.Columns, grid.HasLevels, (Selects)grid.Selects));
        }

        if (_mirror.PlaceOf(f) is { } place)
        {
            info.SetCollectionItemInfo(OperatingSystem.IsAndroidVersionAtLeast(30)
                ? new Told.CollectionItemInfo(place.Row, 1, place.Column, 1, place.IsHeader, place.IsSelected)
                : Told.CollectionItemInfo.Obtain(place.Row, 1, place.Column, 1, place.IsHeader, place.IsSelected));
        }

        Name(info, f);
    }

    /// <summary>What later versions of Android have members for, and TalkBack reads from a node's extras on those before.</summary>
    static void Name(Told info, AccessFacts f)
    {
        var extras = info.Extras!;
        bool heading = f.Role == AccessKit.RoleHeading || AccessWording.IsHeader(f.Role);
        var (more, pane) = (AccessWording.More(f), AccessWording.Pane(f));
        if (OperatingSystem.IsAndroidVersionAtLeast(28))
        {
            info.Heading = heading;
            info.TooltipText = more;
            info.PaneTitle = pane;
        }
        else
        {
            extras.PutInt(Extra + "BOOLEAN_PROPERTY_KEY", heading ? HeadingBit : 0);
            Put("TOOLTIP_TEXT_KEY", more);
            Put("PANE_TITLE_KEY", pane);
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            info.StateDescription = AccessWording.State(f);
        }
        else
        {
            Put("STATE_DESCRIPTION_KEY", AccessWording.State(f));
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            info.ContainerTitle = AccessWording.Title(f);
        }
        else
        {
            Put("CONTAINER_TITLE_KEY", AccessWording.Title(f));
        }

        if (OperatingSystem.IsAndroidVersionAtLeast(36))
        {
            Latest(info, f);
        }
        else
        {
            if (f.Is(AccessTraits.Mixed))
            {
                extras.PutInt(Extra + "CHECKED_KEY", PartlyChecked);
            }

            if (f.Is(AccessTraits.Required))
            {
                extras.PutBoolean(Extra + "IS_REQUIRED_KEY", true);
            }
        }

        void Put(string key, string? value)
        {
            if (value is not null)
            {
                extras.PutCharSequence(Extra + key, value);
            }
        }
    }

    [SupportedOSPlatform("android36.0")]
    static void Latest(Told info, AccessFacts f)
    {
        info.FieldRequired = f.Is(AccessTraits.Required);
        if (f.Is(AccessTraits.Mixed))
        {
            info.CheckedState = (CheckedState)PartlyChecked;
        }
    }

    void Offer(Told info, AccessFacts f)
    {
        foreach (int action in _mirror.Offered(f))
        {
            info.AddAction(new Step(action, (string?)null));
        }

        for (int i = 0; i < f.Named.Length; i++)
        {
            info.AddAction(new Step(AccessMirror.FirstNamed + i, f.Named[i]));
        }

        if (AccessWording.Read(f) is not null)
        {
            info.MovementGranularities = MovementGranularity.Character | MovementGranularity.Word | MovementGranularity.Paragraph;
            info.AddAction(Step.ActionNextAtMovementGranularity);
            info.AddAction(Step.ActionPreviousAtMovementGranularity);
        }
    }

    bool Perform(int node, int action, Bundle? arguments)
    {
        if (node == -1 || _adapter is not { } adapter || _view is not { } view)
        {
            return node == -1 && _view?.PerformAccessibilityAction((Act)action, arguments) == true;
        }

        if (adapter.IdOf(node) is not (var id and not 0) || _mirror.Find(id) is not { } facts)
        {
            return false;
        }

        if (action is AndroidActions.Next or AndroidActions.Previous && AccessWording.Read(facts) is { } text)
        {
            return Read(node, id, text, action, arguments);
        }

        if (action is AndroidActions.AccessibilityFocus or AndroidActions.ClearAccessibilityFocus or AndroidActions.Next or AndroidActions.Previous or AndroidActions.SetSelection)
        {
            _cursor = action == AndroidActions.AccessibilityFocus ? id : action == AndroidActions.ClearAccessibilityFocus && _cursor == id ? 0 : _cursor;
            bool did = adapter.Perform(node, action, arguments?.Handle ?? 0, JNIEnv.Handle, view.Handle, out var asked);
            Check();
            if (asked is { } selection)
            {
                Ask(selection);
            }

            return did;
        }

        if (_mirror.Ask(facts, action, arguments?.GetCharSequence(Told.ActionArgumentSetTextCharsequence)) is not { } request)
        {
            return false;
        }

        Ask(request);
        return true;
    }

    /// <summary>Has TalkBack say the next letter, word or paragraph of a text that isn't edited. The place it is at belongs to the text it read last.</summary>
    bool Read(int node, ulong id, string text, int action, Bundle? arguments)
    {
        int piece = arguments?.GetInt(Told.ActionArgumentMovementGranularityInt) ?? 0;
        bool forward = action == AndroidActions.Next;
        if (piece is not (AccessReading.Letter or AccessReading.Word or AccessReading.Paragraph)
            || AccessReading.Next(text, _read == id ? _readAt : -1, piece, forward) is not var (start, end))
        {
            return false;
        }

        (_read, _readAt) = (id, forward ? end : start);
        Send(node, (EventTypes)Traversed, e =>
        {
            e.Text?.Add(new Java.Lang.String(text));
            (e.FromIndex, e.ToIndex) = (start, end);
            e.MovementGranularity = (MovementGranularity)piece;
            e.SetAction((GlobalAction)action);
        });
        return true;
    }

    /// <summary>What Android asks for the nodes in the view.</summary>
    sealed class Nodes(ScreenReader reader) : AccessibilityNodeProvider
    {
        public override Told? CreateAccessibilityNodeInfo(int virtualViewId) => reader.Describe(virtualViewId);

        public override bool PerformAction(int virtualViewId, [GeneratedEnum] Act action, Bundle? arguments) =>
            reader.Perform(virtualViewId, (int)action, arguments);

        public override Told? FindFocus([GeneratedEnum] NodeFocus focus)
        {
            ulong id = focus == NodeFocus.Input ? reader._mirror.Focus : reader._cursor;
            return id is not (0 or WindowAccessibility.RootId) && reader.VirtualOf(id) is { } node ? reader.Describe(node) : null;
        }
    }
}
