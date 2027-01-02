using System;
using System.Collections.Generic;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Guide;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// The game menu drawn by the engine, on the stage of the dialogs (<see cref="NativeWindowHost"/>). What it reports reaches its
/// <see cref="GameMenuController"/> under the names of the movie's callbacks: an entry's is its own name.
/// Each entry is an object on the stage by the movie's name, so the guide's arrows and the touch controls find and move it as they do the
/// movie's; the window takes its places from there (<see cref="CarriersMoved"/>).
/// </summary>
public sealed class GameMenuHost : NativeWindowHost, INativeGameMenu
{
    public readonly GameMenuWindow Menu;

    readonly GameMenuController controller;

    /// <summary>An entry's objects: the entry, its press area, and its handle for the controller.</summary>
    sealed class Carrier(GameMenuHost host, GameMenuEntry entry) : IGameMenuButton
    {
        public readonly GameMenuEntry Entry = entry;
        public AsSprite Object, Button;
        /// <summary>The place the touch controls gave its list: the list's middle and its lower edge, in the window's units.</summary>
        public (double Middle, double Bottom, double Scale)? List;

        GameMenuWindow Menu => host.Menu;
        public void SetNotifyCount(string name, int count) => Menu.SetCount(Entry, name, count);
        public void SetNotifyNew(string name, bool on) => Menu.SetNew(Entry, name, on);
        public void SetNotifyUp(string name, bool on) => Menu.SetUp(Entry, name, on);
        public void SetNotifyRedCircle(string name, bool on) => Menu.SetCircle(Entry, name, on);
        public void SetEventPopup(string name, string text) => Menu.SetPopup(Entry, name, text);
        public void SetMenuEnable(string name, bool on) => Menu.SetEnabled(Entry, name, on);
        public void SetFace(string face) => Menu.SetFace(Entry, face);
        public void SetFocused(bool on) => Menu.SetSelected(Entry, on);
        public bool Enabled => Entry.Enabled;
        public bool Expanded => Menu.Open == Entry;
    }

    readonly List<Carrier> carriers = new();
    AsSprite menus, deco, list;
    readonly (GameMenuPart Part, AsSprite Box)[] small =
        [(GameMenuPart.Camera, null), (GameMenuPart.Upload, null), (GameMenuPart.PetInfo, null), (GameMenuPart.PetAttack, null), (GameMenuPart.Quest, null)];

    /// <summary>The movie's size as its ground gives it; the menu stands in the corner by it.</summary>
    public const int Width = 497, Height = 195;
    public (int Width, int Height) Size => (Width, Height);

    /// <param name="rings">The version's movie has the red circle.</param>
    public GameMenuHost(GameMenuController controller, bool rings) : this(controller, new GameMenuWindow(rings)) { }

    GameMenuHost(GameMenuController controller, GameMenuWindow menu)
        : base(controller.Movie, menu, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        this.controller = controller;
        Menu = menu;
        Menu.Picked = name => Send(name);
        Menu.Clicked = part => Send(Callback(part));
        Menu.Hovered = OnHover;
        Menu.Rearranged = PlaceBoxes;
        Menu.ListPlace = ListPlace;
        controller.Native = this;
    }

    public override void Release()
    {
        if (controller.Native == this) controller.Native = null;
    }

    static string Callback(GameMenuPart part) => part switch
    {
        GameMenuPart.Camera => "OnCamera",
        GameMenuPart.Upload => "OnUgcUpload",
        GameMenuPart.Quest => "OnQuest",
        GameMenuPart.PetInfo => "OnPetInfo",
        _ => "OnPetAttack",
    };

    // ---- the objects on the stage

    AsObject INativeGameMenu.Open(UiHost host) => Build(host);

    protected override void Built(AsMovieClip entity)
    {
        deco = Box(entity, "m_deco", 364, 152);
        (deco.x, deco.y, deco.mouseEnabled) = (GameMenuWindow.GroundX, GameMenuWindow.GroundY, false);
        deco.HitTestDisabled = true;              // a picture alone: a press between the icons is the field's
        for (int i = 0; i < small.Length; i++)
        {
            var part = small[i].Part;
            var r = GameMenuWindow.BoxOf(part);
            var box = small[i].Box = Box(entity, part switch
            {
                GameMenuPart.Camera => "m_camera",
                GameMenuPart.Upload => "m_directory",
                GameMenuPart.PetInfo => "m_petInfo",
                GameMenuPart.PetAttack => "m_petAttack",
                _ => "m_quest",
            }, r.W, r.H);
            (box.x, box.y) = (r.X, r.Y);
        }
        menus = Make<AsSprite>("flash.display.Sprite");
        (menus.name, menus.x, menus.y) = ("m_menus", GameMenuWindow.MenusX, GameMenuWindow.MenusY);
        entity.addChild(menus);
        menus.SetDynamic("getChildObjectPos", Asked("getChildObjectPos", RowPlace));
        GuideObjectNode.AnswerWidth(menus, 0);
        list = Box(entity, "m_list", 1, 1);
        Known(entity);
        PlaceBoxes();
    }

    /// <summary>The children by their names as the movie's are: a member of the object they are in.</summary>
    static void Known(AsContainer parent)
    {
        for (int i = 0; i < parent.numChildren; i++)
            if (parent.getChildAt(i) is { name: { } name } child) parent.SetDynamic(name, child);
    }

    void IGameMenuView.Clear()
    {
        foreach (var c in carriers) menus.removeChild(c.Object);
        carriers.Clear();
        Menu.Clear();
    }

    bool IGameMenuView.Renew()
    {
        foreach (var c in carriers) if (c.Object.parent != menus) return false;   // of a dialog opened before
        Menu.Renew();
        return carriers.Count > 0;
    }

    void IGameMenuView.Add(in GameMenuRow entry, IReadOnlyList<GameMenuRow> rows)
    {
        Menu.Add(entry, rows);
        var e = Menu.Entries[^1];
        var c = new Carrier(this, e) { Object = Make<AsSprite>("flash.display.Sprite"), Button = Make<AsSprite>("flash.display.Sprite") };
        (c.Object.name, c.Object.x, c.Object.y) = (e.Name, e.X - GameMenuWindow.MenusX, e.Y - GameMenuWindow.MenusY);
        (c.Button.name, c.Button.x, c.Button.y) = ("m_button", GameMenuWindow.ButtonX, rows != null ? GameMenuWindow.GroupButtonY : GameMenuWindow.PlainButtonY);
        var a = rows != null ? GameMenuWindow.GroupArea : GameMenuWindow.PlainArea;
        var hit = Box(c.Button, "m_hitArea", a.W, a.H);
        (hit.x, hit.y) = (a.X - c.Button.x, a.Y - c.Button.y);
        c.Object.addChild(c.Button);
        GuideObjectNode.AnswerWidth(c.Object, PlainTipWidth);
        GuideObjectNode.AnswerWidth(c.Button, PlainTipWidth);
        var t = GameMenuWindow.CaptionBox;
        var tag = Box(c.Object, "tag", t.W, t.H);
        (tag.x, tag.y, tag.mouseEnabled) = (t.X, t.Y, false);
        tag.HitTestDisabled = true;   // text alone: a press on it is the field's, as with the movie
        Known(c.Button);
        Known(c.Object);
        menus.addChildAt(c.Object, 0);   // the movie lays a later entry under the ones it has
        carriers.Add(c);
    }

    void IGameMenuView.Added() { }

    IGameMenuButton IGameMenuView.Button(string name)
    {
        foreach (var c in carriers) if (c.Entry.Name == name) return c;
        return null;
    }

    void IGameMenuView.SetCaption(string name, string caption) => Menu.SetCaption(name, caption);
    void IGameMenuView.SetPetInfo(bool shown, int attackType, int auto) => Menu.SetPet(shown, attackType, auto);
    void IGameMenuView.SetPetAttack(int state) => Menu.SetPetAuto(state != 0);
    void IGameMenuView.SetQuest(bool any, bool epic) => Menu.SetQuest(any, epic);

    /// <summary>A row of a list is no part of the movie's menu, which comes to the front only for a press on itself.</summary>
    protected override bool RaisedByPress => Menu.HoverPart is not (GameMenuPart.Row or GameMenuPart.List);

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (GameMenuWindow.Portrait.W, GameMenuWindow.Portrait.H, 0, 0);
    protected override (double X, double Y, double BarX, double BarY) Places => (GameMenuWindow.Portrait.X, GameMenuWindow.Portrait.Y, 0, 0);

    /// <summary>The small buttons that show, and the open list's own area.</summary>
    void PlaceBoxes()
    {
        if (list == null) return;
        foreach (var (part, box) in small)
            box.visible = part switch
            {
                GameMenuPart.Quest => Menu.HasQuest,
                GameMenuPart.PetInfo => Menu.HasPet,
                GameMenuPart.PetAttack => Menu.HasPetAttack,
                _ => true,
            };
        list.visible = Menu.Open != null;
        if (Menu.Open == null)
        {
            (list.x, list.y, list.width, list.height) = (0, 0, 1, 1);
            return;
        }
        // from its place down to the button: the mouse on its way up there stays on the menu while the list comes
        var r = Menu.ListReach(Menu.Open);
        (list.x, list.y, list.width, list.height) = (r.X, r.Y, r.W, r.H);
    }

    // ---- the touch controls and the guide

    /// <summary>The touch controls moved the entries' objects, or gave a list another place.</summary>
    public void CarriersMoved()
    {
        bool moved = listMoved;
        listMoved = false;
        foreach (var c in carriers)
        {
            var m = c.Object.Matrix;
            moved |= Menu.Place(c.Entry, GameMenuWindow.MenusX + m.Tx, GameMenuWindow.MenusY + m.Ty, m.A);
        }
        var g = deco.Matrix;
        moved |= Menu.PlaceGround(deco.IsVisible, g.Tx, g.Ty, g.A, g.D);
        // the portrait and all of its buttons go together
        var (camera, home) = (small[0].Box, Menu.HomeOf(GameMenuPart.Camera));
        moved |= Menu.PlaceCorner(Math.Round(camera.x - home.X, 3), Math.Round(camera.y - home.Y, 3));
        if (moved) Menu.Moved();
    }

    bool listMoved;

    /// <summary>Gives the small buttons places a finger can hit, in units of the menu, or with 0 the movie's again. True when their
    /// objects stand at new places now; <see cref="CarriersMoved"/> has to follow.</summary>
    public bool SetFinger(double side, double scale = 1)
    {
        if (!Menu.SetFinger(side, scale)) return false;
        foreach (var (part, box) in small)
            if (Menu.HomeOf(part) is var r) (box.x, box.y, box.width, box.height) = (r.X, r.Y, r.W, r.H);
        listMoved = true;
        return true;
    }

    /// <summary>A part of the menu's own object that is no part of the portrait: the entries, their shadows and the open list.</summary>
    public static bool BesideCorner(string name) => name is "m_menus" or "m_deco" or "m_list";

    Carrier CarrierOf(AsDisplayObject o)
    {
        foreach (var c in carriers) if (c.Object == o) return c;
        return null;
    }

    /// <summary>The caption of the entry that this object stands for.</summary>
    public string CaptionOf(AsDisplayObject o) => CarrierOf(o)?.Entry.Caption ?? "";

    /// <summary>The rows in the list of the entry that this object stands for, 0 for an entry without one.</summary>
    public int RowsOf(AsDisplayObject o) => CarrierOf(o)?.Entry.Rows?.Count ?? 0;

    /// <summary>The list's object while the entry of this object has it open.</summary>
    public AsContainer ListOf(AsDisplayObject o) => CarrierOf(o) is { Expanded: true } ? list : null;

    /// <summary>Puts the list of an entry's object so that its middle and its lower edge are there, in units of the menu, and that much larger; null for its own place.</summary>
    public void PlaceList(AsDisplayObject o, (double Middle, double Bottom, double Scale)? at)
    {
        if (CarrierOf(o) is not { } c || c.List == at) return;
        c.List = at;
        listMoved = true;
    }

    (double Left, double Bottom, double Scale)? ListPlace(GameMenuEntry e)
    {
        foreach (var c in carriers)
            if (c.Entry == e) return c.List is var (middle, bottom, scale) ? (middle - GameMenuWindow.ListWidth / 2 * scale, bottom, scale) : LowList(e);
        return null;
    }

    /// <summary>The place over its button of a list that is higher than the stage above it (a server brings rows of its own): as much
    /// smaller as it takes for its first row to be seen. Null for a list with room, which is each of the game's own.</summary>
    (double Left, double Bottom, double Scale)? LowList(GameMenuEntry e)
    {
        if (Entity?.Matrix is not { D: > 0 } m) return null;
        double bottom = e.Y - GameMenuWindow.ListGap, scale = (m.Ty / m.D + bottom) / GameMenuWindow.ListHeight(e.Rows.Count);
        return scale is > 0 and < 1 ? (e.X + GameMenuWindow.ListMiddle * e.Scale - GameMenuWindow.ListWidth / 2 * scale, bottom, scale) : null;
    }

    /// <summary>The movie's answer for a row: its place in the open list, less the way from an entry to its button, and its width. None for a closed list.</summary>
    object RowPlace(object[] a)
    {
        if (a.Length < 2 || Menu.Find(Rt.ToString(a[0])) is not { Rows: { } rows } e || Menu.Open != e) return Rt.Undef;
        string name = Rt.ToString(a[1]);
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].Name == name && Menu.RowBox(e, i) is var r)
                return Host.Obj(("x", r.X - GameMenuWindow.MenusX - GameMenuWindow.ButtonX), ("y", r.Y - GameMenuWindow.MenusY - GameMenuWindow.GroupButtonY), ("width", r.W));
        return Rt.Undef;
    }

    // ---- the mouse

    protected override WindowLook? Finds(double x, double y) =>
        new(Menu.At(x, y).Part is GameMenuPart.None or GameMenuPart.Portrait or GameMenuPart.List ? FingerHit.None : FingerHit.Target, FingerSpot.Plain);

    /// <summary>The sizes the movie names for a tooltip's owner: its marks count too, also while none shows.</summary>
    const double PlainTipWidth = 82, PlainTipHeight = 102.3, RowTipWidth = 213, RowTipHeight = 87.3;

    void OnHover(GameMenuPart part, GameMenuEntry entry)
    {
        if (!NextTooltip(false, 0)) return;
        if (part is GameMenuPart.None or GameMenuPart.Portrait or GameMenuPart.List or GameMenuPart.Quest) return;
        if (entry == null)
        {
            // the small buttons have their own texts in the movie
            var box = Menu.PlaceOf(part);
            TextTooltip(Localize(part switch
            {
                GameMenuPart.Camera => "$s_gamemenu_camera",
                GameMenuPart.Upload => "$s_gamemenu_ugc",
                GameMenuPart.PetInfo => "$s_gamemenu_petinfo",
                _ => Menu.PetAuto ? "$s_gamemenu_petattack_enable" : "$s_gamemenu_petattack_disable",
            }), box.X, box.Y, box.W, box.H, 5);
            return;
        }
        // a row that is off says nothing, an entry that is off says why
        if (part == GameMenuPart.Row && !entry.Enabled) return;
        if (controller.GetTooltip([entry.Name]) is not { } tip) return;   // a group has none: its list opens
        if (part == GameMenuPart.Row)
        {
            var r = Menu.RowBox(entry.Parent, entry.Parent.Rows.IndexOf(entry));
            Tooltip(Host.ToAs(tip), r.X, r.Y, RowTipWidth, RowTipHeight);
        }
        else Tooltip(Host.ToAs(tip), entry.Area.X, entry.Area.Y, PlainTipWidth * entry.Scale, PlainTipHeight * entry.Scale);
    }
}
