namespace Iodine.CSUI;

/// <summary>What the content opened in a window needs of it: <see cref="PlatformWindow"/>, or a stand-in for the checks.</summary>
internal interface IOpenWindow : IRenderHost, IDisposable
{
    /// <summary>Occurs when input arrives.</summary>
    event Action<InputEvent>? Input;

    /// <summary>Occurs once per pass of the loop while the window is visible.</summary>
    event Action? Frame;

    /// <summary>Occurs once, as the window closes.</summary>
    event Action? Closed;

    /// <summary>Has the window close at the end of the pass.</summary>
    void Close();
}
