namespace Ms2.Ui;

/// <summary>
/// Whether a view shows the holder node it made for one display object. The holder is shown when the object is visible
/// and something under it draws: its own content, or a child that draws. A holder that draws nothing (an empty sprite or
/// clip, a container of empty ones) is hidden, so the canvas does not visit it every frame; the image is the same, as an
/// empty node adds nothing. <see cref="Draws"/> is worked out bottom-up by the sync walk that also gives the holder its
/// children (a holder gains children only in its own object's sync), so it is current whenever the holder can draw.
/// </summary>
public struct HolderShow
{
    /// <summary>The object is drawn at its place (visible, not a mask).</summary>
    public bool Visible;

    /// <summary>The holder has content or a child that draws.</summary>
    public bool Draws;

    /// <summary>The holder's visibility as last set on the node.</summary>
    public bool Shown;

    /// <summary>A holder as a new node starts: visible, not yet known to draw.</summary>
    public static HolderShow New(bool shown) => new() { Visible = shown, Shown = shown };

    /// <summary>The visibility the holder should have.</summary>
    public readonly bool Wanted => Visible && Draws;

    /// <summary>True when the node's visibility must be set to <see cref="Shown"/>, which is then updated.</summary>
    public bool Update()
    {
        bool v = Wanted;
        if (v == Shown) return false;
        Shown = v;
        return true;
    }
}
