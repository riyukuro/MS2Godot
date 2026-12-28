using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// A window whose native form names its parts itself: they are asked for their places, and the movie is played with the same ones. In a
/// step "any card 3" is the title bar when there is no fourth card: a random walk does not know what the page shows. "some card 3" is the
/// fourth of those that are in view, or the last.
/// </summary>
public abstract class PlacedBehaviour : BehaviourWindow
{
    protected GameTables Tables => Field<UiModel>("hudModel").Tables;
    protected PlacedWindow Native => (Dialog?.View?.Native as PlacedCanvas)?.Drawn;
    /// <summary>The names of the window's parts: its own enum.</summary>
    protected abstract Type Spots { get; }
    /// <summary>The parts that move by themselves all the time.</summary>
    protected virtual bool Turns(string part) => false;

    public override bool PlacesMove => true;
    public override Rect2 Area => new(0, 0, (float)size.X, (float)size.Y);
    Vector2 size = new(930, 648);

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(2);
        Tables.ReadItemTooltip();       // in the game a field load has read them
    }

    protected virtual string NameOf(int part) => Enum.GetName(Spots, part)!.ToLowerInvariant();

    /// <summary>What can be pressed now, the uppermost first.</summary>
    protected virtual IEnumerable<(string Name, int Index, Rect2 Box)> Shown()
    {
        if (Native is not { } w) yield break;
        size = new Vector2((float)w.Width, (float)w.Height);
        for (int i = w.Places.Count - 1; i >= 0; i--)
        {
            var p = w.Places[i];
            var h = w.HitTest(p.X + p.Width / 2, p.Y + p.Height / 2);
            if (h == p.Hit) yield return (NameOf(p.Part), p.Index, new((float)p.X, (float)p.Y, (float)p.Width, (float)p.Height));
        }
        for (int i = 0; i < w.Lists.Count; i++)
            if (w.Lists[i].Bar is { Last: > 0 } b)
            {
                yield return ("up", i, new((float)b.X, (float)b.Y, (float)b.Width, (float)b.Arrow));
                yield return ("down", i, new((float)b.X, (float)(b.Y + b.Arrow + b.Track), (float)b.Width, (float)b.Arrow));
                yield return ("track", i, new((float)b.X, (float)b.Y, (float)b.Width, (float)(2 * b.Arrow + b.Track)));
            }
        yield return ("title", 0, new(0, 0, size.X, (float)w.BarHeight));
    }

    // a light goes along the title bar
    public override IEnumerable<WindowPart> Parts => Shown().Select(p => new WindowPart(p.Name, p.Index, p.Box, Runs: p.Name == "title" || Turns(p.Name)))
        .Concat(Holders().Select(b => new WindowPart("holder", -1, b.Grow(HolderWide), Runs: true)));

    /// <summary>The slots with a holder around them, along which the movie's light goes without an end. The native light stands still in some
    /// windows, so that an open window costs nothing.</summary>
    protected virtual IEnumerable<Rect2> Holders() { yield break; }
    const float HolderWide = 16;

    public override Vector2 Place(string kind, int index)
    {
        bool any = kind.StartsWith("any ");
        if (any) kind = kind[4..];
        bool some = kind.StartsWith("some ");
        if (some) kind = kind[5..];
        if (kind == "title") return new(size.X / 2, 20);
        var all = Shown().Where(p => p.Name == kind).ToList();
        if (some && all.Count > 0) return all.OrderBy(p => p.Index).ElementAt(Math.Clamp(index, 0, all.Count - 1)).Box.GetCenter();
        int i = all.FindIndex(p => p.Index == Math.Max(0, index));
        if (i < 0) return any ? new(size.X / 2, 20) : throw new ArgumentException($"no part {kind} {index}: the window shows {string.Join(", ", Shown().Select(p => p.Name).Distinct())}");
        return all[i].Box.GetCenter();
    }
}
