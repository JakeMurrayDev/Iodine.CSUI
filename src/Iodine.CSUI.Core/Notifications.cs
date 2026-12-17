using System.Runtime.InteropServices;
using System.Text;

using SDL;

using static SDL.SDL3;

namespace Iodine.CSUI;

/// <summary>Represents a button on a notification.</summary>
/// <param name="Id">The id that comes back in a <see cref="NotificationResponse"/> when the button is pressed.</param>
/// <param name="Label">The button's text.</param>
public readonly record struct NotificationAction(string Id, string Label);

/// <summary>Represents what the person did with a notification: pressed one of its actions, or the notification itself.</summary>
/// <param name="Notification">The id of the notification, as <see cref="Notifications.Show"/> returned it.</param>
/// <param name="Action">The id of the action pressed, or <see cref="Default"/> for the notification itself.</param>
public readonly record struct NotificationResponse(uint Notification, string Action)
{
    /// <summary>Represents the action id of a press on the notification itself, rather than on one of its buttons.</summary>
    public const string Default = "default";
}

/// <summary>Specifies how a notification interrupts.</summary>
/// <remarks>The OS decides what each level means.</remarks>
public enum NotificationPriority : sbyte
{
    /// <summary>Specifies a notification that interrupts less than most.</summary>
    Low = -1,

    /// <summary>Specifies a notification that interrupts as most do.</summary>
    Normal = 0,

    /// <summary>Specifies a notification that interrupts more than most.</summary>
    High = 1,

    /// <summary>Specifies a notification that interrupts the most; it may bypass Do Not Disturb.</summary>
    Critical = 2,
}

/// <summary>
/// Provides the OS's notifications: Notification Center on macOS, toasts on Windows 10 and later, and the freedesktop
/// notification service on Linux.
/// </summary>
/// <remarks>
/// macOS shows notifications only from an app bundle (a <c>.app</c>, which has the bundle identifier the OS keeps
/// its permission under); run from <c>dotnet run</c>, <see cref="Show"/> returns 0. Playground's AOT publish makes a
/// bundle. Windows shows them for any program, unless its settings turn them off, which <see cref="LastError"/> says;
/// with Do Not Disturb on they go straight to the notification centre. Show and remove them from the UI thread;
/// responses arrive there through <see cref="Responded"/>.
/// </remarks>
public static unsafe partial class Notifications
{
    const uint ActionInvokedEvent = 0x1500;
    const uint ButtonAction = 1;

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

    /// <summary>Gets a value indicating whether the SDL library shipped has notifications.</summary>
    /// <remarks>
    /// Notifications are newer than the rest of SDL's API used here, so this looks for their functions rather than
    /// assuming them.
    /// </remarks>
    /// <value><see langword="true"/> if the library has notifications; otherwise, <see langword="false"/>.</value>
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

    /// <summary>Gets why the last <see cref="Show"/> returned 0.</summary>
    /// <value>The reason, which is never empty, or <see langword="null"/> if the last one was shown.</value>
    public static string? LastError { get; private set; }

    /// <summary>Occurs when a notification's action is pressed, or the notification itself.</summary>
    /// <remarks>A press on the notification itself has <see cref="NotificationResponse.Default"/> as its action. It arrives on the UI thread.</remarks>
    public static event Action<NotificationResponse>? Responded;

    /// <summary>Asks the OS to let the app show notifications.</summary>
    /// <remarks>
    /// On macOS the first call asks the person. The OS remembers the answer, and <see cref="Show"/> obeys it.
    /// </remarks>
    /// <returns>
    /// <see langword="true"/> if the request was made, not that the person allowed it; otherwise, <see langword="false"/>.
    /// </returns>
    public static bool RequestPermission()
    {
        Require();
        return RequestPermissionNative() != 0;
    }

    /// <summary>Shows a notification.</summary>
    /// <param name="title">The notification's title.</param>
    /// <param name="message">The text under the title, or <see langword="null"/> for none.</param>
    /// <param name="actions">
    /// Buttons, as many as the OS shows (macOS and Windows show a few), or <see langword="null"/> for none. The id
    /// <see cref="NotificationResponse.Default"/> is taken.
    /// </param>
    /// <param name="image">An image to show with it, or <see langword="null"/> for none.</param>
    /// <param name="priority">How it interrupts.</param>
    /// <param name="replaces">The id of a notification this one updates in place, or 0 for none.</param>
    /// <param name="transient"><see langword="true"/> to show it but not keep it in the notification list once it goes; otherwise, <see langword="false"/>.</param>
    /// <returns>
    /// The notification's id, for <see cref="Remove"/>, for <paramref name="replaces"/> and to match
    /// <see cref="Responded"/>; or 0 if the OS didn't show it (see <see cref="LastError"/>).
    /// </returns>
    /// <exception cref="ArgumentException">An action's id is <see cref="NotificationResponse.Default"/>.</exception>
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
        bool windows = OperatingSystem.IsWindows();
        if (windows)
        {
            title = WinToasts.Text(title);
            message = WinToasts.Text(message ?? "");
        }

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
                    (string actionId, string label) = actions![i];
                    if (windows)
                    {
                        (actionId, label) = (WinToasts.Attribute(actionId), WinToasts.Attribute(label));
                        if (Encoding.UTF8.GetByteCount(actionId) + Encoding.UTF8.GetByteCount(label) > WinToasts.ActionBytes)
                        {
                            LastError = $"the label and id of the action \"{actions[i].Id}\" are too long for Windows";
                            return 0;
                        }
                    }

                    native[i].Id = Pin(actionId);
                    native[i].Label = Pin(label);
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

            SDL_ClearError();
            uint id = ShowWithProperties(props);
            if (id == 0 && windows && image != null && string.IsNullOrEmpty(SDL_GetError()))
            {
                fixed (byte* k = "SDL.notification.image"u8)
                {
                    SDL_ClearProperty(props, k);
                }

                id = ShowWithProperties(props);
            }

            LastError = id == 0 ? SDL_GetError() is { Length: > 0 } said ? said : "the OS gave no reason" : null;
            if (id != 0 && OperatingSystem.IsWindows() && WinToasts.Refusal() is { } refusal)
            {
                LastError = refusal;
                return 0;
            }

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
            var bytes = new byte[Encoding.UTF8.GetByteCount(s) + 1];
            Encoding.UTF8.GetBytes(s, bytes);
            var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            pins.Add(handle);
            return (byte*)handle.AddrOfPinnedObject();
        }
    }

    /// <summary>Takes a notification away, whether it shows or waits in the list.</summary>
    /// <param name="id">The notification's id, as <see cref="Show"/> returned it.</param>
    /// <returns><see langword="true"/> if it was taken away; <see langword="false"/> if the OS no longer has it.</returns>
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
        if (Read(e) is not { } response)
        {
            return false;
        }

        Responded?.Invoke(response);
        return true;
    }

    /// <summary>The response <paramref name="e"/> holds, as SDL lays it out, or null when it is another event.</summary>
    internal static NotificationResponse? Read(SDL_Event* e)
    {
        if (e->type != ActionInvokedEvent)
        {
            return null;
        }

        var raw = (byte*)e;
        uint which = *(uint*)(raw + 16);
        return new NotificationResponse(which, Marshal.PtrToStringUTF8(*(IntPtr*)(raw + 24)) ?? NotificationResponse.Default);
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
        var surface = SDL_CreateSurface(image.Width, image.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888);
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
