using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws <see cref="OpenBoxWindow"/> with the pictures of its movie: what the capsule machine's window and the boxes' share, their
/// buttons, check boxes and words. The machine and the box themselves are <see cref="OpenBoxArt"/>.</summary>
abstract partial class OpenBoxCanvas : RewardCanvas
{
    protected const string Check = "export_checkbox_white";

    protected readonly OpenBoxWindow win;
    protected readonly OpenBoxArt art;
    readonly List<(Part Part, int Button)> checks = new();
    readonly bool[] ticks = new bool[OpenBoxWindow.CloseCards];
    protected DrawLayer words;
    /// <summary>The film's slots come after the window's own.</summary>
    int filmSlots;

    protected OpenBoxCanvas(string movie, OpenBoxWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        this.art = new OpenBoxArt(this, pics, win.Film, () => win.Board);
    }

    protected static RewardHit Button(int which) => new(RewardPart.Button, which);

    // ---- making the parts

    protected void NewFilm(int slotsBefore)
    {
        filmSlots = slotsBefore;
        art.Make(NewLayer(), Vector2.Zero);
        for (int i = 0; art.Slot(i) is { } slot; i++) NewSlot(slot, default(RewardHit));
    }

    protected void NewButtons(string symbol)
    {
        NewButton(symbol, Button(OpenBoxWindow.One), () => Words(OpenBoxTexts.Open(win.Board.Kind, false)));
        NewButton(symbol, Button(OpenBoxWindow.Ten), () => Words(OpenBoxTexts.Open(win.Board.Kind, true)));
    }

    protected void NewCheck(int button) => checks.Add((NewPart(Check, button, DrawCheck), button));

    protected string Words(string key) => assets.Str(key);

    protected static NativePicture TextOf(NativePictures pics, string symbol, string name) => Only(pics, symbol, name);

    // ---- drawing

    protected override RewardHit SlotHit(int shown)
    {
        int film = shown - filmSlots, count = win.Board.Result.Count;
        return film < 0 ? ListHit(shown) : film >= OpenBoxArt.Rows ? new(RewardPart.Slot, film - OpenBoxArt.Rows)
            : film == 0 ? count == 1 ? new(RewardPart.Slot, OpenBoxWindow.Results) : default
            : count > 1 ? new(RewardPart.Slot, OpenBoxWindow.Results + film - OpenBoxArt.Ten) : default;
    }
    protected virtual RewardHit ListHit(int shown) => default;

    protected override (DrawLayer Under, Vector2 At) GlowPlace(int shown)
    {
        int row = shown - filmSlots - OpenBoxArt.Rows;
        return row < 0 ? base.GlowPlace(shown) : (art.Row(row / OpenBoxBoard.CapsuleBag), At(row % OpenBoxBoard.CapsuleBag * OpenBoxWindow.RowStep, 0));
    }

    protected override bool There(RewardHit button) => button.Part != RewardPart.Button || win.Has(button.Index);

    protected override void Fill()
    {
        var d = win.TakeDirty();
        if ((d & RewardDirty.Texts) != 0) { words.Clear(); DrawWords(); art.DrawResult(); }
        if ((d & RewardDirty.Slots) != 0) { DrawOwnSlots(); DrawSlots(); }
        if ((d & (RewardDirty.Texts | RewardDirty.Motion)) != 0) Step();
        if ((d & (RewardDirty.Slots | RewardDirty.Light)) != 0) DrawGlow();
        if ((d & (RewardDirty.Texts | RewardDirty.Buttons)) != 0) { DrawButtons(); DrawChecks(); }
        if ((d & (RewardDirty.Texts | RewardDirty.Slots | RewardDirty.Scroll)) != 0) DrawList();
    }

    protected virtual void Step() => art.Step();
    protected abstract void DrawWords();
    protected virtual void DrawOwnSlots() { }
    protected virtual void DrawList() { }

    void DrawChecks()
    {
        foreach (var (part, button) in checks)
        {
            if (!win.Has(button)) { if (part.State != null) Hide(part); continue; }
            bool on = button == OpenBoxWindow.Skip ? win.Board.Skip : win.Board.Pays == true;
            string state = StateOf(Button(button));
            if (on) state = state switch { "up" => "selected_up", "over" => "selected_over", "down" => "selected_down", _ => "selected_disabled" };
            if (part.State != state) Show(part, state);
        }
    }

    /// <summary>A check box with its words as far as the place for it goes.</summary>
    void DrawCheck(Part p)
    {
        var box = win.BoxOf(Button(p.Index));
        var at = At(box.X, box.Y + 4);
        var pic = pics.Get(Check, p.Frame);
        DrawPicture(p.Layer, pic, at);
        var t = Beside(Field(pic, "textField"), -4, box.Height);
        float room = (float)box.Width - t.Rect.Position.X;
        t = t with { Rect = new Rect2(t.Rect.Position, new Vector2(room, t.Rect.Size.Y)) };
        DrawTextWithin(p.Layer, t, Words(p.Index == OpenBoxWindow.Skip ? OpenBoxTexts.Skip(win.Board.Kind) : OpenBoxTexts.Pays), at, room - 4);
    }
}

/// <summary>The window of the capsule machine (uiitemgachaboxdialog).</summary>
sealed partial class CapsuleCanvas : OpenBoxCanvas
{
    static readonly StringName NodeName = "CapsuleCanvas";
    public const string Movie = OpenBoxArt.CapsuleMovie;
    const string Dialog = "UIItemGachaBoxDialog", Exit = "UIItemGachaBoxDialog_close", Open = "UIItemGachaBoxDialog_openButton", CoinShop = "export_btn_type_c_125",
        Title = "m_title", Period = "m_timeText", Until = Dialog + "/" + Period, Timer = Until + "/m_timerIcon";

    DrawLayer timer;

    public CapsuleCanvas(OpenBoxWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, assets, art, image, missing) => Name = NodeName;

    static NativePicture BackOf(NativePictures pics) => pics.Part(Dialog, "back", static (n, _) => n == null, 0, Transform2D.Identity);

    /// <summary>Names every picture the window draws with a look of the machine, so that they are read ahead off the main thread.</summary>
    public static void Ask(NativePictures pics, int look)
    {
        BackOf(pics);
        TextOf(pics, Dialog, Title);
        TextOf(pics, Until, "m_strPeriod");
        pics.Sweep(Timer);
        foreach (string s in new[] { Exit, Open, CoinShop, Check }) Rests(pics, s);
        AskCommon(pics);
        OpenBoxArt.Ask(pics, OpenBoxKind.Capsule, null, look);
    }

    protected override void Make()
    {
        DrawPicture(NewLayer(), BackOf(pics), Vector2.Zero);
        NewFilm(0);
        words = NewLayer();
        timer = NewLayer();
        pics.Sweep(Timer).Draw(timer);
        NewButtons(Open);
        NewCheck(OpenBoxWindow.Skip);
        NewButton(CoinShop, Button(OpenBoxWindow.Coins), () => Words(OpenBoxTexts.Coins));
        NewButton(Exit, new(RewardPart.Close));
        MakeGlow();
    }

    Vector2 UntilAt => pics.PlaceOf(Dialog, Period) ?? Vector2.Zero;

    protected override void DrawWords()
    {
        DrawRich(words, Field(TextOf(pics, Dialog, Title)), Plain(win.Board.Title), Vector2.Zero, shrinks: true);
        RenderingServer.CanvasItemSetVisible(timer.Id, win.Board.Until.Length > 0);
        if (win.Board.Until.Length == 0) return;
        // the clock and its words stand in the middle of the window together
        var field = Field(TextOf(pics, Until, "m_strPeriod"));
        float room = (float)win.Width - 2 * UntilAt.X, left = field.Rect.Position.X + 2, wide = Math.Min(left + TextWidth(field, win.Board.Until), room);
        var at = new Vector2(((float)win.Width - wide) / 2, UntilAt.Y);
        Put(timer, at + (pics.PlaceOf(Until, "m_timerIcon") ?? Vector2.Zero));
        DrawTextWithin(words, field, win.Board.Until, at, room - left);
    }
}

/// <summary>The windows of the Lullu box and of the pet box (uiitemlulluboxdialog, uiitempetboxdialog).</summary>
sealed partial class LulluCanvas : OpenBoxCanvas
{
    static readonly StringName NodeName = "LulluCanvas";
    const string Lullu = "UIItemLulluBoxDialog", Pet = "UIItemPetBoxDialog", Ground = "m_boxBG", Scroll = Lullu + "_Scroll", Track = Scroll + "/track", ThumbPart = Scroll + "/thumb";
    const int Tiles = OpenBoxWindow.Columns * OpenBoxWindow.MostRows;

    readonly string dialog;
    readonly bool pet;
    readonly PetCards cards;
    readonly int slotCount;
    readonly DrawLayer[] places = new DrawLayer[Tiles];
    DrawLayer back, grounds, track;
    Part thumb;
    double thumbHigh;

    public LulluCanvas(OpenBoxWindowHost host, object owner, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(host.Window.Board.Kind == OpenBoxKind.Pet ? OpenBoxArt.PetMovie : OpenBoxArt.LulluMovie, host, assets, art, image, missing)
    {
        Name = NodeName;
        pet = win.Board.Kind == OpenBoxKind.Pet;
        dialog = pet ? Pet : Lullu;
        slotCount = Tiles;
        if (pet) cards = new PetCards(this, pics, image, owner);
    }

    static (string Exit, string Open) ButtonsOf(bool pet) => pet ? (Pet + "/m_closeButton", Pet + "_openButton") : ("btn_boardClose", Lullu + "_openButton");
    static readonly (int Button, string Symbol)[] links =
        [(OpenBoxWindow.Break, Lullu + "_ItemBreakButton"), (OpenBoxWindow.Styles, "UIItemLulluBoxDalog_styleShopButton"), (OpenBoxWindow.Guide, "UILulluBoxDialogInfoButton")];

    /// <summary>The words of the window by their depth: the pet's have no names.</summary>
    static int DepthOf(bool pet, int text) => (pet ? 5 : 9) + text;
    const int Heading = 0, Explains = 1, Title = 2;
    static (PictureText Field, Vector2 At) TextAt(NativePictures pics, bool pet, int text)
    {
        string dialog = pet ? Pet : Lullu;
        int depth = DepthOf(pet, text);
        return (pics.FieldAt(dialog, depth, 0).Inside, pics.Tracks(dialog).Parts.First(p => p.Depth == depth).Frames[0].Xf.Origin);
    }

    /// <summary>The pictures of a Lullu box's window with the box of a theme.</summary>
    public static void AskLullu(NativePictures pics, string theme)
    {
        Ask(pics, false);
        foreach (var (_, symbol) in links) Rests(pics, symbol);
        Rests(pics, ThumbPart);
        pics.Get(Track);
        OpenBoxArt.Ask(pics, OpenBoxKind.Lullu, theme);
    }

    public static void AskPet(NativePictures pics)
    {
        Ask(pics, true);
        OpenBoxArt.Ask(pics, OpenBoxKind.Pet, null);
        PetCards.Ask(pics);
    }

    static void Ask(NativePictures pics, bool pet)
    {
        var (exit, open) = ButtonsOf(pet);
        pics.Get((pet ? Pet : Lullu) + "/" + Ground);
        for (int i = Heading; i <= Title; i++) TextAt(pics, pet, i);
        foreach (string s in new[] { exit, open, Check }) Rests(pics, s);
        EmptyOf(pics);
        AskCommon(pics);
    }

    protected override void Make()
    {
        back = NewLayer();
        grounds = NewLayer();
        for (int i = 0; i < Tiles; i++) NewSlot(places[i] = NewLayer(), new RewardHit(RewardPart.Slot, i));
        if (!pet)
        {
            track = NewLayer();
            thumb = NewPart(ThumbPart, 0, DrawThumb);
        }
        words = NewLayer();
        var (exit, open) = ButtonsOf(pet);
        NewButtons(open);
        NewCheck(OpenBoxWindow.Skip);
        if (!pet) NewCheck(OpenBoxWindow.Pays);
        NewFilm(slotCount);
        NewButton(exit, new(RewardPart.Close));
        if (!pet) foreach (var (button, symbol) in links) NewButton(symbol, Button(button));
        MakeGlow();
        if (!pet) return;
        cards.Make();
        NewButton(open, Button(OpenBoxWindow.CloseCards), () => Words(OpenBoxTexts.CardsAway));
    }

    protected override RewardHit ListHit(int shown) => shown < win.ShownRows * OpenBoxWindow.Columns
        && FirstShown + shown is var i && i < win.Board.Items.Count ? new(RewardPart.Slot, i) : default;
    int FirstShown => (win.List?.First ?? 0) * OpenBoxWindow.Columns;

    protected override void DrawWords()
    {
        back.Clear();
        DrawPicture(back, pics.Stretch(dialog + "/" + Ground, OpenBoxWindow.BoxWide, (float)win.GroundHigh), At(0, OpenBoxWindow.GroundY));
        void Say(int text, string words, bool shrinks)
        {
            var (field, at) = TextAt(pics, pet, text);
            if (shrinks) DrawRich(this.words, field, Plain(words), at, shrinks: true);
            else DrawTextWithin(this.words, field, words, at, field.Rect.Size.X - 4);
        }
        Say(Heading, win.Board.Heading, false);
        Say(Explains, win.Board.Explains, false);
        Say(Title, win.Board.Title, true);
        cards?.Show(win.Board.Cards);
    }

    protected override void DrawOwnSlots()
    {
        grounds.Clear();
        for (int i = 0; i < Tiles; i++)
        {
            if (ListHit(i) is not { Part: RewardPart.Slot } hit) continue;
            var at = At(win.BoxOf(hit));
            Put(places[i], at);
            DrawPicture(grounds, EmptyOf(pics), at);
        }
    }

    protected override void DrawList()
    {
        if (pet) return;
        var list = win.List;
        RenderingServer.CanvasItemSetVisible(track.Id, list != null);
        if (list == null) { Hide(thumb); return; }
        track.Clear();
        DrawPicture(track, pics.Stretch(Track, 10, (float)win.ItemsHigh), At(list.X, OpenBoxWindow.ItemsY));
        Put(thumb.Layer, At(list.X + 2, list.ThumbY));
        if (list.Last == 0) { Hide(thumb); return; }
        string state = list.Dragging ? "down" : StateOf(new(RewardPart.Thumb));
        if (thumb.State != state || thumbHigh != list.ThumbHeight) { thumbHigh = list.ThumbHeight; Show(thumb, state); }
    }

    void DrawThumb(Part p) => DrawPicture(p.Layer, pics.Get(ThumbPart, p.Frame, Transform2D.Identity.Scaled(new Vector2(1, (float)(win.List.ThumbHeight / 16)))), Vector2.Zero);

    protected override void Step()
    {
        base.Step();
        cards?.Step(win.Film.Since);
    }
}
