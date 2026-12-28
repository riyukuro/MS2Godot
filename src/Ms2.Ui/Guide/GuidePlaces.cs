namespace Ms2.Ui.Guide;

/// <summary>
/// A window without a movie that a guide's arrow can point into: it answers for the names of the controls its movie has, so an arrow
/// of the game's data finds the same control in it. It is asked anew each time, so a window that is laid out again or scrolled
/// moves the arrow with it, and a control that does not show has no arrow.
/// </summary>
public interface IGuidePlaces
{
    /// <summary>The upper left corner and the width of what stands for a control of the movie, in the window's own units; null for one
    /// that does not show, or that this window has not. A control inside another one is asked for by both names, "outer.inner".</summary>
    (double X, double Y, double Width)? GuidePlace(string name);
}

/// <summary>A control of such a window as the guide walks it: like a clip, its place is counted from what it stands in.</summary>
sealed class GuidePlaceNode(IGuidePlaces window, Avm2.Flash.AsDisplayObject entity, string name, GuidePlaceNode outer = null) : GuideNode
{
    readonly string path = outer == null ? name : outer.path + "." + name;
    GuidePlaceNode inner;

    public string Name => name;
    public override bool Visible => window.GuidePlace(path) != null;
    public override (double X, double Y, double Z) Position
    {
        get
        {
            if (window.GuidePlace(path) is not { } at) return default;
            var from = outer == null ? default : window.GuidePlace(outer.path) ?? default;
            return ((at.X - from.X) * entity.scaleX, (at.Y - from.Y) * entity.scaleY, 0);
        }
    }
    public override double WidthCeil => window.GuidePlace(path) is { } at ? Math.Ceiling(at.Width * entity.scaleX) : 0;
    public override GuideNode Child(string child) => inner?.Name == child ? inner : inner = new GuidePlaceNode(window, entity, child, this);
}
