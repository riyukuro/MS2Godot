using System;
using Godot;
using Ms2.Ui.Hud;
using Spot = Ms2.Ui.Hud.NativeChapterBook.Spot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The page of a story chapter, drawn from <see cref="NativeChapterBook"/> with the clips of the player's own movie file. A phone
/// shows the book without the sign over it, as large as it can, with the chapter's name in the book's own heading.
/// </summary>
public sealed partial class ChapterBookCanvas : NativeWindowCanvas
{
    public const string Movie = "uichapterbook";
    static readonly StringName NodeName = "ChapterBook";
    const string Page = "UIChapterBook", Ground = Page + "/m_bg", Name_ = Page + "/m_prologue", Epilogue = Page + "/m_epilogue", Book = Epilogue + "/book";
    const string Illust = "illust", Story = "story", Ok = "ok", Bar = "scrollBar", Row = "reward", Heading = "$s_chapter_book_title", RewardName = "rewardName", RewardHeading = "$s_chapter_book_reward", OkLabel = "$s_chapter_book_ok";
    const string OkButton = "export_btn_type_b_168_54", ScrollBar = "export_scroll_gold", UpArrow = ScrollBar + "/upArrow", DownArrow = ScrollBar + "/downArrow", Thumb = ScrollBar + "/thumb";
    const string SlotCount = "export_slot_itemcount";
    const int Rows = 3;
    static readonly Vector2 GroundSize = new(1920, 1200), IconSize = new(60, 60), CountAt = new(0, 40), TrackSize = new((float)NativeChapterBook.BarBox.W, (float)NativeChapterBook.BarBox.H - 44);
    /// <summary>The scroll bar on the book.</summary>
    static readonly Vector2 BarAt = new(550, 166);

    /// <summary>The lights over the sign go round.</summary>
    static readonly NoticeFilm.Rules BookRules = new() { Holes = ["book"], Loops = [""] };
    /// <summary>The sign and the chapter's name on it are not there on a phone: they would take a third of the height.</summary>
    static readonly NoticeFilm.Rules PhoneRules = new() { Holes = ["book"], Without = ["", "chapter", "bg_chapter_top"] };
    static readonly NoticeFilm.Rules PageRules = new() { Holes = [Illust, Story, Ok, Bar, Row + 0, Row + 1, Row + 2] };

    readonly NativeChapterBook part;
    readonly DrawLayer ground, name;
    readonly NoticeFilm groundFilm, nameFilm;
    readonly DrawLayer[] rows = new DrawLayer[Rows], icons = new DrawLayer[Rows], counts = new DrawLayer[Rows];
    DrawLayer book, okLight, track, view, story;
    Part ok, up, down, thumb;
    NoticeFilm bookFilm, page;
    bool phone;
    string shownAs = "";
    (Vector2, (double, double, double)) seat;
    double thumbAt = -1;

    public ChapterBookCanvas(NativeChapterBook part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
        ground = NewLayer();
        groundFilm = new NoticeFilm(this, pics, ground, Ground);
        name = NewLayer();
        nameFilm = new NoticeFilm(this, pics, name, Name_);
        foreach (var l in new[] { ground, name }) RenderingServer.CanvasItemSetVisible(l.Id, false);
    }

    /// <summary>All the pictures of a page but the chapter's and the rewards'.</summary>
    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Ground);
        NoticeFilm.Ask(pics, Name_);
        NoticeFilm.Ask(pics, Epilogue, BookRules);
        NoticeFilm.Ask(pics, Book, PageRules);
        pics.Get(Book);        // the story's field
        for (int i = 0; i < Rows; i++) pics.Get(Book + "/" + Row + i);
        pics.Get(SlotCount);
        foreach (string symbol in new[] { OkButton, UpArrow, DownArrow, Thumb })
            foreach (string state in symbol is UpArrow or DownArrow ? ["up", "over", "down", "disabled"] : new[] { "up", "over", "down" })
                for (var (f, end) = pics.State(symbol, state); f <= end; f++) pics.Get(symbol, f);
        pics.Fitted(ScrollBar, "track", 0, TrackSize);
    }

    protected override void Make() { }

    /// <summary>The book with all that lies in it, made with the first one that is shown, and again when the form changes.</summary>
    void MakeBook()
    {
        if (book != null) RenderingServer.CanvasItemSetVisible(book.Id, false);
        book = NewLayer();
        seat = default;
        phone = part.Phone;
        bookFilm = new NoticeFilm(this, pics, book, Epilogue, phone ? PhoneRules : BookRules);
        page = new NoticeFilm(this, pics, bookFilm.Hole("book"), Book, PageRules);
        for (int i = 0; i < Rows; i++)
        {
            rows[i] = NewLayer(page.Hole(Row + i));
            icons[i] = NewLayer(page.Hole(Row + i));
            counts[i] = NewLayer(page.Hole(Row + i));
        }
        ok = NewPart(OkButton, (int)Spot.Ok, DrawOk, NewLayer(page.Hole(Ok)));
        okLight = NewLayer(page.Hole(Ok), true);
        if (phone)
        {
            var at = part.Box(Spot.Ok);
            const float Large = (float)NativeChapterBook.OkOnPhone;
            foreach (var l in new[] { ok.Layer, okLight }) Put(l, new Transform2D(new Vector2(Large, 0), new Vector2(0, Large), new Vector2((float)(at.X - NativeChapterBook.OkBox.X), (float)(at.Y - NativeChapterBook.OkBox.Y))));
        }
        view = NewLayer(page.Hole(Story));
        story = NewLayer(view);
        // the layout stretches the whole bar, which its movie undoes for the parts of it
        var bar = NewLayer(bookFilm.Hole("book"));
        Put(bar, new Transform2D(0, BarAt));
        track = NewLayer(bar);
        up = NewPart(UpArrow, (int)Spot.Up, p => DrawBar(p, 0), NewLayer(bar));
        down = NewPart(DownArrow, (int)Spot.Down, p => DrawBar(p, (float)NativeChapterBook.BarBox.H - 22), NewLayer(bar));
        thumb = NewPart(Thumb, (int)Spot.Thumb, p => DrawBar(p, (float)(part.Scroll.ThumbY - NativeChapterBook.BarBox.Y), (float)part.Scroll.ThumbHeight / pics.Get(Thumb).Bounds.Size.Y), NewLayer(bar));
    }

    protected override void Fill()
    {
        bool anew = part.Anew;
        part.Anew = false;
        if (part.Shown is not { } p)
        {
            if (shownAs.Length > 0) foreach (var l in new[] { ground, name, book }) if (l != null) RenderingServer.CanvasItemSetVisible(l.Id, false);
            shownAs = "";
            part.Drawn();
            return;
        }
        string kind = p.IsBook ? "book" : "name";
        if (p.IsBook && (book == null || phone != part.Phone)) { MakeBook(); anew = true; }
        if (kind != shownAs)
        {
            seat = default;
            shownAs = kind;
            anew = true;
            RenderingServer.CanvasItemSetVisible(ground.Id, true);
            RenderingServer.CanvasItemSetVisible(name.Id, !p.IsBook);
            if (book != null) RenderingServer.CanvasItemSetVisible(book.Id, p.IsBook);
        }
        var whole = part.PlaceOf(Spot.Ground);
        var at = (new Vector2((float)whole.W, (float)whole.H), part.Seat);
        if (at != seat)
        {
            seat = at;
            var large = at.Item1 / GroundSize;
            Put(ground, new Transform2D(new Vector2(large.X, 0), new Vector2(0, large.Y), Vector2.Zero));
            var (x, y, scale) = at.Seat;
            Put(p.IsBook ? book : name, new Transform2D(new Vector2((float)scale, 0), new Vector2(0, (float)scale), new Vector2((float)x, (float)y)));
        }
        groundFilm.Show(part.GroundFrame);
        if (p.IsBook) FillBook(p, anew);
        else
        {
            nameFilm.Show(part.Frame);
            if (anew) Say(nameFilm, "title/textField", p.Chapter);
        }
        part.Drawn();
    }

    void Say(NoticeFilm film, string field, string words)
    {
        film.Text(field)?.Say(words);
        film.Renew();
        film.Write((w, _) => DrawTextWithin(w.Layer, w.Field, w.Text, Vector2.Zero, (w.Field.Rect.Size.X - 4) * w.Field.Scale.X));
    }

    void FillBook(NativeChapterBook.Page p, bool anew)
    {
        bookFilm.Show(part.Frame, part.Age);
        page.Show(0);
        if (anew)
        {
            if (!phone) Say(bookFilm, "chapter/textField", p.Chapter);
            page.Text("m_title")?.Say(assets.Str(RewardHeading));
            Say(page, "", phone ? p.Chapter : assets.Str(Heading));
            var picture = page.Hole(Illust);
            DrawIcon(picture, new Rect2(Vector2.Zero, new Vector2(336, 240)), p.Picture);
            for (int i = 0; i < Rows; i++) DrawReward(i, i < p.Rewards.Count ? p.Rewards[i] : null);
            DrawStory(p.Story);
        }
        Show(ok, Spot.Ok, anew);
        bool bar = part.Scroll.Last > 0;
        double to = bar ? part.Scroll.ThumbY : -1;
        if (anew) { track.Clear(); if (bar) DrawPicture(track, pics.Fitted(ScrollBar, "track", 0, TrackSize), new Vector2(0, 22)); }
        Show(up, Spot.Up, anew);
        Show(down, Spot.Down, anew);
        if (!bar) { if (thumb.State != null) Hide(thumb); }
        else Show(thumb, Spot.Thumb, anew || to != thumbAt);
        if (anew || to != thumbAt) Put(story, new Transform2D(0, new Vector2(0, -(float)part.Offset)));
        thumbAt = to;
    }

    void Show(Part p, Spot spot, bool anew)
    {
        if (part.LookOf(spot) is var look && (anew || p.State != look)) Show(p, look);
    }

    void DrawStory(string words)
    {
        story.Clear();
        var t = Named(pics.Get(Book), Story);
        t = t with { Rect = new Rect2(new Vector2(-2, -2), t.Rect.Size) };
        var block = BlockOf(t, words);
        part.Measured(block.Height, block.Pitch, block.LineHeight);
        // no part of a line below the last whole one
        var room = TextPainter.TextRect(t.Rect, t.Scale);
        if (part.Scroll.Last > 0) room.Size = room.Size with { Y = Math.Min(room.Size.Y, (float)part.LinesHeight + 1) };
        RenderingServer.CanvasItemSetCustomRect(view.Id, true, room);
        RenderingServer.CanvasItemSetClip(view.Id, true);
        DrawBlock(story, t, block, Vector2.Zero);
    }

    void DrawReward(int i, NativeChapterBook.Reward reward)
    {
        rows[i].Clear();
        icons[i].Clear();
        counts[i].Clear();
        if (reward == null) { DrawIcon(icons[i], default, null); return; }
        string symbol = Book + "/" + Row + i;
        DrawPicture(rows[i], pics.Get(symbol), Vector2.Zero);
        DrawRich(rows[i], RewardField(i), reward.Name, Vector2.Zero, middle: true, shrinks: true, freely: true);
        DrawIcon(icons[i], new Rect2(Vector2.Zero, IconSize), reward.Icon);
        if (reward.Count.Length > 0) DrawText(counts[i], pics.Get(SlotCount).Texts[0], reward.Count, CountAt);
    }

    PictureText Named(NativePicture p, string name)
    {
        foreach (var t in p.Texts) if (t.Name == name) return t;
        pics.Fail($"no text {name}");
        return new PictureText(name, new Rect2(0, 0, 1, 1), default, Vector2.One, new PaintStyle(null, null), "");
    }

    protected override bool HasRoom(PictureText t) => t.Name == RewardName;

    /// <summary>The field of a reward's name: a larger text has the whole height of the picture beside it.</summary>
    PictureText RewardField(int i)
    {
        var t = Named(pics.Get(Book + "/" + Row + i), RewardName);
        return LargeText ? t with { Rect = new Rect2(t.Rect.Position.X, 0, t.Rect.Size.X, IconSize.Y) } : t;
    }

    /// <summary>How large a reward's name is drawn, 1 being the movie's size.</summary>
    internal float RewardSize(int i, string name) => Grown(RewardField(i)) * LaidOut(RewardField(i), name, true, true).Size;

    void DrawOk(Part p)
    {
        var pic = pics.Get(OkButton, p.Frame);
        DrawPicture(p.Layer, pic, Vector2.Zero);
        okLight.Clear();
        if (pic.HasAdd) DrawPicture(okLight, pic, Vector2.Zero, true);
        var words = Named(pic, "textField");
        DrawTextWithin(p.Layer, words, assets.Str(OkLabel), Vector2.Zero, words.Rect.Size.X - 4);
    }

    void DrawBar(Part p, float y, float high = 1) =>
        DrawPicture(p.Layer, high == 1 ? pics.Get(p.Symbol, p.Frame) : pics.Get(p.Symbol, p.Frame, new Transform2D(new Vector2(1, 0), new Vector2(0, high), Vector2.Zero)), new Vector2(0, y));
}
