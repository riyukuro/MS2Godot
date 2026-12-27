using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The game menu drawn natively: the picture of <see cref="GameMenuHost"/>'s menu (<see cref="NativeWindowCanvas"/>). The
/// lights that turn on their own (an epic quest's, the quest button's under the mouse) are the renderer's flip books: a menu at rest
/// draws nothing again.</summary>
public sealed partial class GameMenuCanvas : NativeWindowCanvas
{
    public const string Movie = "uigamemenudialog";

    const string Root = "UIGameMenuDialog", Plain = Root + "_dropdown_menu", Group = Root + "_dropdown_group", List = Root + "_list", Row = Root + "_renderer",
        Tag = Root + "_eventTag", QuestButton = Root + "_btn_quest", QuestGlow = QuestButton + "/effect", QuestLight = QuestButton + "/@8,10",
        Counter = "gamemenu_textfield";
    public const string Ring = "red_circle";
    const string Up = "m_notifyUp", CountMark = "m_notifyCount", Circle = "m_notifyRedCircle", New = "m_notifyNew", Face = "m_layerBtn", Shine = "m_layerEffect",
        Icon = "m_icon", Split = "m_splitLine", Text = "textField";
    /// <summary>The pictures of the entries lie in the shared library, by the entry's name.</summary>
    const string Faces = "export_common_menu_";
    /// <summary>The list comes up in front of every entry, its own button too.</summary>
    const int ListOrder = 1000;
    /// <summary>Where the loader's portrait lies (UIGameMenuDialog's m_renderTarget).</summary>
    static readonly Rect2 PortraitAt = new(42, 69, 92, 106);
    /// <summary>Where the quest button has the light it shows under the mouse (its frame 10, depth 8; both versions).</summary>
    static readonly Vector2 LightAt = new(34, 22);
    /// <summary>The length of a caption's line; the counter's ground: its height and how much wider than its number it is; the event tag's
    /// ground: how much wider than its text, and how much higher each line makes it (measured from the movie's own objects).</summary>
    const float CaptionLine = 52, CounterHeight = 15, CounterAround = 9, PopupAround = 14, PopupLine = 17;
    /// <summary>What a text field keeps free at each side.</summary>
    const float Rim = 2;

    static readonly StringName NodeName = "GameMenuCanvas";

    /// <summary>The buttons round the portrait, from the back to the front.</summary>
    static readonly (GameMenuPart Part, string Symbol)[] Buttons =
    [
        (GameMenuPart.Upload, Root + "_upload"), (GameMenuPart.Camera, Root + "_camera"), (GameMenuPart.PetInfo, Root + "_petinfo"),
        (GameMenuPart.PetAttack, Root + "_petattack"), (GameMenuPart.Quest, QuestButton),
    ];

    /// <summary>What an entry was drawn from: only one that changed is drawn again.</summary>
    readonly record struct EntryKey(GameMenuEntry Entry, string State, string Face, string Caption, float Size, int Count, bool New, bool Circle, bool Up, string Popup);

    /// <summary>An entry's items: the root holds its place in the menu.</summary>
    sealed class Look
    {
        public DrawLayer Root, Marks, Caption;
        public IconLook Icon, Shine;
        public Part Button;
        public GameMenuEntry Entry;
        public EntryKey Key;
        public string Caption0;
        public float Size0;
        public bool Off;
    }

    /// <summary>An entry's picture, which may move on its own: drawn when it is another one, else only its place changes.</summary>
    sealed class IconLook
    {
        public DrawLayer Place, Plain, Added;
        public string Face;
    }

    sealed class RowLook
    {
        public DrawLayer Root, Marks;
        public IconLook Icon;
        public Part Part;
        public GameMenuEntry Entry;
    }

    readonly GameMenuWindow menu;
    readonly Func<Texture2D> portrait;
    readonly List<Look> looks = new();
    readonly List<RowLook> rows = new();
    readonly Part[] buttons = new Part[Buttons.Length];
    DrawLayer deco, corner, under, face, over, glow, glowAdd, light, menus, list, listGround;
    PictureText tag, counter, popup;
    GameMenuEntry open;
    bool late, epic, lit;
    double looked;

    public GameMenuCanvas(GameMenuHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Func<Texture2D> portrait, Action<string> missing)
        : base(Movie, host, host.Menu, assets, art, image, missing)
    {
        Name = NodeName;
        (menu, this.portrait) = (host.Menu, portrait);
    }

    // ---- the pictures

    static NativePicture Under(NativePictures p) => p.Part(Root, "under", static (_, _) => true, 0, Transform2D.Identity, from: 5, to: 5);
    static NativePicture Over(NativePictures p) => p.Part(Root, "over", static (_, _) => true, 0, Transform2D.Identity, from: 10, to: 10);
    static NativePicture GroupGround(NativePictures p, int frame) => p.Part(Group, "ground", static (_, _) => true, frame, Transform2D.Identity, from: 1, to: 2);
    /// <summary>A row's ground, its light and the line under it, which the last row does without.</summary>
    static NativePicture RowGround(NativePictures p, int frame, bool line) => line
        ? p.Part(Row, "ground+", static (_, _) => true, frame, Transform2D.Identity, to: 5)
        : p.Part(Row, "ground", static (n, _) => n != Split, frame, Transform2D.Identity, to: 5);
    /// <summary>The movie puts a row's text this much higher than its field stands in the library.</summary>
    static readonly Vector2 RowTextAt = new(0, -2);
    static NativePicture RowText(NativePictures p, int frame) => p.Part(Row, Text, static (n, _) => n == Text, frame, Transform2D.Identity);
    static NativePicture Mark(NativePictures p, string symbol, string mark, int frame) => p.Part(symbol, mark, (n, _) => n == mark, frame, Transform2D.Identity);
    /// <summary>The quest button without the lights that move on their own.</summary>
    static NativePicture QuestFace(NativePictures p, int frame) => p.Part(QuestButton, "face", static (_, _) => true, frame, Transform2D.Identity, from: 2, to: 7);
    static NativePicture QuestDown(NativePictures p, int frame) => p.Part(QuestButton, "down", static (_, _) => true, frame, Transform2D.Identity, from: 9);

    /// <summary>What the menu shows, flattened on the worker that prepares the art.</summary>
    public static void Ask(NativePictures p)
    {
        Only(p, Root, "m_deco");
        Under(p);
        Over(p);
        foreach (var def in GameMenuTable.Defs) if (p.Has(Faces + def.Name)) p.Film(Faces + def.Name);
        foreach (var (part, symbol) in Buttons)
            if (part == GameMenuPart.Quest) Rests(p, symbol, f => { QuestFace(p, f); QuestDown(p, f); });
            else Rests(p, symbol);
        p.Sweep(QuestGlow);
        p.Sweep(QuestLight);
        Only(p, Root + "_menu", "tag");
        Rests(p, Group, f => GroupGround(p, f));
        foreach (string symbol in (ReadOnlySpan<string>)[Plain, Group, Row])
        {
            foreach (string mark in (ReadOnlySpan<string>)[Up, New, Circle]) if (mark != Circle || p.Has(Ring)) Mark(p, symbol, mark, 0);
        }
        Mark(p, Row, New, 20);
        Mark(p, Row, Up, 20);
        p.Get(Counter);
        p.Get(Tag);
        // the light comes and goes in steps
        for (int f = p.State(Row, "over").First, end = p.State(Row, "down").End; f <= end; f++) AskRow(p, f);
        Rests(p, Row, f => AskRow(p, f));
    }

    static void AskRow(NativePictures p, int frame)
    {
        RowGround(p, frame, false);
        RowGround(p, frame, true);
        RowText(p, frame);
    }

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail("no text field " + name);
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    readonly DrawLayer[] places = new DrawLayer[Buttons.Length];
    readonly Transform2D?[] placed = new Transform2D?[Buttons.Length];
    (double, double) faces = (0, 1);

    // ---- layers, from the back to the front

    protected override void Make()
    {
        deco = NewLayer();
        corner = NewLayer();
        under = NewLayer(corner);
        face = NewLayer(corner);
        over = NewLayer(corner);
        for (int i = 0; i < Buttons.Length; i++)
        {
            var (part, symbol) = Buttons[i];
            var place = NewLayer(corner);
            places[i] = place;
            Put(place, placed[i] = pics.TransformOf(Root, part switch
            {
                GameMenuPart.Upload => "m_directory", GameMenuPart.Camera => "m_camera", GameMenuPart.PetInfo => "m_petInfo", GameMenuPart.PetAttack => "m_petAttack", _ => "m_quest",
            }));
            if (part == GameMenuPart.Quest)
            {
                glow = NewLayer(place);
                glowAdd = NewLayer(place, additive: true);
                foreach (var l in (ReadOnlySpan<DrawLayer>)[glow, glowAdd]) Put(l, pics.TransformOf(QuestButton, "effect"));
                buttons[i] = NewPart(symbol, i, DrawQuest, NewLayer(place));
                light = NewLayer(place);
            }
            else buttons[i] = NewPart(symbol, i, DrawButton, NewLayer(place));
        }
        menus = NewLayer();
        list = NewLayer(menus);
        listGround = NewLayer(list);
        Order(list, ListOrder);

        tag = Named(Only(pics, Root + "_menu", "tag"), "tag");
        counter = Named(pics.Get(Counter), "m_textField");
        popup = Named(pics.Get(Tag), Text);
        DrawPicture(deco, Only(pics, Root, "m_deco"), -DecoAt);
        DrawPicture(under, Under(pics), Vector2.Zero);
        DrawPicture(over, Over(pics), Vector2.Zero);
        DrawFace();
    }

    static readonly Vector2 DecoAt = new((float)GameMenuWindow.GroundX, (float)GameMenuWindow.GroundY);

    static void Order(DrawLayer l, int n) => RenderingServer.CanvasItemSetDrawIndex(l.Id, n);

    // ---- the character's picture

    /// <summary>The portrait inside the round of the movie's mask. It is there once the character has been drawn.</summary>
    void DrawFace()
    {
        face.Clear();
        var picture = portrait?.Invoke();
        late = picture == null;
        if (late) { Wake(); return; }
        face.Pages.Add(picture);
        if (pics.MaskOf(Root) is not { Length: > 2 } outline) { RenderingServer.CanvasItemAddTextureRect(face.Id, PortraitAt, picture.GetRid()); return; }
        RenderingServer.CanvasItemAddPolygon(face.Id, outline, new[] { Colors.White }, Array.ConvertAll(outline, static p => (p - PortraitAt.Position) / PortraitAt.Size), picture.GetRid());
    }

    /// <summary>It looks for the character's picture twice a second until there is one.</summary>
    protected override bool Moves => late;
    protected override void Move(double delta)
    {
        if (!late || (looked += delta) < 0.5) return;
        looked = 0;
        DrawFace();
    }

    // ---- what is shown

    public override void TextChanged()
    {
        foreach (var look in looks) (look.Key, look.Caption0) = (default, null);
        base.TextChanged();
    }

    protected override void Fill()
    {
        if (!menu.TakeDirty()) { PutList(); return; }
        var ground = menu.Ground;
        Put(deco, ground.Shown ? (new Transform2D(new Vector2((float)ground.ScaleX, 0), new Vector2(0, (float)ground.ScaleY), new Vector2((float)ground.X, (float)ground.Y)), 1f)
            : null as (Transform2D, float)?);
        var (x, y) = menu.CornerShift;
        Put(corner, new Transform2D(0, new Vector2((float)x, (float)y)));
        if (faces != (menu.Finger, menu.FingerScale))
        {
            faces = (menu.Finger, menu.FingerScale);
            for (int i = 0; i < places.Length; i++)
            {
                var (size, left, top) = menu.FaceOf(Buttons[i].Part);
                Put(places[i], new Transform2D(0, Vector2.One * (float)size, 0, new Vector2((float)left, (float)top)) * placed[i]);
            }
        }
        FillButtons();
        FillEntries();
        FillList();
    }

    void FillButtons()
    {
        for (int i = 0; i < buttons.Length; i++)
        {
            var part = Buttons[i].Part;
            bool shown = part switch { GameMenuPart.PetInfo => menu.HasPet, GameMenuPart.PetAttack => menu.HasPetAttack, GameMenuPart.Quest => menu.HasQuest, _ => true };
            if (!shown) { Hide(buttons[i]); continue; }
            string state = menu.StateOf(part);
            if (buttons[i].State != state) Show(buttons[i], state);
        }
        bool turns = menu.HasQuest && menu.Epic, shines = menu.HasQuest && menu.StateOf(GameMenuPart.Quest) == "over";
        if (turns != epic)
        {
            glow.Clear();
            glowAdd.Clear();
            if (epic = turns)
            {
                var sweep = pics.Sweep(QuestGlow);
                sweep.Draw(glow, add: false);
                sweep.Draw(glowAdd, add: true);
            }
        }
        if (shines != lit)
        {
            light.Clear();
            if (lit = shines) pics.Sweep(QuestLight).Draw(light, LightAt);
        }
    }

    void DrawButton(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);
    void DrawQuest(Part p)
    {
        DrawPicture(p.Layer, QuestFace(pics, p.Frame), Vector2.Zero);
        DrawPicture(p.Layer, QuestDown(pics, p.Frame), Vector2.Zero);
    }

    // ---- the entries

    void FillEntries()
    {
        var entries = menu.Entries;
        while (looks.Count < entries.Count)
        {
            var root = NewLayer(menus);
            var look = new Look { Root = root, Button = NewPart(Plain, looks.Count, DrawEntry, NewLayer(root)), Icon = NewIcon(root), Shine = NewIcon(root, true) };
            look.Marks = NewLayer(root);
            look.Caption = NewLayer(root);
            looks.Add(look);
        }
        captionSize = CaptionSize(entries);
        for (int i = 0; i < looks.Count; i++)
        {
            var look = looks[i];
            if (i >= entries.Count)
            {
                if (look.Entry == null) continue;
                (look.Entry, look.Key, look.Caption0) = (null, default, null);
                Hide(look.Button);
                ShowIcon(look.Icon, null);
                ShowIcon(look.Shine, null);
                look.Marks.Clear();
                look.Caption.Clear();
                continue;
            }
            var e = entries[i];
            Put(look.Root, new Transform2D(0, Vector2.One * (float)e.Scale, 0, new Vector2((float)e.X, (float)e.Y)));
            Order(look.Root, entries.Count - i);
            var key = new EntryKey(e, menu.StateOf(e), e.Face, e.Caption, captionSize, e.ShowsCount ? e.Count : 0, e.ShowsNew, e.Circle, e.Up, e.Popup);
            if (key == look.Key) continue;
            look.Key = key;
            if (look.Entry != e)
            {
                look.Entry = e;
                Hide(look.Button);
                look.Button.Symbol = e.Rows != null ? Group : Plain;
            }
            ShowIcon(look.Icon, e.Face);
            ShowIcon(look.Shine, e.Rows == null ? e.Face : null);
            Show(look.Button, key.State);
            look.Marks.Clear();
            DrawMarks(look.Marks, look.Button.Symbol, e, 0, ButtonOf(e));
            if (look.Caption0 == e.Caption && look.Size0 == captionSize) continue;
            (look.Caption0, look.Size0) = (e.Caption, captionSize);
            look.Caption.Clear();
            DrawCaption(look.Caption, e.Caption);
        }
    }

    static Vector2 ButtonOf(GameMenuEntry e) => new((float)GameMenuWindow.ButtonX, (float)(e.Rows != null ? GameMenuWindow.GroupButtonY : GameMenuWindow.PlainButtonY));

    /// <summary>A plain entry's picture grows under the mouse and lights up, the same picture added to itself; a group's ground does.</summary>
    void DrawEntry(Part p)
    {
        var look = looks[p.Index];
        var at = ButtonOf(look.Entry);
        // a plain entry's picture loses its colours while it is off, a group's keeps them
        bool off = look.Entry.Rows == null && p.State == "disabled";
        if (off != look.Off)
        {
            look.Off = off;
            SetGray(look.Icon.Plain, off);
        }
        if (look.Entry.Rows != null) DrawPicture(p.Layer, GroupGround(pics, p.Frame), at);
        else Put(look.Shine.Place, Moved(pics.PlaceAt(Plain, Shine, p.Frame), at));
        Put(look.Icon.Place, Moved(pics.PlaceAt(p.Symbol, Face, p.Frame), at));
    }

    /// <summary>With <paramref name="added"/> the whole picture is added to what lies under it.</summary>
    IconLook NewIcon(DrawLayer under, bool added = false)
    {
        var place = NewLayer(under);
        return new IconLook { Place = place, Plain = NewLayer(place, additive: added), Added = NewLayer(place, additive: true) };
    }

    /// <summary>The picture of an entry's name; nothing for one the library has none of, as in the movie.</summary>
    void ShowIcon(IconLook icon, string face)
    {
        if (icon.Face == face) return;
        icon.Face = face;
        icon.Plain.Clear();
        icon.Added.Clear();
        if (face == null || !pics.Has(Faces + face)) return;
        var film = pics.Film(Faces + face);
        film.Draw(icon.Plain);
        if (film.Adds) film.Draw(icon.Added, add: true);
    }

    static (Transform2D, float)? Moved((Transform2D At, float Alpha)? place, Vector2 by) => place is { } p ? (p.At.Translated(by), p.Alpha) : null;

    // ---- the captions, all at one size

    /// <summary>The tag's size is settled for all captions together (<see cref="CaptionSize"/>).</summary>
    protected override PaintStyle StyleOf(PictureText t) => t.Name switch
    {
        "tag" => t.Style,
        Text => LargeText ? t.Style.Sized(t.Style.Grown * RowGrown) : t.Style,
        _ => base.StyleOf(t),
    };

    /// <summary>How much larger the open list's rows are written at the text size the player chose. The common rule
    /// (<see cref="TextSizePolicy.ComputeScale"/>) leaves a small field of several lines as it is; a row has room to spare.</summary>
    public float RowGrown { get; private set; } = 1;
    int rowPercent;

    /// <summary>The largest size, up to the player's, at which every row has room for all its lines and breaks no word:
    /// a list has one size.</summary>
    void SizeRows()
    {
        rowPercent = TextPercent;
        RowGrown = 1;
        if (!LargeText || open == null) return;
        var t = Named(RowText(pics, 0), Text);
        t = t with { Style = t.Style.Wrapped() };
        var room = t.Rect.Size / t.Scale - new Vector2(4, 3);
        bool Fits(string caption)
        {
            foreach (var word in WordWrapRules.Unbreakable(caption))
                if (TextWidth(t, word) > room.X) return false;
            return BlockOf(t, Unmarked(caption)).Height <= room.Y;
        }
        for (int percent = TextPercent; percent > 100; percent -= 5)
        {
            RowGrown = percent / 100f;
            bool all = true;
            foreach (var row in open.Rows) if (!Fits(row.Caption ?? "")) { all = false; break; }
            if (all) return;
        }
        RowGrown = 1;
    }

    /// <summary>The largest size, as a part of the field's own, at which every word of every caption fits its line.</summary>
    float CaptionSize(IReadOnlyList<GameMenuEntry> entries)
    {
        float own = tag.Style.Size, size = own * base.StyleOf(tag).Grown / tag.Style.Grown;
        foreach (var e in entries)
            size = FittingSize(e.Caption, size, GameMenuCaptions.Least);
        return size / own;
    }

    float captionSize = 1;

    float FittingSize(string caption, float size, double least) =>
        (float)GameMenuCaptions.Fit(caption ?? "", size, CaptionLine, (s, word) => TextWidth(tag with { Style = tag.Style.Sized((float)s / tag.Style.Size) }, word), least);

    /// <summary>A caption as it is drawn. It has the size of all captions; one with a word too long for that is smaller alone, so
    /// that no word is broken ("Himmelsfestung").</summary>
    public RichText CaptionBlock(string caption) => BlockOf(CaptionText(caption), Unmarked(caption));

    PictureText CaptionText(string caption)
    {
        float own = tag.Style.Size;
        var t = tag with { Style = tag.Style.Sized(FittingSize(caption, captionSize * own, GameMenuCaptions.LeastAlone) / own) };
        return GameMenuCaptions.OneWord(caption) ? t : t with { Style = t.Style.Wrapped() };
    }

    /// <summary>The caption stands on the foot of its field.</summary>
    void DrawCaption(DrawLayer l, string caption)
    {
        if (string.IsNullOrEmpty(caption)) return;
        var t = CaptionText(caption);
        var block = BlockOf(t, Unmarked(caption));
        DrawBlock(l, t, block, new Vector2(0, t.Rect.Size.Y - 2 * Rim - block.Height));
    }

    // ---- the marks

    void DrawMarks(DrawLayer l, string symbol, GameMenuEntry e, int frame, Vector2 at)
    {
        if (e.Up) DrawPicture(l, Mark(pics, symbol, Up, frame), at);
        if (e.ShowsCount) DrawCount(l, e.Count, at + (pics.TransformAt(symbol, CountMark, frame)?.Origin ?? Vector2.Zero));
        if (e.Circle) DrawPicture(l, Mark(pics, symbol, Circle, frame), at);
        if (e.ShowsNew) DrawPicture(l, Mark(pics, symbol, New, frame), at);
        if (!string.IsNullOrEmpty(e.Popup)) DrawPopup(l, e.Popup, at + (pics.TransformAt(symbol, symbol == Row ? "m_event" : "m_eventPopup", frame)?.Origin ?? Vector2.Zero), symbol == Row);
    }

    /// <summary>The counter's ground is as wide as its number.</summary>
    void DrawCount(DrawLayer l, int count, Vector2 at)
    {
        string number = count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float wide = MathF.Ceiling(TextWidth(counter, number)) + CounterAround;
        DrawPicture(l, pics.Fitted(Counter, "bg", 0, new Vector2(wide, CounterHeight)), at);
        DrawText(l, counter with { Rect = new Rect2(1, 0, wide - 2, counter.Rect.Size.Y) }, number, at, whole: true);
    }

    /// <summary>The event's tag is as large as its text. At a button it stands on its foot and grows upwards; at a row
    /// (<paramref name="beside"/>) its middle stays.</summary>
    /// <remarks>The movie's field has the height of two lines, so a third is cut off there; here all lines show.</remarks>
    void DrawPopup(DrawLayer l, string words, Vector2 at, bool beside)
    {
        var t = popup with { Style = popup.Style.Wrapped() };
        var block = BlockOf(t, Unmarked(words));
        float wide = MathF.Max(block.Width, 1) + PopupAround, high = MathF.Max(PopupLine * block.Count + 9, block.Height + 7);
        if (beside) at = at with { Y = high / 2 };
        DrawPicture(l, pics.Fitted(Tag, "bg", 0, new Vector2(wide, high)), at + new Vector2(t.Rect.GetCenter().X - wide / 2, -high));
        DrawBlock(l, t, block, at + new Vector2(0, t.Rect.Size.Y - 2 * Rim - block.Height));
    }

    // ---- the open list

    void FillList()
    {
        bool fresh = menu.Open != open;
        if (fresh)
        {
            open = menu.Open;
            foreach (var r in rows)
            {
                r.Entry = null;
                Hide(r.Part);
                r.Marks.Clear();
                ShowIcon(r.Icon, null);
            }
            listGround.Clear();
            if (open != null) DrawPicture(listGround, pics.Fitted(List, "bg", 0, new Vector2((float)GameMenuWindow.ListWidth, (float)GameMenuWindow.ListHeight(open.Rows.Count))), Vector2.Zero);
        }
        PutList();
        if (open == null) return;
        if (fresh || rowPercent != TextPercent) SizeRows();
        while (rows.Count < open.Rows.Count)
        {
            var root = NewLayer(list);
            // a row's tag reaches over the row above it
            Order(root, 1000 - rows.Count);
            rows.Add(new RowLook { Root = root, Part = NewPart(Row, rows.Count, DrawRow, NewLayer(root)), Icon = NewIcon(root), Marks = NewLayer(root) });
        }
        int count = open.Rows.Count;
        for (int i = 0; i < count; i++)
        {
            var r = rows[i];
            r.Entry = open.Rows[i];
            Put(r.Root, new Transform2D(0, new Vector2((float)GameMenuWindow.ListLeft, (float)(GameMenuWindow.ListRim + GameMenuWindow.ListRow * (count - 1 - i)))));
            ShowIcon(r.Icon, r.Entry.Face);
            Show(r.Part, menu.StateOf(r.Entry));
        }
    }

    /// <summary>It comes up in front of its button.</summary>
    void PutList()
    {
        if (menu.Open == null) { Put(list, null as (Transform2D, float)?); return; }
        var (box, scale) = menu.ListBox(menu.Open);
        var (below, alpha) = menu.ListMotion;
        Put(list, (new Transform2D(0, Vector2.One * (float)scale, 0, new Vector2((float)box.X, (float)(box.Y + below * scale))), (float)alpha));
    }

    void DrawRow(Part p)
    {
        var r = rows[p.Index];
        r.Marks.Clear();
        var e = r.Entry;
        if (e == null) return;
        // the lowest row closes the list
        DrawPicture(p.Layer, RowGround(pics, p.Frame, p.Index == 0), Vector2.Zero);
        Put(r.Icon.Place, pics.PlaceAt(Row, Icon, p.Frame));
        DrawAllLines(p.Layer, Named(RowText(pics, p.Frame), Text), e.Caption, RowTextAt, centred: true);
        DrawMarks(r.Marks, Row, e, p.Frame, Vector2.Zero);
    }
}
