using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pets that came out of a pet box, each on a card in the colour of its rank with its name and its figure, on the movie's band over
/// the screen (one card, or two rows of five). The figure is a picture the owner makes when it is asked for.
/// </summary>
sealed class PetCards(NativeWindowCanvas canvas, NativePictures pics, Func<string, Texture2D> image, object owner)
{
    const string Card = "UIPetBoxDialog_PetCardBox", One = "UIItemPetBoxDialog/m_petPreviewSingle", Many = "UIItemPetBoxDialog/m_petPreviewMulti", Movie = "m_petCardMovie/", Close = "m_petPreviewClose",
        Name = "m_petNameText";
    /// <summary>The place of the figure on its card.</summary>
    static readonly Rect2 Figure = new(3, 33, 185, 243);
    static readonly string[] Ranks = ["normal", "rare", "elite", "excellent"];

    static string Place(int i) => FormattableString.Invariant($"m_petCard{i + 1}");
    static readonly NoticeFilm.Rules one = new() { Holes = [Place(0), Close] }, many = new() { Holes = [Close, .. System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, OpenBoxBoard.MostResults), static i => Movie + Place(i))] };

    NoticeFilm single, multi;
    DrawLayer singleLayer, multiLayer;
    DrawLayer[] places;
    IReadOnlyList<OpenBoxCard> shown = [];

    static NativePicture PictureOf(NativePictures pics, string rank) => pics.Part(Card, "card", static (n, _) => n is null or Name, pics.FrameOf(Card, rank), Transform2D.Identity);

    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, One, one);
        NoticeFilm.Ask(pics, Many, many);
        AskCards(pics);
    }

    /// <summary>The cards without their band.</summary>
    public static void AskCards(NativePictures pics) { foreach (string rank in Ranks) PictureOf(pics, rank); }

    public void Make()
    {
        NoticeFilm Band(out DrawLayer l, string symbol, NoticeFilm.Rules rules)
        {
            l = canvas.NewLayer();
            RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(0, new Vector2((float)OpenBoxWindow.CardsX, (float)OpenBoxWindow.CardsY)));
            RenderingServer.CanvasItemSetVisible(l.Id, false);
            var film = new NoticeFilm(canvas, pics, l, symbol, rules);
            foreach (var t in film.Texts) t.Say(t.Field.Initial);
            film.Write((w, _) => canvas.DrawTextWithin(w.Layer, w.Field, w.Text, Vector2.Zero, w.Field.Rect.Size.X - 4));
            return film;
        }
        single = Band(out singleLayer, One, one);
        multi = Band(out multiLayer, Many, many);
        places = new DrawLayer[1 + OpenBoxBoard.MostResults];
        for (int i = 0; i < places.Length; i++) places[i] = i == 0 ? single.Hole(Place(0)) : multi.Hole(Movie + Place(i - 1));
    }

    public void Show(IReadOnlyList<OpenBoxCard> cards)
    {
        foreach (var p in places) p.Clear();
        shown = cards;
        for (int i = 0; i < cards.Count; i++) Draw(places[cards.Count == 1 ? 0 : i + 1], cards[i]);
        RenderingServer.CanvasItemSetVisible(singleLayer.Id, cards.Count == 1);
        RenderingServer.CanvasItemSetVisible(multiLayer.Id, cards.Count > 1);
    }

    public void Step(int since)
    {
        if (shown.Count == 0 || since < 0) return;
        var film = shown.Count == 1 ? single : multi;
        film.Show(Math.Min(since, film.Frames - 1));
    }

    void Draw(DrawLayer l, OpenBoxCard card)
    {
        var picture = PictureOf(pics, card.Frame);
        NativeWindowCanvas.DrawPicture(l, picture, Vector2.Zero);
        DrawFigure(l, card.Avatar, Figure);
        foreach (var t in picture.Texts) if (t.Name == Name) canvas.DrawTextWithin(l, t, card.Name, Vector2.Zero, t.Rect.Size.X - 4);
    }

    /// <summary>A card without its name, for a page that says it beside the card.</summary>
    public void DrawAt(DrawLayer l, OpenBoxCard card, PhoneRect box)
    {
        float size = (float)(box.W / PhoneOpenBoxWindow.CardWide);
        var at = new Vector2(box.X, box.Y);
        pics.Part(Card, "card", static (n, _) => n is null or Name, pics.FrameOf(Card, card.Frame), Transform2D.Identity.Scaled(new Vector2(size, size))).Draw(l.Id, at);
        DrawFigure(l, card.Avatar, new Rect2(at + Figure.Position * size, Figure.Size * size));
    }

    void DrawFigure(DrawLayer l, int avatar, Rect2 at)
    {
        if (avatar < 0 || image(FormattableString.Invariant($"img://{owner}:avatar/{(int)at.Size.X}/{(int)at.Size.Y}/{avatar}")) is not { } picture) return;
        l.Pages.Add(picture);
        RenderingServer.CanvasItemAddTextureRect(l.Id, at, picture.GetRid());
    }
}
