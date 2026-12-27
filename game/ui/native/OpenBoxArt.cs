using System;
using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// What moves in the windows of the boxes that open before the player's eyes: the capsule machine or the box, the strip what came out
/// comes in on, and the fireworks of a rare item. The clips are the movies' own, stepped by the dialog's <see cref="OpenBoxFilm"/>; the
/// desktop's window and the phone's page both show it. What never ends in them (balls, lights) is played by the renderer.
/// </summary>
sealed class OpenBoxArt : IUpgradeFilm
{
    public const string CapsuleMovie = "uiitemgachaboxdialog", LulluMovie = "uiitemlulluboxdialog", PetMovie = "uiitempetboxdialog";
    const string Machine = "UIItemGachaBoxDialog_machine", Group = "UIItemLulluBoxDialog/m_itemBoxGroup", Pet = "UIItemPetBoxDialog",
        Bag = "m_previewItemBag", Strip = "m_resultItem", OneItem = "m_singleItem", OneOfTen = "m_multi1", Name = "m_itemName/textField", Special = "m_uncommonEffect", Slots = "m_itemSlot";

    /// <summary>The slots, in the order <see cref="Slot"/> counts them: one item alone, ten of them, and the machine's rows.</summary>
    public const int Ten = 1, Rows = 1 + OpenBoxBoard.MostResults, RowCount = 3;
    const int Items = 1 + OpenBoxBoard.MostResults;

    readonly NativeWindowCanvas canvas;
    readonly NativePictures pics;
    readonly OpenBoxFilm film;
    readonly Func<OpenBoxBoard> board;
    readonly OpenBoxKind kind;

    NoticeFilm body, strip, fires;
    DrawLayer stripLayer, firesLayer;
    readonly NoticeFilm[] items = new NoticeFilm[Items];
    readonly DrawLayer[] itemLayers = new DrawLayer[Items], slots, rows = new DrawLayer[RowCount];
    readonly bool?[] shown = new bool?[Items + RowCount + 2];
    int lit = int.MinValue;

    public OpenBoxArt(NativeWindowCanvas canvas, NativePictures pics, OpenBoxFilm film, Func<OpenBoxBoard> board)
    {
        (this.canvas, this.pics, this.film, this.board, kind) = (canvas, pics, film, board, board().Kind);
        slots = new DrawLayer[SlotsOf(kind)];
    }

    /// <summary>How many slots the film of a kind has.</summary>
    public static int SlotsOf(OpenBoxKind kind) => kind == OpenBoxKind.Capsule ? Rows + RowCount * OpenBoxBoard.CapsuleBag : Rows;

    /// <summary>What stands in a slot, null for nothing.</summary>
    public static string BindingOf(OpenBoxBoard b, int slot) => slot switch
    {
        0 => b.Result.Count == 1 ? b.Result[0].Slot : null,
        < Rows => b.Result.Count > 1 && slot <= b.Result.Count ? b.Result[slot - Ten].Slot : null,
        _ => b.Kind == OpenBoxKind.Capsule && slot - Rows < b.Items.Count ? b.Items[slot - Rows] : null,
    };

    public DrawLayer Slot(int index) => index < slots.Length ? slots[index] : null;
    /// <summary>The layer of a row of the machine's items, which its slots go by in.</summary>
    public DrawLayer Row(int row) => rows[row];

    // ---- the clips

    /// <summary>The looks of a machine are its emblem and its balls.</summary>
    static readonly NoticeFilm.Rules[] machines = [.. Enumerable.Range(1, 4).Select(static look => new NoticeFilm.Rules
    {
        Cuts = true,
        Free = true, Loops = ["", "m_top", "m_top/m_balls", "m_top/m_emblem", "m_top/m_emblem/emblem"],
        Holes = [Bag, "m_resultEffect", Strip],
        Without = [Bag + "Fast"],
        Looks = [FormattableString.Invariant($"emblem_0{look}"), "bottom_01"],
    })];
    static readonly NoticeFilm.Rules box = new() { Free = true, Loops = [""], Holes = ["m_fireworkEffect"] },
        lights = new() { Free = true, Loops = [Special], Moved = [Special], Holes = [Slots] },
        ground = new() { Holes = [OneItem, .. Enumerable.Range(1, OpenBoxBoard.MostResults).Select(static i => FormattableString.Invariant($"m_multi{i}"))] };

    /// <summary>The look a machine of the table shows: one the movie does not have shows the nearest.</summary>
    public static int LookOf(int look) => Math.Clamp(look, 1, machines.Length);
    static NoticeFilm.Rules MachineOf(int look) => machines[LookOf(look) - 1];
    static string StripOf(OpenBoxKind kind) => kind switch { OpenBoxKind.Capsule => Machine, OpenBoxKind.Lullu => "UIItemLulluBoxDialog", _ => Pet } + "/" + Strip;

    /// <summary>The box of a theme with its place on the window; a theme the movie has no box for shows the first.</summary>
    static (string Symbol, Transform2D At) BoxOf(NativePictures pics, OpenBoxKind kind, string theme)
    {
        if (kind == OpenBoxKind.Pet) return (Pet + "/m_itemBox", pics.TransformOf(Pet, "m_itemBox") ?? Transform2D.Identity);
        int frame = pics.FrameOf(Group, theme);
        var part = pics.Tracks(Group).Parts.First(p => p.First <= frame && frame < p.Frames.Length && p.Frames[frame].Mul.A > 0);
        return (FormattableString.Invariant($"{Group}/@{part.Depth},{part.First}"), part.Frames[frame].Xf);
    }

    /// <summary>Asks for the pictures of all a box of this kind and theme shows, or the machine with one of its looks.</summary>
    public static void Ask(NativePictures pics, OpenBoxKind kind, string theme, int look = 1)
    {
        string body = kind == OpenBoxKind.Capsule ? Machine : BoxOf(pics, kind, theme).Symbol;
        NoticeFilm.Ask(pics, body, kind == OpenBoxKind.Capsule ? MachineOf(look) : box);
        NoticeFilm.Ask(pics, FiresOf(kind, body));
        string strip = StripOf(kind);
        NoticeFilm.Ask(pics, strip, ground);
        NoticeFilm.Ask(pics, $"{strip}/{OneItem}", lights);
        NoticeFilm.Ask(pics, $"{strip}/{OneOfTen}", lights);
        Empty(pics);
    }

    static string FiresOf(OpenBoxKind kind, string body) => body + (kind == OpenBoxKind.Capsule ? "/m_resultEffect" : "/m_fireworkEffect");
    static NativePicture Empty(NativePictures pics) => NativeWindowCanvas.Only(pics, "export_slot", "m_defaultSlotBg");

    public void Make(DrawLayer inside, Vector2 at)
    {
        var b = board();
        DrawLayer At(DrawLayer under, Transform2D place)
        {
            var l = canvas.NewLayer(under);
            RenderingServer.CanvasItemSetTransform(l.Id, place);
            return l;
        }
        var root = At(inside, new Transform2D(0, at));
        string strip = StripOf(kind), symbol = Machine;
        var place = new Transform2D(0, new Vector2((float)OpenBoxWindow.MachineX, (float)OpenBoxWindow.MachineY));
        if (kind != OpenBoxKind.Capsule) (symbol, place) = BoxOf(pics, kind, b.Theme);
        body = new NoticeFilm(canvas, pics, At(root, place), symbol, kind == OpenBoxKind.Capsule ? MachineOf(b.Look) : box);
        firesLayer = canvas.NewLayer(body.Hole(kind == OpenBoxKind.Capsule ? "m_resultEffect" : "m_fireworkEffect"));
        fires = new NoticeFilm(canvas, pics, firesLayer, FiresOf(kind, symbol));
        if (kind == OpenBoxKind.Capsule) MakeRows(body.Hole(Bag));
        stripLayer = kind == OpenBoxKind.Capsule ? canvas.NewLayer(body.Hole(Strip)) : At(root, new Transform2D(0, new Vector2((float)OpenBoxWindow.BoxResultX, (float)OpenBoxWindow.BoxResultY)));
        MakeStrip(strip);
        DrawResult();
        Step();
    }

    void MakeStrip(string symbol)
    {
        strip = new NoticeFilm(canvas, pics, stripLayer, symbol, ground);
        for (int i = 0; i < Items; i++)
        {
            itemLayers[i] = canvas.NewLayer(strip.Hole(i == 0 ? OneItem : FormattableString.Invariant($"m_multi{i}")));
            items[i] = new NoticeFilm(canvas, pics, itemLayers[i], $"{symbol}/{(i == 0 ? OneItem : OneOfTen)}", lights);
            slots[i] = NewSlot(items[i].Hole(Slots), Vector2.Zero);
        }
    }

    void MakeRows(DrawLayer inside)
    {
        for (int row = 0; row < RowCount; row++)
        {
            rows[row] = canvas.NewLayer(inside);
            for (int i = 0; i < OpenBoxBoard.CapsuleBag; i++) slots[Rows + row * OpenBoxBoard.CapsuleBag + i] = NewSlot(rows[row], new Vector2((float)(i * OpenBoxWindow.RowStep), 0));
        }
    }

    /// <summary>The empty slot is drawn on what is under the slot's own layer, which each item clears.</summary>
    DrawLayer NewSlot(DrawLayer under, Vector2 at)
    {
        NativeWindowCanvas.DrawPicture(under, Empty(pics), at);
        var l = canvas.NewLayer(under);
        RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, at));
        return l;
    }

    // ---- what it shows

    public void DrawResult()
    {
        var b = board();
        for (int i = 0; i < Items; i++)
        {
            int at = i == 0 ? 0 : i - Ten;
            bool there = at < b.Result.Count && b.Result.Count == 1 == (i == 0);
            if (items[i].Hole(Special) is { } light) RenderingServer.CanvasItemSetVisible(light.Id, there && b.Result[at].Special);
        }
        if (items[0].Text(Name) is not { } name) return;
        name.Say(b.Result.Count == 1 ? b.Result[0].Name : "");
        items[0].Renew();
        items[0].Write((w, _) => canvas.DrawTextWithin(w.Layer, w.Field, w.Text, Vector2.Zero, w.Field.Rect.Size.X - 4));
    }

    public void Step()
    {
        var b = board();
        int since = film.Since, count = since < 0 ? 0 : b.Result.Count;
        body.ShowRan(film.Frame, film.Ran);
        for (int row = 0; row < RowCount && rows[row] != null; row++)
        {
            double? at = OpenBoxWindow.RowAt(row, film.RowsFrame);
            See(Items + row, rows[row], at != null);
            if (at != null) RenderingServer.CanvasItemSetTransform(rows[row].Id, new Transform2D(0, new Vector2((float)at.Value, 0)));
        }
        See(Items + RowCount, stripLayer, count > 0);
        if (count > 0) strip.Show(Math.Min(since, strip.Frames - 1));
        for (int i = 0; i < Items; i++)
        {
            // one item comes in at once, ten do one after another
            int at = since + 1 - 3 * i;
            bool there = i == 0 ? count == 1 : count > 1 && i <= count && at > 0;
            See(i, itemLayers[i], there);
            if (there) items[i].Show(Math.Min(at, items[i].Frames - 1));
        }
        bool burst = b.Fireworks && since >= 0;
        See(Items + RowCount + 1, firesLayer, burst);
        if (!burst) { lit = int.MinValue; return; }
        // a machine's rockets go on; the others burn down once
        if (lit == int.MinValue || since < OpenBoxFilm.Settled) lit = film.Ran - since;
        int ran = film.Ran - lit;
        if (kind == OpenBoxKind.Capsule) fires.ShowRan(ran % fires.Frames, ran);
        else fires.Show(Math.Min(since, fires.Frames - 1));
    }

    void See(int which, DrawLayer l, bool there)
    {
        if (shown[which] == there) return;
        shown[which] = there;
        RenderingServer.CanvasItemSetVisible(l.Id, there);
    }
}
