using System.Runtime.InteropServices;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>A button on a notification: <paramref name="Id"/> comes back in <see cref="NotificationResponse"/> when it is pressed.</summary>
public readonly record struct NotificationAction(string Id, string Label);

/// <summary>What the person did with a notification: pressed one of its actions, or <c>"default"</c>, the notification itself.</summary>
public readonly record struct NotificationResponse(uint Notification, string Action)
{
    /// <summary>The action id of a press on the notification itself rather than one of its buttons.</summary>
    public const string Default = "default";
}

/// <summary>How a notification interrupts: the OS decides what each level means (Critical may bypass Do Not Disturb).</summary>
public enum NotificationPriority : sbyte { Low = -1, Normal = 0, High = 1, Critical = 2 }

/// <summary>
/// The OS's notifications: Notification Center on macOS, toasts on Windows 10 and later, and the freedesktop
/// notification service on Linux.
/// </summary>
/// <remarks>
/// macOS shows notifications only from an app bundle (a <c>.app</c>, which has the bundle identifier the OS keeps
/// its permission under); run from <c>dotnet run</c>, <see cref="Show"/> returns 0. The demo's AOT publish makes a
/// bundle. Show and remove them from the UI thread; responses arrive there through <see cref="Responded"/>.
/// </remarks>
public static unsafe partial class Notifications
{
    const uint ActionInvokedEvent = 0x1500;   // SDL_EVENT_NOTIFICATION_ACTION_INVOKED
    const uint ButtonAction = 1;              // SDL_NOTIFICATION_ACTION_TYPE_BUTTON

    [LibraryImport("SDL3", EntryPoint = "SDL_ShowNotificationWithProperties")] private static partial uint ShowWithProperties(SDL_PropertiesID props);
    [LibraryImport("SDL3", EntryPoint = "SDL_RemoveNotification")] private static partial byte RemoveNative(uint id);
    [LibraryImport("SDL3", EntryPoint = "SDL_RequestNotificationPermission")] private static partial byte RequestPermissionNative();

    /// <summary>SDL_NotificationAction: a 128-byte union whose button member is a type, an id and a label.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 128)]
    struct NativeAction
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public byte* Id;
        [FieldOffset(16)] public byte* Label;
    }

    static int s_supported;

    /// <summary>
    /// Whether the SDL library shipped has notifications: they are newer than the rest of SDL's API used here, so this
    /// is checked by looking for its functions rather than assumed.
    /// </summary>
    public static bool Supported
    {
        get
        {
            if (s_supported == 0)
            {
                s_supported = NativeLibrary.TryLoad("SDL3", typeof(Notifications).Assembly, null, out var lib)
                    && NativeLibrary.TryGetExport(lib, "SDL_ShowNotificationWithProperties", out _)
                    && NativeLibrary.TryGetExport(lib, "SDL_RemoveNotification", out _)
                    && NativeLibrary.TryGetExport(lib, "SDL_RequestNotificationPermission", out _) ? 1 : -1;
            }

            return s_supported > 0;
        }
    }

    /// <summary>Why the last <see cref="Show"/> returned 0, as SDL said.</summary>
    public static string? LastError { get; private set; }

    /// <summary>A notification's action was pressed, or the notification itself (<see cref="NotificationResponse.Default"/>).</summary>
    public static event Action<NotificationResponse>? Responded;

    /// <summary>
    /// Ask the OS to let the app show notifications: on macOS the first call asks the person. True means the request
    /// was made, not that the person allowed it; the OS remembers the answer and <see cref="Show"/> obeys it.
    /// </summary>
    public static bool RequestPermission()
    {
        Require();
        return RequestPermissionNative() != 0;
    }

    /// <summary>
    /// Show a notification. Returns its id, for <see cref="Remove"/>, for <paramref name="replaces"/>, and to match
    /// <see cref="Responded"/>; or 0 if the OS didn't show it (see <see cref="LastError"/>).
    /// </summary>
    /// <param name="actions">Buttons, as many as the OS shows (macOS and Windows show a few). The id "default" is taken.</param>
    /// <param name="replaces">The id of a notification this one updates in place.</param>
    /// <param name="transient">Shown, but not kept in the notification list once it goes.</param>
    public static uint Show(string title, string? message = null, IReadOnlyList<NotificationAction>? actions = null, ImageData? image = null,
        NotificationPriority priority = NotificationPriority.Normal, uint replaces = 0, bool transient = false)
    {
        foreach (var a in actions ?? [])
        {
            if (a.Id == NotificationResponse.Default)
            {
                throw new ArgumentException("Iodine: The action id \"default\" is the notification's own.", nameof(actions));
            }
        }

        Require();
        int n = actions?.Count ?? 0;
        var native = stackalloc NativeAction[Math.Max(n, 1)];
        var strings = new List<byte[]>();
        var pins = new List<GCHandle>();
        SDL_Surface* surface = null;
        var props = SDL_CreateProperties();
        try
        {
            SetString(props, "SDL.notification.title"u8, title);
            if (message != null)
            {
                SetString(props, "SDL.notification.message"u8, message);
            }

            if (n > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    native[i] = default;
                    native[i].Type = ButtonAction;
                    native[i].Id = Pin(actions![i].Id);
                    native[i].Label = Pin(actions[i].Label);
                }
                fixed (byte* k = "SDL.notification.actions"u8)
                {
                    SDL_SetPointerProperty(props, k, (IntPtr)native);
                }

                fixed (byte* k = "SDL.notification.action_count"u8)
                {
                    SDL_SetNumberProperty(props, k, n);
                }
            }
            if (image != null)
            {
                surface = SdlImages.Surface(image);
                fixed (byte* k = "SDL.notification.image"u8)
                {
                    SDL_SetPointerProperty(props, k, (IntPtr)surface);
                }
            }
            if (priority != NotificationPriority.Normal)
            {
                fixed (byte* k = "SDL.notification.priority"u8)
                {
                    SDL_SetNumberProperty(props, k, (long)priority);
                }
            }

            if (replaces != 0)
            {
                fixed (byte* k = "SDL.notification.replaces"u8)
                {
                    SDL_SetNumberProperty(props, k, replaces);
                }
            }

            if (transient)
            {
                fixed (byte* k = "SDL.notification.transient"u8)
                {
                    SDL_SetBooleanProperty(props, k, true);
                }
            }

            uint id = ShowWithProperties(props);   // SDL copies what it keeps before it returns
            LastError = id == 0 ? SDL_GetError() : null;
            return id;
        }
        finally
        {
            SDL_DestroyProperties(props);
            if (surface != null)
            {
                SDL_DestroySurface(surface);
            }

            foreach (var p in pins)
            {
                p.Free();
            }
        }

        byte* Pin(string s)
        {
            var bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(s) + 1];
            System.Text.Encoding.UTF8.GetBytes(s, bytes);
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            pins.Add(handle);
            return (byte*)handle.AddrOfPinnedObject();
        }
    }

    /// <summary>Take a notification away, shown or in the list. False if the OS no longer has it.</summary>
    public static bool Remove(uint id)
    {
        Require();
        return RemoveNative(id) != 0;
    }

    static void Require()
    {
        if (!Supported)
        {
            throw new PlatformNotSupportedException("Iodine: The SDL library shipped has no notification functions.");
        }

        Platform.Start();
        if (!SDL_IsMainThread())
        {
            throw new InvalidOperationException("Iodine: Show notifications from the UI thread: the one the windows run on.");
        }
    }

    static void SetString(SDL_PropertiesID props, ReadOnlySpan<byte> name, string value)
    {
        var utf8 = Platform.RentUtf8(value);
        fixed (byte* n = name) fixed (byte* v = utf8)
        {
            SDL_SetStringProperty(props, n, v);
        }

        Platform.ReturnUtf8(utf8);
    }

    /// <summary>The platform loop's handler: whether <paramref name="e"/> was a notification's response.</summary>
    internal static bool Handle(SDL_Event* e)
    {
        if (e->type != ActionInvokedEvent)
        {
            return false;
        }
        // { Uint32 type, reserved; Uint64 timestamp; SDL_NotificationID which; const char *action_id; }
        var raw = (byte*)e;
        uint which = *(uint*)(raw + 16);
        var action = Marshal.PtrToStringUTF8(*(IntPtr*)(raw + 24)) ?? NotificationResponse.Default;
        Responded?.Invoke(new NotificationResponse(which, action));
        return true;
    }

    /// <summary>For the shell's checks: a response as the OS would send it, through SDL's queue.</summary>
    internal static void PushResponse(uint id, byte* action)
    {
        SDL_Event e = default;
        var raw = (byte*)&e;
        *(uint*)raw = ActionInvokedEvent;
        *(uint*)(raw + 16) = id;
        *(IntPtr*)(raw + 24) = (IntPtr)action;
        SDL_PushEvent(&e);
    }
}

/// <summary>Images as SDL surfaces, for the OS's icons: the tray's, a notification's.</summary>
internal static unsafe class SdlImages
{
    /// <summary>A new SDL surface of the image's pixels with straight alpha, as the OS's icons take it. The caller destroys it.</summary>
    public static SDL_Surface* Surface(ImageData image)
    {
        var surface = SDL_CreateSurface(image.Width, image.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);   // R, G, B, A bytes
        if (surface == null)
        {
            throw new InvalidOperationException("Iodine: SDL_CreateSurface failed: " + SDL_GetError());
        }

        var src = image._pixels;
        for (int y = 0; y < image.Height; y++)
        {
            var row = (byte*)surface->pixels + y * surface->pitch;
            for (int x = 0; x < image.Width; x++)
            {
                int i = (y * image.Width + x) * 4;
                byte a = src[i + 3];
                row[x * 4 + 3] = a;
                for (int c = 0; c < 3; c++)
                {
                    row[x * 4 + c] = a == 0 ? (byte)0 : (byte)Math.Min(255, (src[i + c] * 255 + a / 2) / a);
                }
            }
        }
        return surface;
    }
}
