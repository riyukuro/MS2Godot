using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The picture of the rewards on a way (<see cref="RewardPath"/>): the movies of five windows have the same pieces for it, each
/// under names of its own.</summary>
public abstract partial class PlacedCanvas
{
    /// <summary>The symbols of a window's way: a reward with its piece of the way, the whole bar, and where the parts stand.</summary>
    protected sealed record PathArt(string Entity, string Way, PathLook Look)
    {
        /// <summary>The goal of the beginning, null when it has none.</summary>
        public string First { get; init; }
        internal string Level, Take, Begin;
        /// <summary>The item of a reward that is not reached is under a dark sheet.</summary>
        public bool Locks { get; init; }
        /// <summary>The word on the button that takes a reward, null for one with a check.</summary>
        public string TakeLabel { get; init; }
        internal void Read(NativePictures p) => (Level, Take, Begin) = (p.ClassOf(Entity, "m_level") ?? "", p.ClassOf(Entity, "m_receive") ?? "", p.ClassOf(Way, "m_starting") ?? "");
    }

    /// <summary>The frames of a reward's piece: the lock, nothing, and the sheet over what was taken.</summary>
    const int LockedPiece = 0, TakenPiece = 10;
    const int WayDepth = 1;
    const double GaugeHigh = 2;
    /// <summary>How wide the button with a word is by itself.</summary>
    const double TakeWide = 52;
    /// <summary>From where on in the button the check lies that is only faint while the button is off.</summary>
    protected const int CheckMark = 2;
    static readonly Func<string, string, bool> unnamed = static (n, _) => n == null;

    static NativePicture WayOf(NativePictures p, PathArt a) => p.Part(a.Entity, "way", unnamed, 0, Transform2D.Identity, to: WayDepth);
    static NativePicture SignOf(NativePictures p, PathArt a, int frame) => p.Part(a.Entity, "sign", unnamed, frame, Transform2D.Identity, from: WayDepth + 1);
    static NativePicture BeginOf(NativePictures p, PathArt a) => p.Part(a.Begin, "ground", unnamed, 0, Transform2D.Identity);

    protected static void AskPath(NativePictures p, PathArt a)
    {
        a.Read(p);
        WayOf(p, a); SignOf(p, a, LockedPiece); SignOf(p, a, TakenPiece); BeginOf(p, a);
        if (a.Locks) Only(p, a.Entity, "m_lock");
        Only(p, a.Entity, "m_point"); Only(p, a.Way, "m_pc");
        p.Fitted(a.Entity, "m_gauge", 0, At(a.Look.WayWide, GaugeHigh));
        if (a.TakeLabel == null) AskCheck(p, a.Take); else AskStretched(p, a.Take, PathLook.TakeWidth / TakeWide);
        Rests(p, a.Level);
        AskSlots(p);
    }

    /// <summary>A row of the way: its beginning, or a reward with the way before it. Its item's slot and the lock over it are the row's own;
    /// the button and the goal are places.</summary>
    /// <param name="label">The goal as a text, when the window has no place for it.</param>
    protected void DrawPathRow(PathArt a, RewardPath path, int row, RowView v, WindowView view, bool label, string begin = null, bool here = false)
    {
        a.Read(pics);
        if (row == 0)
        {
            var ground = BeginOf(pics, a);
            var lead = At(a.Look.Lead, 0);
            DrawPicture(v.Under, ground, lead);
            foreach (var t in ground.Texts) if (t.Initial is ['$', ..]) DrawWrapped(v.Over, t, assets.Str(t.Initial), lead);
            if (begin != null) DrawText(v.Over, Named(pics.Get(a.Level, here ? pics.State(a.Level, "selected_up").End : 0), TextField), Words(begin), lead + (pics.PlaceOf(a.Begin, "levelBtn") ?? At(0, 136)));
            if (path.Count > 0 && path.PartOf(0) <= 0) DrawPlayer(v, a, At(a.Look.Start, 0));
            return;
        }
        int i = row - 1;
        var (r, part) = (path[i], path.PartOf(i));
        var at = At(0, PathLook.Drop);
        DrawPicture(v.Under, WayOf(pics, a), at);
        if (part > 0) DrawPicture(v.Under, pics.Fitted(a.Entity, "m_gauge", 0, At(a.Look.WayWide * part, GaugeHigh)), at + (pics.PlaceOf(a.Entity, "m_gauge") ?? At(PathLook.WayX, 115)));
        if (part >= 1) DrawPicture(v.Under, Only(pics, a.Entity, "m_point"), at);
        if (r.Reward != null) RowSlot(v, At(a.Look.SlotX, PathLook.SlotY), PathLook.SlotSize, view, r.Reward);
        if (r.State == PathState.Locked && r.Reward != null && a.Locks) DrawPicture(v.Over, Only(pics, a.Entity, "m_lock"), at);
        if (r.State != PathState.Ready)
        {
            var sign = SignOf(pics, a, r.State == PathState.Taken ? TakenPiece : LockedPiece);
            DrawPicture(v.Over, sign, at);
            foreach (var t in sign.Texts) if (t.Initial is ['$', ..]) DrawWrapped(v.Over, t, assets.Str(t.Initial), at);
        }
        if (label) DrawText(v.Over, Named(pics.Get(a.Level), TextField), r.Label, at + At(a.Look.LevelX, 132));
        if (part > 0 && (part < 1 || i == path.Count - 1 || path.PartOf(i + 1) <= 0)) DrawPlayer(v, a, At(a.Look.Step * part, 0));
    }

    /// <summary>How much lower than its symbol says the window puts the sign of the player.</summary>
    const double PlayerLower = 1.25;
    /// <summary>The sign of where the player is, on the way at <paramref name="at"/>.</summary>
    void DrawPlayer(RowView v, PathArt a, Vector2 at)
    {
        var place = pics.PlaceOf(a.Way, "m_pc") ?? At(208, 106);
        DrawPicture(v.Over, Only(pics, a.Way, "m_pc"), at - At(place.X, -PlayerLower));
    }

    /// <summary>The picture of the button that takes a reward, or of its goal.</summary>
    protected static Face TakeFace(PathArt a) => a.TakeLabel == null ? new(a.Take) { Fades = CheckMark } : new(a.Take, a.TakeLabel) { Wide = TakeWide };
    protected static Face GoalFace(PathArt a, RewardPath path, int i, bool selected = false) => new(a.Level, i < 0 ? a.First : path[i].Label) { Selected = selected, Off = At(0, PathLook.Drop + 132 - PathLook.LevelY) };
}
