using System;
using System.Collections.Generic;
using Ms2.Avm2;

namespace Ms2.Ui.Hud;

public enum GameMenuPart { None, Entry, Row, List, Portrait, Camera, Upload, Quest, PetInfo, PetAttack }

/// <summary>An entry of the game menu: a picture of the bar, or a row of the list one of them opens.</summary>
public sealed class GameMenuEntry
{
    internal GameMenuEntry(in GameMenuRow from, GameMenuEntry parent, bool rings)
    {
        this.rings = rings;
        (given, givenOn) = (from.Caption ?? "", from.Enabled ?? true);
        (Name, Face, Caption, Row, Col, Parent) = (from.Name, from.Name, from.Caption ?? "", from.Row, from.Col, parent);
        Enabled = from.Enabled ?? true;
    }

    readonly string given;
    readonly bool givenOn;

    /// <summary>As it was when it was made, but for its place.</summary>
    internal void Renew()
    {
        (Face, Caption, Enabled, Selected, Popup) = (Name, given, givenOn, false, "");
        count = 0;
        isNew = circle = up = tag = false;
        if (Rows == null) return;
        foreach (var r in Rows) r.Renew();
    }

    public readonly string Name;
    public readonly int Row, Col;
    /// <summary>The top entry whose list this row is in, null for a top entry.</summary>
    public readonly GameMenuEntry Parent;
    /// <summary>The rows of the list, the lowest first; null for an entry without one.</summary>
    public List<GameMenuEntry> Rows { get; internal set; }
    /// <summary>The name of the picture.</summary>
    public string Face { get; internal set; }
    public string Caption { get; internal set; }
    public bool Enabled { get; internal set; }
    /// <summary>Its window is open.</summary>
    public bool Selected { get; internal set; }

    readonly bool rings;
    internal int count;
    internal bool isNew, circle, up;
    /// <summary>The group's own tag: it follows the last word on any of its rows, not whether one of them is still new.</summary>
    internal bool tag;
    /// <summary>The text of the mark over the entry, empty for none. A group shows the one that was set last on any of its rows.</summary>
    public string Popup { get; internal set; } = "";

    bool Any(Func<GameMenuEntry, bool> of)
    {
        foreach (var r in Rows) if (of(r)) return true;
        return false;
    }

    /// <summary>The number in the mark: a group's is its rows' together.</summary>
    public int Count
    {
        get
        {
            if (Rows == null) return count;
            int all = 0;
            foreach (var r in Rows) all += r.count;
            return all;
        }
    }

    /// <summary>The "new" tag stands on a group from a row's being marked until a new row is picked; the menu without red circles shows
    /// it on the row too. An entry without a list never wears it.</summary>
    public bool New => Rows != null ? tag : !rings && Parent != null && isNew;
    public bool Circle => rings && (Rows != null ? Any(static r => r.circle) : circle);
    /// <summary>The up arrow stands on a group and in a list, not on an entry without one.</summary>
    public bool Up => Rows != null ? Any(static r => r.up) : Parent != null && up;

    /// <summary>One of the three marks at the upper right shows: the red circle before the tag before the number.
    /// The Korean movie shows the tag or the number by which of them was set last.</summary>
    public bool ShowsNew => New && !Circle;
    public bool ShowsCount => Count > 0 && !Circle && !New;

    /// <summary>Where the entry stands in the menu, and how much larger than the movie's it is.</summary>
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Scale { get; internal set; } = 1;

    /// <summary>The press area.</summary>
    public ChatRect Area
    {
        get
        {
            var a = Rows != null ? GameMenuWindow.GroupArea : GameMenuWindow.PlainArea;
            return new(X + a.X * Scale, Y + a.Y * Scale, a.W * Scale, a.H * Scale);
        }
    }
}

/// <summary>
/// The game menu (movie "uigamemenudialog"): the player's portrait with its small buttons, and beside it the entries. A group opens
/// the list of its rows while the mouse is on it. Places are from the point the movie puts its own parts by.
/// </summary>
public sealed class GameMenuWindow : IDrawnWindow
{
    /// <summary>The movie's own measures.</summary>
    public const double MenusX = 146, MenusY = -1, ColumnStep = 56, RowStep = 60, BottomRowY = 120;
    public const double ListWidth = 178, ListRow = 51, ListRim = 3, ListLeft = 2, ListGap = 3, ListMiddle = 24.5;
    /// <summary>The shadows under the bottom row.</summary>
    public const double GroundX = 114, GroundY = 34;
    /// <summary>An entry's button and its caption, from the entry's own point.</summary>
    public const double ButtonX = 6, PlainButtonY = 8, GroupButtonY = 3;
    public static readonly ChatRect CaptionBox = new(-4, 28, 56, 37);
    /// <summary>The press area of an entry and of a group, from the entry's own point.</summary>
    public static readonly ChatRect PlainArea = new(6, 8, 37, 44), GroupArea = new(0.3, 0.3, 48, 55);
    public static readonly ChatRect Portrait = new(35, 64, 106, 121), Camera = new(25, 154, 26, 31), Upload = new(51, 154, 26, 31),
        Quest = new(64, 13, 47, 52), PetInfo = new(6, 126, 32, 38), PetAttack = new(-12, 138, 26, 25);
    /// <summary>The seconds a list takes to come up, and how far it comes.</summary>
    const double OpenTime = 0.2, OpenWay = 50, Overshoot = 1.70158;

    readonly bool rings;
    /// <param name="rings">The menu has the red circle: the Korean movie does, the global one has no picture for it.</param>
    public GameMenuWindow(bool rings = true) => this.rings = rings;

    readonly List<GameMenuEntry> entries = new();
    public IReadOnlyList<GameMenuEntry> Entries => entries;

    /// <summary>An entry or a row was picked: the name to report.</summary>
    public Action<string> Picked;
    /// <summary>One of the small buttons was pressed.</summary>
    public Action<GameMenuPart> Clicked;
    /// <summary>The mouse came to another part; the entry is the one or the row it is on.</summary>
    public Action<GameMenuPart, GameMenuEntry> Hovered;
    /// <summary>The entries, the small buttons shown or the open list changed: the press areas follow.</summary>
    public Action Rearranged;
    public Action Changed { get; set; }
    public bool Dirty => marked || stepped;
    bool marked = true, stepped;

    public bool HasQuest { get; private set; }
    public bool Epic { get; private set; }
    public bool HasPet { get; private set; }
    public bool HasPetAttack { get; private set; }
    /// <summary>The pet attacks by itself.</summary>
    public bool PetAuto { get; private set; }

    public GameMenuPart HoverPart { get; private set; }
    public GameMenuEntry HoverEntry { get; private set; }
    GameMenuPart pressPart;
    GameMenuEntry pressEntry;
    /// <summary>The group whose list is open, null for none.</summary>
    public GameMenuEntry Open { get; private set; }
    /// <summary>The list just opened and the mouse was on none of its rows yet: the lowest one is lit, as the one the group's own
    /// button picks.</summary>
    public bool FirstLit { get; private set; }
    GameMenuEntry shut;       // closed by a press on its button: it stays closed until the mouse left it
    double openTime = OpenTime;

    // ---- what the controller sets

    public void Clear()
    {
        entries.Clear();
        Rest();
    }

    /// <summary>The same entries again, as they were when they were made; they keep their places.</summary>
    public void Renew()
    {
        foreach (var e in entries) e.Renew();
        Rest();
    }

    /// <summary>No list is open and nothing under the mouse, until it moves again.</summary>
    void Rest()
    {
        shut = null;
        (pressPart, pressEntry) = (GameMenuPart.None, null);
        Close();
        SetHover(GameMenuPart.None, null);
        Arranged();
    }

    public void Add(in GameMenuRow entry, IReadOnlyList<GameMenuRow> rows)
    {
        var e = new GameMenuEntry(entry, null, rings) { X = MenusX + entry.Col * ColumnStep, Y = MenusY + BottomRowY - entry.Row * RowStep };
        if (rows != null)
        {
            e.Rows = new(rows.Count);
            // the movie lays the last child lowest
            for (int i = rows.Count - 1; i >= 0; i--) e.Rows.Add(new GameMenuEntry(rows[i], e, rings));
        }
        entries.Add(e);
        Arranged();
    }

    public GameMenuEntry Find(string name)
    {
        foreach (var e in entries) if (e.Name == name) return e;
        return null;
    }

    /// <summary>The row of that name in the entry's list, else the entry.</summary>
    static GameMenuEntry Within(GameMenuEntry e, string name)
    {
        if (e.Rows != null) foreach (var r in e.Rows) if (r.Name == name) return r;
        return e;
    }

    public void SetCount(GameMenuEntry e, string name, int count) { if (Within(e, name) is var r && r.count != count) { r.count = count; MarkAll(); } }
    public void SetNew(GameMenuEntry e, string name, bool on)
    {
        var r = Within(e, name);
        if (r.isNew == on && e.tag == on) return;
        r.isNew = e.tag = on;
        MarkAll();
    }
    public void SetUp(GameMenuEntry e, string name, bool on) { if (Within(e, name) is var r && r.up != on) { r.up = on; MarkAll(); } }
    public void SetCircle(GameMenuEntry e, string name, bool on) { if (Within(e, name) is var r && r.circle != on) { r.circle = on; MarkAll(); } }
    public void SetEnabled(GameMenuEntry e, string name, bool on) { if (Within(e, name) is var r && r.Enabled != on) { r.Enabled = on; MarkAll(); } }
    public void SetPopup(GameMenuEntry e, string name, string text)
    {
        var r = Within(e, name);
        if (r.Popup == text && e.Popup == text) return;
        r.Popup = text;
        e.Popup = text;
        MarkAll();
    }
    public void SetFace(GameMenuEntry e, string face) { if (e.Face != face) { e.Face = face; MarkAll(); } }
    public void SetSelected(GameMenuEntry e, bool on) { if (e.Selected != on) { e.Selected = on; MarkAll(); } }

    public void SetCaption(string name, string caption)
    {
        foreach (var e in entries)
            if (Within(e, name) is var r && r.Name == name && r.Caption != caption) { r.Caption = caption; MarkAll(); }
    }

    public void SetQuest(bool any, bool epic)
    {
        if (any == HasQuest && (any && epic) == Epic) return;
        (HasQuest, Epic) = (any, any && epic);
        Arranged();
    }

    public void SetPet(bool shown, int attackType, int auto)
    {
        var now = (shown, attackType != 0, auto != 0);
        if (now == (HasPet, HasPetAttack, PetAuto)) return;
        (HasPet, HasPetAttack, PetAuto) = now;
        Arranged();
    }

    public void SetPetAuto(bool on) { if (PetAuto != on) { PetAuto = on; MarkAll(); } }

    /// <summary>Something else under the resting mouse now, or no longer there.</summary>
    void Arranged()
    {
        if (HoverPart != GameMenuPart.None && !Shows(HoverPart)) SetHover(GameMenuPart.None, null);
        Rearranged?.Invoke();
        MarkAll();
    }

    // ---- places

    /// <summary>Puts an entry elsewhere: the touch controls have their own places for them.</summary>
    public bool Place(GameMenuEntry e, double x, double y, double scale)
    {
        if (e.X == x && e.Y == y && e.Scale == scale) return false;
        (e.X, e.Y, e.Scale) = (x, y, scale);
        return true;
    }

    /// <summary>The shadows: whether they show, their place and how much larger they are than the movie's, below 0 for mirrored.</summary>
    public (bool Shown, double X, double Y, double ScaleX, double ScaleY) Ground { get; private set; } = (true, GroundX, GroundY, 1, 1);
    public bool PlaceGround(bool shown, double x, double y, double scaleX, double scaleY)
    {
        var to = (shown, x, y, scaleX, scaleY);
        if (Ground == to) return false;
        Ground = to;
        return true;
    }

    /// <summary>How far the portrait and its small buttons stand from the movie's place.</summary>
    public (double X, double Y) CornerShift { get; private set; }
    public bool PlaceCorner(double x, double y)
    {
        if (CornerShift == (x, y)) return false;
        CornerShift = (x, y);
        return true;
    }

    /// <summary>The side of a small button's place under a finger, 0 for the movie's own places, and how much larger the entries are then.</summary>
    public double Finger { get; private set; }
    public double FingerScale { get; private set; } = 1;
    public bool SetFinger(double side, double scale)
    {
        if (Finger == side && FingerScale == scale) return false;
        (Finger, FingerScale) = (side, scale);
        return true;
    }

    /// <summary>The place of a small button or of the portrait.</summary>
    public ChatRect PlaceOf(GameMenuPart part) => HomeOf(part) is var r ? r with { X = r.X + CornerShift.X, Y = r.Y + CornerShift.Y } : default;

    /// <summary>That place before the portrait was moved. Under a finger the two pet buttons and the two picture buttons stand in cells
    /// beside the portrait, on its lower edge; the quest button keeps its middle over the head.</summary>
    public ChatRect HomeOf(GameMenuPart part)
    {
        if (Finger <= 0) return BoxOf(part);
        double x = Portrait.X + Portrait.W, y = Portrait.Y + Portrait.H - Finger;
        return part switch
        {
            GameMenuPart.Camera => new(x, y, Finger, Finger),
            GameMenuPart.Upload => new(x + Finger, y, Finger, Finger),
            GameMenuPart.PetInfo => new(x, y - Finger, Finger, Finger),
            GameMenuPart.PetAttack => new(x + Finger, y - Finger, Finger, Finger),
            GameMenuPart.Quest => new(Quest.X + (Quest.W - Finger) / 2, Quest.Y + (Quest.H - Finger) / 2, Finger, Finger),
            _ => BoxOf(part),
        };
    }

    /// <summary>How a small button's picture is drawn against the movie's: its size, and the way from the movie's middle to its own.
    /// Under a finger the pictures are as high as an entry's button.</summary>
    public (double Scale, double X, double Y) FaceOf(GameMenuPart part)
    {
        if (Finger <= 0) return (1, 0, 0);
        ChatRect from = BoxOf(part), to = HomeOf(part);
        double scale = part == GameMenuPart.Quest ? FingerScale : FingerScale * ButtonHeight / from.H;
        return (scale, to.X + to.W / 2 - scale * (from.X + from.W / 2), to.Y + to.H / 2 - scale * (from.Y + from.H / 2));
    }
    const double ButtonHeight = 37;

    /// <summary>Entries were moved by <see cref="Place"/>, or the list has another place: the press areas and the picture follow.</summary>
    public void Moved() { Rearranged?.Invoke(); MarkAll(); }

    /// <summary>Another place for an entry's open list than over its button: its left and its lower edge.</summary>
    public Func<GameMenuEntry, (double Left, double Bottom, double Scale)?> ListPlace;

    public static double ListHeight(int rows) => rows * ListRow + 2 * ListRim;

    /// <summary>The list of a group when it is open and at rest, and how much larger than the movie's it is.</summary>
    public (ChatRect Box, double Scale) ListBox(GameMenuEntry e)
    {
        double h = ListHeight(e.Rows.Count);
        if (ListPlace?.Invoke(e) is var (left, bottom, scale)) return (new(left, bottom - h * scale, ListWidth * scale, h * scale), scale);
        return (new(e.X + ListMiddle * e.Scale - ListWidth / 2, e.Y - ListGap - h, ListWidth, h), 1);
    }

    /// <summary>The list and the gap under it down to its button: the mouse on its way from the one to the other keeps the list open.</summary>
    public ChatRect ListReach(GameMenuEntry e) => ListBox(e).Box is var box ? box with { H = Math.Max(box.H, e.Area.Y - box.Y) } : default;

    /// <summary>A row of an open list; the first one is the lowest.</summary>
    public ChatRect RowBox(GameMenuEntry group, int row)
    {
        var (box, s) = ListBox(group);
        return new(box.X + ListLeft * s, box.Y + (ListRim + ListRow * (group.Rows.Count - 1 - row)) * s, (ListWidth - 2 * ListLeft) * s, ListRow * s);
    }

    /// <summary>How far the open list still is below its place, and how much of it is seen.</summary>
    public (double Below, double Alpha) ListMotion
    {
        get
        {
            if (openTime >= OpenTime) return (0, 1);
            double t = openTime / OpenTime - 1, e = t * t * ((Overshoot + 1) * t + Overshoot) + 1;
            return (OpenWay * (1 - e), Math.Clamp(e, 0, 1));
        }
    }

    bool Shows(GameMenuPart part) => part switch
    {
        GameMenuPart.Quest => HasQuest,
        GameMenuPart.PetInfo => HasPet,
        GameMenuPart.PetAttack => HasPetAttack,
        GameMenuPart.List or GameMenuPart.Row => Open != null,
        _ => true,
    };

    /// <summary>The movie's place of a small button or of the portrait.</summary>
    public static ChatRect BoxOf(GameMenuPart part) => part switch
    {
        GameMenuPart.Portrait => Portrait,
        GameMenuPart.Camera => Camera,
        GameMenuPart.Upload => Upload,
        GameMenuPart.Quest => Quest,
        GameMenuPart.PetInfo => PetInfo,
        GameMenuPart.PetAttack => PetAttack,
        _ => default,
    };

    /// <summary>The small buttons and the portrait, what lies on top first.</summary>
    static readonly GameMenuPart[] Fixed = [GameMenuPart.Quest, GameMenuPart.PetAttack, GameMenuPart.PetInfo, GameMenuPart.Camera, GameMenuPart.Upload, GameMenuPart.Portrait];

    /// <summary>What is at a place. The open list lies over everything but the button that opened it: the list comes up from
    /// behind it, and a press on it means the button.</summary>
    public (GameMenuPart Part, GameMenuEntry Entry) At(double x, double y)
    {
        if (Open != null)
        {
            if (Open.Area.Has(x, y)) return (GameMenuPart.Entry, Open);
            double below = ListMotion.Below * ListBox(Open).Scale;
            for (int i = 0; i < Open.Rows.Count; i++)
                if (RowBox(Open, i).Has(x, y - below)) return (GameMenuPart.Row, Open.Rows[i]);
            if (ListBox(Open).Box.Has(x, y - below) || ListReach(Open).Has(x, y)) return (GameMenuPart.List, null);
        }
        // the movie lays each entry under the ones it has
        foreach (var e in entries)
            if (e.Area.Has(x, y)) return (GameMenuPart.Entry, e);
        foreach (var part in Fixed)
            if (Shows(part) && PlaceOf(part).Has(x, y)) return (part, null);
        return default;
    }

    // ---- the looks

    /// <summary>The state of an entry's clip in the movie.</summary>
    public string StateOf(GameMenuEntry e)
    {
        bool on = HoverEntry == e, down = on && pressEntry == e, chosen = e.Parent == null ? e.Selected : FirstLit && e.Parent.Rows[0] == e;
        if (!e.Enabled) return e.Parent == null && chosen ? "selected_disabled" : "disabled";
        if (chosen) return down ? "selected_down" : on ? "selected_over" : "selected_up";
        return down ? "down" : on ? "over" : "up";
    }

    public string StateOf(GameMenuPart part)
    {
        bool on = HoverPart == part, down = on && pressPart == part;
        if (part == GameMenuPart.PetAttack && PetAuto) return down ? "selected_down" : on ? "selected_over" : "selected_up";
        return down ? "down" : on ? "over" : "up";
    }

    public void MarkAll() { marked = true; Changed?.Invoke(); }

    /// <summary>Whether to draw all again, once; false for a step of the opening list only.</summary>
    public bool TakeDirty()
    {
        bool was = marked;
        marked = stepped = false;
        return was;
    }

    // ---- the list

    void Show(GameMenuEntry group)
    {
        if (group == Open) return;
        Open = group;
        openTime = group == null ? OpenTime : 0;
        FirstLit = group != null;
        Rearranged?.Invoke();
        MarkAll();
    }

    void Close() => Show(null);

    /// <summary>Closes the open list. It stays closed until the mouse left the group's button.</summary>
    public void HideList()
    {
        shut = Open ?? shut;
        Close();
    }

    /// <summary>Opens the list of a group, for a finger and for the guide.</summary>
    public void ShowList(GameMenuEntry group)
    {
        shut = null;
        Show(group?.Rows is { Count: > 0 } ? group : null);
    }

    public bool Counting => openTime < OpenTime;
    public void Advance(double dt)
    {
        if (!Counting) return;
        openTime = Math.Min(OpenTime, openTime + Math.Min(dt, 0.05));
        stepped = true;
        if (openTime >= OpenTime) Rearranged?.Invoke();
        Changed?.Invoke();
    }

    public void Wake() => Changed?.Invoke();

    // ---- the mouse

    public bool Pressing => pressPart != GameMenuPart.None;

    void SetHover(GameMenuPart part, GameMenuEntry entry)
    {
        if (Lights == LitParts.None) (part, entry) = (GameMenuPart.None, null);   // a press lights its own part only, by the mouse too
        if (part == HoverPart && entry == HoverEntry) return;
        (HoverPart, HoverEntry) = (part, entry);
        if (entry?.Parent != null) FirstLit = false;
        MarkAll();
        Hovered?.Invoke(part, entry);
    }

    void EndPress()
    {
        if (!Pressing) return;
        (pressPart, pressEntry) = (GameMenuPart.None, null);
        MarkAll();
    }

    public LitParts Lights { get; set; }

    public void MouseMove(double x, double y)
    {
        var (part, entry) = At(x, y);
        if (entry != shut) shut = null;
        // a press goes on where it began; another part neither lights up nor opens under it
        if (Pressing && (part != pressPart || entry != pressEntry))
        {
            if (part is not (GameMenuPart.Row or GameMenuPart.List) && (entry == null || entry != Open)) Close();
            (part, entry) = (GameMenuPart.None, null);
        }
        else if (part is not (GameMenuPart.Row or GameMenuPart.List))
            Show(part == GameMenuPart.Entry && entry.Rows is { Count: > 0 } && entry != shut ? entry : null);
        SetHover(part, entry);
    }

    public void MouseGone()
    {
        shut = null;
        EndPress();
        Close();
        SetHover(GameMenuPart.None, null);
    }

    public void PressedOutside()
    {
        EndPress();
        Close();
    }

    public void MouseDown(double x, double y)
    {
        MouseMove(x, y);
        (pressPart, pressEntry) = (HoverPart, HoverEntry);
        MarkAll();
    }

    public void MouseUp(double x, double y, bool shift = false)
    {
        var (part, entry) = (pressPart, pressEntry);
        EndPress();
        var at = At(x, y);
        if (part == GameMenuPart.None || at != (part, entry)) { MouseMove(x, y); return; }
        if (entry == null) { if (part is not (GameMenuPart.List or GameMenuPart.Portrait)) Clicked?.Invoke(part); return; }
        Pick(entry);
    }

    /// <summary>Picks an entry or a row: a group is its first row, or itself while that one is off. False when it is off.</summary>
    public bool Pick(GameMenuEntry entry)
    {
        if (!entry.Enabled) return false;
        var picked = entry.Rows is { Count: > 0 } rows && rows[0].Enabled ? rows[0] : entry;
        string name = picked.Name;
        if (picked.isNew) picked.isNew = (picked.Parent ?? picked).tag = false;
        if (entry.Rows != null || entry.Parent != null) { shut = entry.Parent == null ? entry : null; Close(); }
        MarkAll();
        Picked?.Invoke(name);
        return true;
    }

    public void RightDown(double x, double y) { }
    public void RightUp(double x, double y) { }
    public bool Wheel(double x, double y, int steps) => false;

    /// <summary>The movie's own buttons play their sounds by the movie's sound names, as every other movie's button does.</summary>
    public PressSounds Sounds => PartSounds;
    static readonly PressSounds PartSounds = PressSounds.Of<GameMenuPart>((GameMenuPart.None, "beside the buttons"), (GameMenuPart.List, "the rim of the list"),
        (GameMenuPart.Portrait, "the portrait, no button"));
    public string PressSound(double x, double y) => At(x, y) is var (part, entry) && entry is not { Enabled: false } ? PartSounds[(int)part] : null;
}
