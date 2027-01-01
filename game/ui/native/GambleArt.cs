using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The box of a talk's gamble with its lights, and the rows that rise out of it with what came out. The clips are the movie's own, stepped by
/// the dialog's <see cref="GambleFilm"/>; the desktop's window and the phone's page both show it. The lights that never end are played by the
/// renderer where the clip they are in stands from the beginning.
/// </summary>
sealed class GambleArt : IUpgradeFilm
{
    public const string Movie = "uigambledialog";
    public const int Slots = GambleDialogController.MaxResults;
    const string Body = "UIGamebleDialog_Body", Box = "UIGambleDialog_fla.gamble_2", Rows = "UIGambleDialog_fla.gambleResultMC_9", Item = "UIGambleDialog_fla.gambleResult_11",
        BoxPart = "m_gambleBox", RowsPart = "m_resultItem", SlotPart = "m_item_slot", NameClip = "m_item_name", NamePart = NameClip + "/textField";
    /// <summary>The rows' clip has a run of its own for one, two and three items.</summary>
    const int RowsFrames = 45;
    /// <summary>On a phone: how much larger than the film the names may get; and the room a name has in its row.</summary>
    const float MostLetters = 1.7f, RowRoom = 276, RowHigh = 64;
    /// <summary>A name whose letters one line makes smaller than this share of the movie's is broken, there too.</summary>
    internal const float LeastLetters = .8f;

    static readonly string[] itemParts = [.. Enumerable.Range(1, Slots).Select(static i => FormattableString.Invariant($"m_result_item_0{i}"))];
    static readonly NoticeFilm.Rules body = new() { Holes = [BoxPart] },
        box = new() { Free = true, FreeLate = true, Loops = [""], Holes = [RowsPart] },
        rows = new() { Holes = itemParts },
        item = new() { Free = true, Holes = [SlotPart] };
    /// <summary>What an item's row has from its first frame on, its sparks, runs out once when the movie loads, before anything can come out.
    /// A row that ran and begins again has them.</summary>
    const int RanOut = 1000;

    readonly NativeWindowCanvas canvas;
    readonly NativePictures pics;
    readonly GambleView view;
    readonly NoticeFilm[] items = new NoticeFilm[Slots];
    readonly DrawLayer[] itemLayers = new DrawLayer[Slots], slots = new DrawLayer[Slots];
    readonly bool?[] shown = new bool?[Slots + 1];
    /// <summary>The time the box opened in which an item's row first ran, 0 before.</summary>
    readonly int[] ranFirst = new int[Slots];
    NoticeFilm bodyFilm, boxFilm, rowsFilm;
    DrawLayer rowsLayer;
    float scale = 1, smallest, narrow = 1;
    readonly List<(PictureText Field, string Text, bool Breaks, float Letters)> written = new(Slots);

    public GambleArt(NativeWindowCanvas canvas, NativePictures pics, GambleView view) => (this.canvas, this.pics, this.view) = (canvas, pics, view);

    public static void Ask(NativePictures p)
    {
        NoticeFilm.Ask(p, Body, body);
        NoticeFilm.Ask(p, Box, box);
        NoticeFilm.Ask(p, Rows, rows);
        NoticeFilm.Ask(p, Item, item);
        Empty(p);
    }

    static NativePicture Empty(NativePictures pics) => NativeWindowCanvas.Only(pics, "export_slot", "m_defaultSlotBg");

    public DrawLayer Slot(int index) => index < Slots ? slots[index] : null;

    public void Make(DrawLayer inside, Vector2 at)
    {
        var root = canvas.NewLayer(inside);
        RenderingServer.CanvasItemSetTransform(root.Id, new Transform2D(0, at));
        bodyFilm = new NoticeFilm(canvas, pics, root, Body, body);
        boxFilm = new NoticeFilm(canvas, pics, bodyFilm.Hole(BoxPart), Box, box);
        rowsLayer = canvas.NewLayer(boxFilm.Hole(RowsPart));
        rowsFilm = new NoticeFilm(canvas, pics, rowsLayer, Rows, rows);
        for (int i = 0; i < Slots; i++)
        {
            itemLayers[i] = canvas.NewLayer(rowsFilm.Hole(itemParts[i]));
            items[i] = new NoticeFilm(canvas, pics, itemLayers[i], Item, item);
            var place = items[i].Hole(SlotPart);
            NativeWindowCanvas.DrawPicture(place, Empty(pics), Vector2.Zero);
            slots[i] = canvas.NewLayer(place);      // an item clears its own layer
        }
        if (pics.TransformAt(Item, NameClip, 0) is { } stretched) narrow = stretched.Scale.Y / stretched.Scale.X;
        DrawResult();
        Step();
    }

    /// <summary>A phone shows the film this much larger, and the names no smaller than <paramref name="least"/> on the screen: one that has
    /// no room in its line is broken.</summary>
    public void Enlarge(float by, float least) => (scale, smallest) = (by, least);

    /// <summary>The smallest letters of the names, as a share of the movie's (checks).</summary>
    internal float SmallestDrawn => written.Min(w => canvas.LettersOf(w.Field, w.Text, w.Breaks) * w.Letters);

    public void DrawResult()
    {
        written.Clear();
        for (int i = 0; i < Slots; i++)
        {
            if (items[i].Text(NamePart) is not { } name) continue;
            name.Say(i < view.Results.Count ? view.Results[i].Name ?? "" : "");
            items[i].Renew();
            items[i].Write(Write);
        }
    }

    void Write(NoticeFilm.Words w, Color? _)
    {
        // the name's clip is stretched, and its layer with it; its letters are not
        var field = w.Field with { Scale = new Vector2(w.Field.Scale.Y * narrow, w.Field.Scale.Y) };
        float letters = Math.Clamp(smallest / (field.Style.Size * scale), 1, MostLetters);
        bool breaks = letters > 1 || canvas.LettersOf(field, w.Text) < LeastLetters;
        if (breaks)
        {
            // up to the ground's soft end, and as high as the row
            var size = new Vector2(RowRoom, RowHigh);
            // the movie's own field is one line
            field = field with { Style = field.Style.Wrapped(), Scale = field.Scale * letters, Rect = new Rect2(field.Rect.Position.X, field.Rect.GetCenter().Y - size.Y / 2, size) };
        }
        if (scale != 1) canvas.Painter.Zoom = scale;
        canvas.DrawRich(w.Layer, field, w.Text, Vector2.Zero, middle: true, shrinks: true, freely: breaks);
        written.Add((field, w.Text, breaks, letters));
    }

    public void Step()
    {
        var film = view.Film;
        int count = view.Results.Count;
        bool there = count > 0 && film.ShowsResult;
        bodyFilm.Show(Math.Min(film.Body, bodyFilm.Frames - 1));
        boxFilm.ShowRan(Math.Min(film.Box, boxFilm.Frames - 1), film.Ran);
        See(Slots, rowsLayer, there);
        if (!there) return;
        rowsFilm.Show((count - 1) * RowsFrames + Math.Min(film.Since, RowsFrames - 1));
        for (int i = 0; i < Slots; i++)
        {
            int at = i < count ? film.ItemAt(i) : -1;
            See(i, itemLayers[i], at >= 0);
            if (at < 0) continue;
            if (ranFirst[i] == 0) ranFirst[i] = film.Times;
            items[i].ShowRan(Math.Min(at, items[i].Frames - 1), film.Times > ranFirst[i] ? at : RanOut);
        }
    }

    void See(int which, DrawLayer l, bool there)
    {
        if (shown[which] == there) return;
        shown[which] = there;
        RenderingServer.CanvasItemSetVisible(l.Id, there);
    }
}
