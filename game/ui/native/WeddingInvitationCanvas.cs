using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The wedding invitation drawn by the engine (<see cref="WeddingInvitationWindow"/>) from the pictures of the game's own
/// movie.</summary>
public sealed partial class WeddingInvitationCanvas : PlacedCanvas
{
    public const string Movie = "uiweddinginvitationdialog";
    const string Dialog = "UIWeddingInvitationDialog", Card = Dialog + "/m_contents", Gray = "export_btn_type_d_a", Yellow = "export_btn_type_b_156", Scroll = "export_scroll";
    const double GrayWide = 70, YellowWide = 156;
    /// <summary>The fields are known by their depth.</summary>
    const int GroomDepth = 7, BrideDepth = 8, WordsDepth = 9, HallNameDepth = 10, HallDepth = 11, DateNameDepth = 12, DateDepth = 13, HeadDepth = 25, NamesDepth = 27, TitleDepth = 28;
    /// <summary>Where a field stands, by its depth.</summary>
    static readonly (int Depth, Vector2 At)[] places =
    [
        (GroomDepth, new(58, 258)), (BrideDepth, new(251, 258)), (WordsDepth, new(34, 330)), (HallNameDepth, new(57.25f, 472)), (HallDepth, new(170.75f, 472)),
        (DateNameDepth, new(57.25f, 506)), (DateDepth, new(170.75f, 506)), (HeadDepth, new(29, 67)), (TitleDepth, new(84, 20)),
    ];
    static readonly StringName NodeName = "WeddingInvitationCanvas";
    static readonly Vector2 names = new(2, 2), cardAt = new(15, 198);

    readonly WeddingInvitationView view;
    readonly WeddingInvitationWindow window;

    public WeddingInvitationCanvas(WeddingInvitationWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (window, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Scroll, WeddingInvitationWindow.BarWide, WeddingInvitationWindow.BarTrack);
        AskStretched(p, Gray, 94 / GrayWide);
        Rests(p, Yellow);
        Frame(p, Dialog);
        Paper(p);
        foreach (var (depth, _) in places) Field(p, depth);
        p.FieldAt(Dialog, NamesDepth, 0);
    }

    /// <summary>The guests' names, laid out for their field.</summary>
    RichText written;

    /// <summary>The card's own paper, below what is written on it.</summary>
    static NativePicture Paper(NativePictures p) => p.Part(Card, "ground", static (n, _) => n == null, 0, Transform2D.Identity);
    static bool Korean(string s) => Ms2.Formats.World.GameStrings.IsKorean(s);

    static PictureText Field(NativePictures p, int depth) => p.FieldAt(depth <= DateDepth ? Card : Dialog, depth, 0);

    protected override string BarOf(int list) => Scroll;
    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawPicture(back, Paper(pics), cardAt);
        if (view.Receivers.Length > 0)
        {
            var t = pics.FieldAt(Dialog, NamesDepth, 0);
            written = LayOut(t, Plain(view.Receivers), t.Rect.Size.X);
            window.SetNames(written.Lines.Length, (int)MathF.Ceiling(written.Lines.Length > 1 ? written.Lines[1].Top - written.Lines[0].Top : written.Height));
        }
        var card = view.Card;
        foreach (var (depth, at) in places)
        {
            var t = Field(pics, depth);
            switch (depth)
            {
                case WordsDepth: DrawWrapped(front, t, card.Words, at); break;
                case GroomDepth: DrawTextWithin(front, t, card.Groom, at, t.Rect.Size.X - 4); break;
                case BrideDepth: DrawTextWithin(front, t, card.Bride, at, t.Rect.Size.X - 4); break;
                case HallDepth: DrawTextWithin(front, t, card.Hall, at, t.Rect.Size.X - 4); break;
                case DateDepth: DrawTextWithin(front, t, card.Date, at, t.Rect.Size.X - 4); break;
                default:
                    DrawTextWithin(front, t, depth switch
                    {
                        HallNameDepth => assets.Str(WeddingInvitationView.HallLabel),
                        DateNameDepth => assets.Str(WeddingInvitationView.DateLabel),
                        TitleDepth => assets.Str(WeddingInvitationView.Title),
                        // the global client's movie has its label over the names in Korean only
                        _ => Korean(t.Initial) && !Korean(assets.Str(WeddingInvitationView.Title)) ? assets.Str(WeddingInvitationView.NamesLabel) : t.Initial,
                    }, at, t.Rect.Size.X - 4);
                    break;
            }
        }
    }

    protected override void DrawRow(int list, int index, RowView v)
    {
        var (lines, t) = (written.Lines, pics.FieldAt(Dialog, NamesDepth, 0));
        if (index >= lines.Length) return;
        var line = new RichText { Lines = lines[index..(index + 1)], Width = written.Width, Height = lines[index].Height, LineHeight = written.LineHeight, Text = written.Text, Formatted = written.Formatted, Sized = written.Sized, Uneven = written.Uneven };
        // the row's layer stands at the row already
        DrawBlock(v.Over, t, line, names - new Vector2(0, lines[index].Top), v.Top);
    }

    protected override Face? FaceOf(in Place p) => (WeddingInvitationSpot)p.Part switch
    {
        WeddingInvitationSpot.Close => new(Exit),
        WeddingInvitationSpot.Add => new(Gray, assets.Str(WeddingInvitationView.AddLabel)) { Wide = GrayWide },
        WeddingInvitationSpot.Send => new(Yellow, assets.Str(WeddingInvitationView.SendLabel)) { Wide = YellowWide },
        _ => null,
    };
}
