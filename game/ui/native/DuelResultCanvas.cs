using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The window of a ranked fight's end, drawn natively: the picture of <see cref="DuelResultWindow"/>. Its parts come in one after the
/// other in the first second, as the file has it.</summary>
public sealed partial class DuelResultCanvas : PlacedCanvas
{
    public const string Movie = "uipvprankduelresultdialog";
    const string Dialog = "pvp_rank_duel_result_dialog", Leave = "export_btn_type_a_186", Sign = "battle_result", Reward = "m_reward", Icon = "m_iconImage", Title = "m_msg";
    const int Colon = 19;
    const double FaceAt = 23, FaceSize = 150, IconSize = 60;
    static readonly string[] sides = ["left", "right"], childs = ["m_{0}GuildRating", "m_{0}GuildName", "m_{0}GuildScore", "m_{0}Result", "m_{0}GuildMark"];
    static readonly StringName NodeName = "DuelResultCanvas";
    static readonly Color own = new(0xffd200ff), other = Colors.White;

    enum Piece { Rating, Name, Score, Sign, Mark, Count }

    readonly DuelResultView view;
    readonly LayerTrack[,] pieces = new LayerTrack[2, (int)Piece.Count];
    LayerTrack reward, colon;
    int frame, last;
    double clock;

    public DuelResultCanvas(DuelResultWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    static string ChildOf(int side, Piece piece) => string.Format(CultureInfo.InvariantCulture, childs[(int)piece], sides[side]);
    static string PathOf(int side, Piece piece) => Dialog + "/" + ChildOf(side, piece);
    static NativePicture Picture(NativePictures p, int side, Piece piece, bool won)
    {
        string path = piece == Piece.Sign ? Sign : PathOf(side, piece);
        return p.Get(path, piece is Piece.Sign or Piece.Mark ? p.FrameOf(path, won ? "win" : "lose") : 0);
    }
    static NativePicture ColonOf(NativePictures p) => p.Get(Dialog + "/@19,16");

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); Only(p, Dialog, Title); p.Get(Dialog + "/" + Reward); ColonOf(p);
        for (int side = 0; side < 2; side++)
            for (var piece = Piece.Rating; piece < Piece.Count; piece++) { Picture(p, side, piece, true); Picture(p, side, piece, false); }
        Rests(p, Leave);
    }

    protected override void Make()
    {
        base.Make();
        var tracks = pics.Tracks(Dialog);
        last = tracks.Frames - 1;
        foreach (var part in tracks.Parts)
        {
            if (part.Name == Reward) reward = New(part);
            else if (part.Name == null && part.Depth == Colon) { colon = New(part); var p = ColonOf(pics); foreach (var t in p.Texts) Lines(colon.Layer, t, t.Initial, Vector2.Zero); }
            else for (int side = 0; side < 2; side++)
                for (var piece = Piece.Rating; piece < Piece.Count; piece++) if (part.Name == ChildOf(side, piece)) pieces[side, (int)piece] = New(part);
        }
        LayerTrack New(NativeSweep.Part part) => new(NewLayer(), part);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        Lines(back, Named(Only(pics, Dialog, Title), Title), Words(DuelResultView.TitleKey), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (DuelResultSpot)p.Part == DuelResultSpot.Leave ? new(Leave, DuelResultView.CloseKey) : null;

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) != 0)
        {
            DrawReward();
            for (int side = 0; side < 2; side++) for (var piece = Piece.Rating; piece < Piece.Count; piece++) DrawPiece(side, piece);
        }
        ShowFrame();
    }

    void DrawReward()
    {
        var l = reward.Layer;
        l.Clear();
        if (view.Reward.Length == 0) return;
        var ground = pics.Get(Dialog + "/" + Reward);
        DrawPicture(l, ground, Vector2.Zero);
        if (view.RewardIcon.Length > 0) DrawImage(l, view.RewardIcon, pics.PlaceOf(Dialog + "/" + Reward, Icon) ?? At(284, 9), IconSize, IconSize);
        Lines(l, Named(ground, "m_rewardText"), view.Reward, Vector2.Zero);
    }

    void DrawPiece(int side, Piece piece)
    {
        var l = pieces[side, (int)piece].Layer;
        l.Clear();
        if (view.Side(side) is not { } s) return;
        var picture = Picture(pics, side, piece, s.Won);
        DrawPicture(l, picture, Vector2.Zero);
        var color = s.Own ? own : other;
        switch (piece)
        {
            case Piece.Rating:
                Lines(l, picture.Texts[0], Words(DuelResultView.RatingKey), Vector2.Zero);
                Lines(l, picture.Texts[1], s.Rating, Vector2.Zero);
                break;
            case Piece.Name: One(l, picture.Texts[0], s.Name, Vector2.Zero, color: color); break;
            case Piece.Score: One(l, picture.Texts[0], s.Score.ToString(CultureInfo.InvariantCulture), Vector2.Zero, color: color); break;
            case Piece.Mark: DrawImage(l, s.Picture, At(FaceAt, FaceAt), FaceSize, FaceSize); break;
        }
    }

    void ShowFrame()
    {
        reward.Show(frame); colon.Show(frame);
        foreach (var piece in pieces) piece.Show(frame);
    }

    protected override bool Moves => frame < last || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (frame >= last) return;
        clock += delta * pics.Rate;
        int to = Math.Min(last, (int)clock);
        if (to == frame) return;
        frame = to;
        ShowFrame();
    }
}
