using Godot;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>The story book viewer drawn natively: the picture of <see cref="CartoonWindow"/>. The pages are picture files of the book, read off the
/// main thread; those a turn would show are asked for as soon as the ones shown are.</summary>
public sealed partial class CartoonCanvas : PlacedCanvas
{
    public const string Movie = "uicartoondialog";
    const string Body = "cartoon_dialog_body", KeyButton = "cartoon_btn_key", LeftPage = "m_left", RightPage = "m_right", EscKey = "ESC", PrevKey = "PgUp", NextKey = "PgDn";
    /// <summary>The button's own size, which its places stretch.</summary>
    const float KeyWide = 62, KeyHigh = 60;
    static readonly StringName NodeName = "CartoonCanvas";
    static readonly string[] frames = ["type_1", "type_2", "type_3", "type_4"], grounds = ["ground 1", "ground 2", "ground 3", "ground 4"], pages = ["page 1", "page 2", "page 3", "page 4"];
    static readonly Color faint = new(1, 1, 1, .3f);

    readonly CartoonView view;
    readonly CartoonWindow win;
    readonly CartoonBook book;
    DrawLayer left, right, words;
    StoryBookTable.Page shownLeft, shownRight;
    int shownType;

    public CartoonCanvas(CartoonWindowHost host, CartoonBook book, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view, this.book) = (host.Window, host.Window.View, book);
        Name = NodeName;
    }

    protected override bool HasLight => false;

    /// <summary>The paper of a kind of book with the fields at its side; what else stands on it has a name.</summary>
    static NativePicture Ground(NativePictures p, int type) => p.Part(Body, grounds[type - 1],
        static (n, _) => n is not (LeftPage or RightPage or "m_prev" or "m_next" or "m_exit" or "m_dragBar"), p.Timeline(Body).Labels[frames[type - 1]], Transform2D.Identity);
    /// <summary>The page's field for words.</summary>
    static NativePicture Leaf(NativePictures p, int type) => p.Part(Body, pages[type - 1], static (n, _) => n == LeftPage, p.Timeline(Body).Labels[frames[type - 1]], Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        for (int t = StoryBookTable.Book; t <= StoryBookTable.AdPaper; t++) { Ground(p, t); Leaf(p, t); }
        Rests(p, KeyButton);
    }

    protected override void Make()
    {
        base.Make();
        (left, right, words) = (NewLayer(inside: Over), NewLayer(inside: Over), NewLayer(inside: Over));
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var paper = win.Paper;
        var origin = At(-paper.X, -paper.Y);
        var ground = Ground(pics, view.Type);
        DrawPicture(back, ground, origin);
        foreach (var t in ground.Texts) DrawText(back, t, Words(t.Initial), origin);

        // a turn draws twice: the old pages go, the new ones come; only what is another page is drawn anew
        if (shownType != view.Type) (shownType, shownLeft, shownRight) = (view.Type, null, null);
        if (shownLeft != view.Left || view.Left == null) DrawIcon(left, new Rect2(At(paper.LeftX, paper.PageY) + origin, OwnSize), view.Left?.Image);
        if (shownRight != view.Right || view.Right == null) DrawIcon(right, new Rect2(At(paper.RightX, paper.PageY) + origin, OwnSize), view.Right?.Image);
        (shownLeft, shownRight) = (view.Left, view.Right);
        words.Clear();
        WriteOn(view.Left, origin);
        if (paper.RightX > 0) WriteOn(view.Right, origin + At(paper.RightX - paper.LeftX, 0));
    }

    /// <summary>The words of a page. No book of the data has any; the field takes "top", "center" and "bottom" for their place and any other word
    /// as "top" (measured in the movie).</summary>
    void WriteOn(StoryBookTable.Page page, Vector2 at)
    {
        if (page is not { Text.Length: > 0 }) return;
        foreach (var t in Leaf(pics, view.Type).Texts)
        {
            // as the movie's field places its lines: 2 px free above and below, the height of the text in whole pixels, the rest not rounded
            float free = MathF.Max(0, t.Rect.Size.Y - 4 - MathF.Floor(WrappedHeight(t, page.Text)));
            Lines(words, t, page.Text, at + new Vector2(0, page.VAlign switch { "center" => free / 2, "bottom" => free, _ => 0 }));
        }
    }

    protected override void AskNear()
    {
        foreach (var p in book.Beside()) if (p.Image.Length > 0) Near(p.Image);
    }

    protected override Face? FaceOf(in Place p) => (CartoonSpot)p.Part switch
    {
        CartoonSpot.Close => new(KeyButton, EscKey) { Wide = KeyWide, High = KeyHigh, Lower = -1 },
        CartoonSpot.Prev => Turn(PrevKey, view.PrevOn, view.PrevHeld, win.Rests(CartoonSpot.Prev)),
        CartoonSpot.Next => Turn(NextKey, view.NextOn, view.NextHeld, win.Rests(CartoonSpot.Next)),
        _ => null,
    };

    static Face Turn(string key, bool on, bool held, bool rests) => new(KeyButton, key) { Wide = KeyWide, High = KeyHigh, Lower = -1, State = !on ? null : held ? "down" : rests ? "up" : null, Faded = on ? null : faint };
}
