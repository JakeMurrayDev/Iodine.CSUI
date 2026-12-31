namespace Iodine.CSUI;

/// <summary>What a keyboard on Android is told of the text it is for, as it begins with it.</summary>
/// <param name="Id">Which text it is.</param>
/// <param name="Kind">What can be done with it.</param>
/// <param name="Keyboard">Whether the keyboard on the screen is of use to it.</param>
/// <param name="Secret">Whether it is a password.</param>
/// <param name="Multiline">Whether Enter starts a new line.</param>
/// <param name="Traits">What the field said of itself.</param>
internal readonly record struct TextSession(ulong Id, TextClientKind Kind, bool Keyboard, bool Secret, bool Multiline, TextTraits Traits)
{
    public TextSession(ITextInputClient client)
        : this(client.Id, client.Kind, client.Keyboard, client.Secret, client.Multiline, client.Traits)
    {
    }
}

/// <summary>Where the caret shows, in device pixels from the window's corner, for a keyboard that shows something beside it.</summary>
/// <param name="X">Its place across.</param>
/// <param name="Top">Its upper end.</param>
/// <param name="Bottom">Its lower end.</param>
/// <param name="IsShown">Whether the field shows that part of its text.</param>
/// <param name="RightToLeft">Whether the text there runs from right to left.</param>
internal readonly record struct CaretPlace(float X, float Top, float Bottom, bool IsShown, bool RightToLeft);

/// <summary>
/// Android's keyboard as the app's thread sees it, on the screen or beside it. The package Iodine.CSUI.Android does it over .NET's
/// own bindings. What is asked here returns at once and is done on the main thread, where the keyboard then reads and edits
/// <see cref="Mirror"/>.
/// </summary>
internal abstract class AndroidKeyboard
{
    volatile TextMirror? _mirror;
    volatile bool _asksCaret;

    /// <summary>Gets or sets the keyboard, set before the app's thread starts.</summary>
    /// <value>The keyboard, or <see langword="null"/> off Android.</value>
    internal static AndroidKeyboard? Current { get; set; }

    /// <summary>Gets or sets the copy of the text the keyboard has, on any thread.</summary>
    /// <value>The copy, or <see langword="null"/> while there is no window.</value>
    internal TextMirror? Mirror
    {
        get => _mirror;
        set => _mirror = value;
    }

    /// <summary>Gets or sets a value indicating whether the keyboard wants to know where the caret is, on any thread.</summary>
    /// <value><see langword="true"/> if it does; otherwise, <see langword="false"/>.</value>
    internal bool AsksCaret
    {
        get => _asksCaret;
        set => _asksCaret = value;
    }

    /// <summary>Begins with a text, or anew with one that is of another kind now.</summary>
    /// <param name="session">What the text is.</param>
    /// <param name="opens">Whether the keyboard comes up if it is of use. It stays as the person left it otherwise.</param>
    internal abstract void Begin(TextSession session, bool opens);

    /// <summary>Nothing that takes text has the focus.</summary>
    internal abstract void End();

    /// <summary>The person tapped the text again: the keyboard comes back if they put it away.</summary>
    internal abstract void Show();

    /// <summary>The app changed the text or what is selected of it.</summary>
    /// <param name="news">What the keyboard is to hear.</param>
    internal abstract void Tell(TextNews news);

    /// <summary>The caret is somewhere else, asked for by <see cref="AsksCaret"/>.</summary>
    /// <param name="caret">Where it is.</param>
    internal abstract void Place(in CaretPlace caret);
}
