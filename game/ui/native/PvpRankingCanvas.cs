using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The ranking beside a battle, drawn natively: the picture of <see cref="PvpRankingWindow"/>. It slides in from the left, and a place that
/// another player takes rolls to the new name, both by the frames of the file.</summary>
public sealed partial class PvpRankingCanvas : PvpListCanvas
{
    public const string Movie = "uipvprankingdialog";
    const string Dialog = "pvp_ranking_dialog", Context = Dialog + "/m_context", OwnRow = Context + "/m_myRank", Leader = Context + "/m_firstRank", Current = "m_current", Next = "m_next",
        RankField = "m_rankText", ScoreField = "m_score";
    /// <summary>The window's coming in ends before the frames of its going out; a place rolls between these two frames of its own.</summary>
    const int In = 39, RollFrom = 11, RollTo = 29;
    static readonly string[] places = ["m_firstRank", "m_secondRank", "m_thirdRank"], fields = [RankField, ScoreField];
    static readonly Rect2 Seen = new(0, 0, 280, 30);
    static readonly StringName NodeName = "PvpRankingCanvas";

    sealed class Roll
    {
        public LayerTrack Current, Next;
        public PvpRowView Shown;
        public double Clock;
        public int Frame;
        public bool Runs;
    }

    readonly PvpRankingView view;
    readonly Roll[] rolls = new Roll[PvpRankingView.Ranks];
    readonly LayerTrack[] window = new LayerTrack[4];
    double clock;
    int frame;

    public PvpRankingCanvas(PvpRankingWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Frame(p, Context); p.Tracks(Dialog); p.Tracks(Leader);
        AskRow(p, OwnRow, fields); AskRow(p, Leader + "/" + Current, fields); AskJobs(p);
        AskStretched(p, Details, PvpRankingWindow.ButtonWide / DetailsWide);
    }

    protected override void Make()
    {
        base.Make();
        var whole = pics.Tracks(Dialog).Parts[0];
        DrawLayer[] all = [Back, Over, ButtonLayer, SlotLayer];
        for (int i = 0; i < all.Length; i++) window[i] = new LayerTrack(all[i], whole);
        var parts = pics.Tracks(Leader).Parts;
        for (int i = 0; i < rolls.Length; i++)
        {
            var clip = NewLayer(Back);
            RenderingServer.CanvasItemSetTransform(clip.Id, new Transform2D(0, pics.PlaceOf(Context, places[i]) ?? Vector2.Zero));
            RenderingServer.CanvasItemSetClip(clip.Id, true);
            RenderingServer.CanvasItemSetCustomRect(clip.Id, true, Seen);
            var roll = rolls[i] = new Roll();
            foreach (var part in parts)
                if (part.Name == Current) roll.Current = new LayerTrack(NewLayer(clip), part);
                else if (part.Name == Next) roll.Next = new LayerTrack(NewLayer(clip), part);
            Turn(roll);
        }
        ShowFrame();
    }

    void ShowFrame() { foreach (var track in window) track.Show(frame); }
    static void Turn(Roll r) { r.Current.Show(r.Frame); r.Next.Show(r.Frame); }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Context), Vector2.Zero);
        if (view.Mine is { } mine) Row(back, OwnRow, mine, pics.PlaceOf(Context, "m_myRank") ?? Vector2.Zero, false);
    }

    /// <summary>The own row has its colour in the file, wherever it stands; in the three places it is the tone that tells it.</summary>
    void Row(DrawLayer l, string symbol, PvpRowView r, Vector2 at, bool toned)
    {
        var tone = toned ? ToneOf(r) : null;
        DrawJob(l, symbol, r, at);
        One(l, symbol, RankField, r.Rank, at, color: tone);
        One(l, symbol, NameField, r.Name, at, color: tone);
        One(l, symbol, ScoreField, PvpResultView.Said(r.Score), at, color: tone);
    }

    protected override Face? FaceOf(in Place p) => (PvpRankingSpot)p.Part == PvpRankingSpot.Results ? new(Details, PvpRankingView.ResultsKey) { Wide = DetailsWide, Most = DetailsLetters } : null;

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        for (int i = 0; i < rolls.Length; i++)
        {
            var (r, to) = (rolls[i], view.Rank(i));
            if (r.Shown == to) continue;
            if (!r.Runs && r.Shown != null && to != null && r.Shown.Name != to.Name) (r.Runs, r.Frame, r.Clock) = (true, RollFrom, RollFrom);
            r.Shown = to;
            Paint(r.Runs ? r.Next : r.Current, to);
            Turn(r);
        }
    }

    void Paint(LayerTrack at, PvpRowView row)
    {
        at.Layer.Clear();
        if (row != null) Row(at.Layer, Leader + "/" + Current, row, Vector2.Zero, true);
    }

    bool Rolls { get { foreach (var r in rolls) if (r is { Runs: true }) return true; return false; } }
    protected override bool Moves => frame < In || Rolls || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (frame < In)
        {
            int to = Math.Min(In, (int)(clock += delta * pics.Rate));
            if (to != frame) { frame = to; ShowFrame(); }
        }
        foreach (var r in rolls)
        {
            if (!r.Runs) continue;
            int to = Math.Min(RollTo, (int)(r.Clock += delta * pics.Rate));
            if (to == r.Frame) continue;
            r.Frame = to;
            if (to == RollTo)
            {
                // the new name now stands in the first row's place
                (r.Runs, r.Frame) = (false, 0);
                r.Next.Layer.Clear();
                Paint(r.Current, r.Shown);
            }
            Turn(r);
        }
    }
}
