using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// A window whose parts are in one list (<see cref="PlacedWindow.Places"/>): what is looked at and where the mouse goes is read from
/// the native window at that step, and the movie is played with the same places. A part is called as in the window's own list of names,
/// in small letters ("favorite only"), a list's bar "up arrow", "down arrow", "thumb" and "track" (a second list's with its number).
/// "any 17" is one of the parts that are there, whichever: a random walk does not know what it will find.
/// </summary>
public abstract class PlacedHudBehaviour : BehaviourWindow
{
    PlacedWindow last;
    protected abstract string MovieField { get; }
    protected abstract string ControllerField { get; }
    protected abstract Type Spots { get; }
    protected UiController Controller => Field<UiController>(ControllerField);
    protected UiModel Model => Field<UiModel>("hudModel");
    public override MovieDialog Dialog => Field<MovieDialog>(MovieField);
    protected PlacedWindow Win => (Dialog?.View?.Native as PlacedCanvas)?.Drawn ?? last;
    public override IEnumerable<object> Askers => new object[] { Controller };
    public override ICollection<string> Ignored => new[] { "Diag", "Unloaded", "ReleaseAtlases" };
    public override bool PlacesMove => true;

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Model?.ItemSlotSources == null; i++) await Driver.Frames(1);
        await Driver.Seconds(1.5);
        Fill();
        Model.Keys.BackupKeys();
        // the pictures of the native window are read by a worker
        Settings.OriginalInventory = false;
        Fresh();
        Open();
        await Driver.Seconds(2);
        if (Win == null) throw new InvalidOperationException("the native window did not open");
        CloseAtOnce();
        await Driver.Frames(4);
    }

    /// <summary>What the character has, once.</summary>
    protected virtual void Fill() { }
    // a key that one script sets is not there in the next
    public override void Fresh() => Model.Keys.RestoreKeysFromBackup();
    protected abstract void Show();
    public override void Open()
    {
        Show();
        last = Win;
    }

    public override void CloseAtOnce() { if (Dialog != null) Controller.CloseAtOnce(); }

    public override Rect2 Area => new(0, 0, (float)(Win?.Width ?? 100), (float)(Win?.Height ?? 100));

    /// <summary>The strip with the window's name. Some windows can be held by nearly all of their ground (<see cref="PlacedWindow.BarHeight"/>):
    /// what is drawn there is no title.</summary>
    protected virtual double TitleHeight => Win.BarHeight;

    static string NameOf(string spot) => Regex.Replace(spot, "(?<!^)([A-Z])", " $1").ToLowerInvariant();
    protected string NameOf(int part) => NameOf(Enum.GetName(Spots, part) ?? "body");

    /// <summary>A part that moves by itself all the time.</summary>
    protected virtual bool Runs(int part) => false;
    /// <summary>What ends the window: a random walk leaves it alone.</summary>
    protected virtual bool Ends(string name) => name is "close" or "accept" or "cancel";

    Rect2 Box(Place p)
    {
        double top = p.Y, bottom = p.Bottom;
        if (p.List >= 0) (top, bottom) = (Math.Max(top, Win.Lists[p.List].Y), Math.Min(bottom, Win.Lists[p.List].Y + Win.Lists[p.List].Height));
        return new((float)p.X, (float)top, (float)p.Width, (float)Math.Max(0, bottom - top));
    }

    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            if (Win is not { } w) yield break;
            var all = w.Places;
            // a later place lies over an earlier one, and the first part that holds a point names it
            for (int i = all.Count - 1; i >= 0; i--)
                if (Box(all[i]) is { Size.Y: > 6 } box) yield return new(NameOf(all[i].Part), Alone(all, all[i]) ? -1 : all[i].Index, box, Runs: Runs(all[i].Part));
            for (int l = 0; l < w.Lists.Count; l++)
                if (w.Lists[l] is { Hidden: false, Bar: { Width: > 0 } b }) yield return new("scroll bar", l == 0 ? -1 : l, new((float)b.X, (float)b.Y, (float)b.Width, (float)(b.Track + 2 * b.Arrow)));
            yield return new("title", -1, new(0, 0, (float)w.Width, (float)TitleHeight));
        }
    }

    static bool Alone(PlaceList all, Place p)
    {
        if (p.Index != 0) return false;
        for (int i = 0; i < all.Count; i++) if (all[i].Part == p.Part && all[i].Index != 0) return false;
        return true;
    }

    protected static Vector2 At(double x, double y) => new((float)x, (float)y);

    public override Vector2 Place(string kind, int i)
    {
        var w = Win;
        var list = w.Lists.Count > Math.Max(0, i) ? w.Lists[Math.Max(0, i)] : null;
        switch (kind)
        {
            case "title": return At(w.Width / 3, TitleHeight / 2);
            case "body": return At(w.Width / 2, w.Height - 6);
            case "up arrow": return At(list.Bar.X + list.Bar.Width / 2, list.Bar.Y + list.Bar.Arrow / 2);
            case "down arrow": return At(list.Bar.X + list.Bar.Width / 2, list.Bar.Y + list.Bar.Arrow * 1.5 + list.Bar.Track);
            case "thumb": return At(list.Bar.X + list.Bar.Width / 2, list.Bar.Y + list.Bar.Arrow + Math.Min(12, list.Bar.ThumbHeight / 2));         // while the first row is shown
            case "track": return At(list.Bar.X + list.Bar.Width / 2, list.Bar.Y + list.Bar.Arrow + list.Bar.Track - 12);
        }
        var all = w.Places;
        var there = Enumerable.Range(0, all.Count).Select(n => all[n]).Where(p => Box(p).Size.Y > 12 && (kind == "any" ? !Ends(NameOf(p.Part)) : NameOf(p.Part) == kind)).ToList();
        if (there.Count == 0)
        {
            if (kind != "any" && !Enum.GetNames(Spots).Any(n => NameOf(n) == kind)) throw new ArgumentException("no part " + kind);
            return Place("body", 0);        // it is not shown at this moment
        }
        if (kind == "any") return there[i % there.Count] is var p ? PointIn(NameOf(p.Part), Box(p)) : default;
        var one = there.FirstOrDefault(p => p.Index == Math.Max(i, 0));
        return one.Part == 0 ? Place("body", 0) : PointIn(kind, Box(one));
    }

    /// <summary>Where a part is pressed: its middle, or for one that is wider in the native window than in the movie a point both have.</summary>
    protected virtual Vector2 PointIn(string part, Rect2 box) => box.GetCenter();

    /// <summary>What this window's walk does beside the hand's usual ways.</summary>
    protected virtual string[] Habits => new[] { "out" };

    public override string Wander(Random r)
    {
        string any = "any " + r.Next(1000);
        return r.Next(20) switch
        {
            0 or 1 or 2 or 3 or 4 => "click " + any,
            5 or 6 or 7 => "over " + any,
            8 => "double " + any,
            9 => "right " + any,
            10 => "press " + any,
            11 or 12 => "release",
            13 => $"drag {any} -> any {r.Next(1000)}",
            14 => $"wheel {any} {r.Next(1, 4) * (r.Next(3) == 0 ? -1 : 1)}",
            15 => Pick(r, "out", "click title", "click body"),
            16 => r.Next(3) == 0 ? "reopen" : "out",
            _ => Pick(r, Habits),
        };
    }
}
