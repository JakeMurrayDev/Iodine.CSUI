using static Iodine.CSUI.UI;

namespace Iodine.CSUI;

/// <summary>
/// Represents one trigger of a <see cref="Popup"/>, made by <see cref="Popup.AddTrigger"/>: its node, and how it opens
/// the popup.
/// </summary>
public sealed class PopupTrigger
{
    internal PopupTrigger(Node node) => Node = node;

    /// <summary>Gets the trigger's node.</summary>
    /// <value>The node.</value>
    public Node Node { get; }

    /// <summary>Gets or sets whether the trigger opens nothing now.</summary>
    /// <value>A function read when the trigger would open the popup, or <see langword="null"/> for a trigger that is
    /// never disabled.</value>
    public Func<bool>? Disabled { get; set; }

    /// <summary>Gets or sets how long the pointer rests on the trigger before the popup opens.</summary>
    /// <value>The delay, or <see langword="null"/> for the group's, else the popup's.</value>
    public TimeSpan? Delay { get; set; }

    /// <summary>Gets or sets how long after the pointer leaves the trigger the popup closes.</summary>
    /// <value>The delay, or <see langword="null"/> for the group's, else the popup's.</value>
    public TimeSpan? CloseDelay { get; set; }

    /// <summary>Gets or sets a value indicating whether the pointer resting on the trigger opens the popup.</summary>
    /// <value><see langword="true"/> if hover opens it; otherwise, <see langword="false"/>, the default.</value>
    public bool OpensOnHover { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a press on the trigger closes the popup open on it, and keeps one about
    /// to open from opening, as a tooltip's does.
    /// </summary>
    /// <remarks>Enter or Space while the trigger has focus close it too, and still press the trigger.</remarks>
    /// <value><see langword="true"/> if a press closes the popup; otherwise, <see langword="false"/>.</value>
    public bool ClosesOnPress { get; set; }

    /// <summary>Gets a value indicating whether the trigger opens nothing now, read without subscribing.</summary>
    /// <value><see langword="true"/> if <see cref="Disabled"/> says so; otherwise, <see langword="false"/>.</value>
    public bool IsDisabled
    {
        get
        {
            if (Disabled is null)
            {
                return false;
            }

            using (UntrackScope())
            {
                return Disabled();
            }
        }
    }
}
