using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The result of a team battle, drawn natively: the picture of <see cref="PvpTeamResultWindow"/>. When the battle is over the signs of
/// the winner and the loser come in, and the scores move apart with the colon between them, as the file has it.</summary>
public sealed partial class PvpTeamResultCanvas : PvpListCanvas
{
    public const string Movie = "uipvpteamresultdialog";
    const string Dialog = "pvp_team_result_dialog", Row = "pvp_team_result_member", Signs = "battle_result_mo", Sign = "battle_result", Board = Dialog + "/m_scoreBoard",
        ColonField = "m_msg", ScoreField = "scoreText", RewardPath = Dialog + "/m_reward";
    static readonly string[] fields = ["m_kill", "m_death", "m_steal"], scores = ["m_redScroe", "m_blueScore"], signPlaces = ["m_redResult", "m_blueResult"];
    static readonly StringName NodeName = "PvpTeamResultCanvas";

    readonly PvpTeamResultWindow window;
    readonly PvpTeamResultView view;
    readonly LayerTrack[] boards = new LayerTrack[2];
    LayerTrack colon;
    /// <summary>The pieces of each side's sign, over a layer that stands in its place.</summary>
    readonly List<(LayerTrack Track, NativeSweep.Part Part, int Side)> signs = new();
    int boardFrame, boardLast, signFrame, signLast;
    double boardClock, signClock;
    bool over;

    public PvpTeamResultCanvas(PvpTeamResultWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        window = host.Window;
        view = window.View;
        Name = NodeName;
    }

    /// <summary>The sign of a team: won, lost, or neither where no team won.</summary>
    static NativePicture SignOf(NativePictures p, int team, int winner) => p.Get(Sign, p.FrameOf(Sign, winner == 0 ? "draw" : winner == team ? "win" : "lose"));
    static NativePicture HeadsOf(NativePictures p) => p.Part(Dialog, "heads", static (n, _) => n == ColonField, 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); HeadsOf(p); p.Tracks(Board); p.Sweep(Signs); for (int winner = 0; winner <= 2; winner++) SignOf(p, 1, winner);
        Only(p, RewardPath, "m_rewardText");
        AskRow(p, Row, fields); Only(p, Row, Gone); AskJobs(p); AskSlots(p);
        Rests(p, Leave);
        AskBar(p, ListBar, PvpTeamResultWindow.BarWide, PvpTeamResultWindow.ListHigh - 2 * PvpTeamResultWindow.Arrow);
    }

    protected override void Make()
    {
        base.Make();
        var board = pics.Tracks(Board);
        boardLast = board.Frames - 1;
        var stand = NewLayer();
        RenderingServer.CanvasItemSetTransform(stand.Id, new Transform2D(0, pics.PlaceOf(Dialog, "m_scoreBoard") ?? Vector2.Zero));
        foreach (var part in board.Parts)
        {
            int side = Array.IndexOf(scores, part.Name);
            var track = new LayerTrack(NewLayer(stand), part);
            if (side >= 0) boards[side] = track;
            else { colon = track; One(track.Layer, Named(pics.Get(Board + "/@" + part.Depth.ToString(CultureInfo.InvariantCulture) + ",22"), ColonField), ":", Vector2.Zero); }
        }
        var sweep = pics.Sweep(Signs);
        signLast = sweep.Frames - 1;
        for (int side = 0; side < 2; side++)
        {
            var place = NewLayer();
            RenderingServer.CanvasItemSetTransform(place.Id, new Transform2D(0, pics.PlaceOf(Dialog, signPlaces[side]) ?? Vector2.Zero));
            foreach (var part in sweep.Parts) signs.Add((new LayerTrack(NewLayer(place, part.Add), part), part, side));
        }
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var ground = Frame(pics, Dialog);
        DrawPicture(back, ground, Vector2.Zero);
        if (ground.Texts.Count > 0) One(back, ground.Texts[0], Words(PvpTeamResultView.TitleKey), Vector2.Zero);
        var heads = HeadsOf(pics).Texts;
        for (int i = 0; i < heads.Count; i++) One(back, heads[i], Words(PvpTeamResultView.Heads[i % PvpTeamResultView.Heads.Length]), Vector2.Zero);
        if (view.Item is not { } item) return;
        var line = Field(RewardPath, "m_rewardText");
        window.RewardWide = WidthOf(line, view.Reward);
        GroundSlot(At(window.RewardX, PvpTeamResultWindow.ItemY), PvpTeamResultWindow.ItemSize, view, item, hit: new PlaceHit((int)PvpTeamResultSpot.Item, 0));
        Lines(back, line, view.Reward, At(window.RewardX, PvpTeamResultWindow.ItemY));
    }

    protected override Face? FaceOf(in Place p) => (PvpTeamResultSpot)p.Part switch
    {
        PvpTeamResultSpot.Leave => new(Leave, view.LeaveKey) { Most = LeaveLetters },
        PvpTeamResultSpot.Item => SlotFace(p),
        _ => null,
    };

    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) != 0)
        {
            for (int side = 0; side < 2; side++)
            {
                var l = boards[side].Layer;
                l.Clear();
                One(l, Board + "/" + scores[side], ScoreField, (side == 0 ? view.RedScore : view.BlueScore).ToString(CultureInfo.InvariantCulture), Vector2.Zero, color: view.MyTeam == side + 1 ? Own : null);
            }
            if (view.Over && !over) (signFrame, signClock) = (0, 0);
            over = view.Over;
            foreach (var (track, part, side) in signs)
            {
                track.Layer.Clear();
                if (!over) continue;
                if (part.Name == "m_result") DrawPicture(track.Layer, SignOf(pics, side + 1, view.Winner), Vector2.Zero);
                else DrawPicture(track.Layer, part.At(0), Vector2.Zero);
            }
        }
        ShowFrames();
    }

    void ShowFrames()
    {
        foreach (var board in boards) board.Show(boardFrame);
        colon?.Show(boardFrame);
        foreach (var (track, _, _) in signs) track.Show(signFrame);
    }

    bool Playing => boardFrame < boardLast || over && signFrame < signLast;
    protected override bool Moves => Playing || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (!Playing) return;
        int board = boardFrame, sign = signFrame;
        Step(ref boardFrame, ref boardClock, boardLast);
        if (over) Step(ref signFrame, ref signClock, signLast);
        if (board != boardFrame || sign != signFrame) ShowFrames();
        void Step(ref int frame, ref double clock, int last) { clock += delta * pics.Rate; frame = Math.Min(last, (int)clock); }
    }

    protected override void DrawRow(int list, int index, RowView v)
    {
        var r = view.Rows(list + 1)[index];
        var l = v.Under;
        DrawGone(l, Row, r);
        if (!r.Offline) DrawJob(l, Row, r, Vector2.Zero);
        Cell(l, Row, NameField, r.Name, r);
        Cell(l, Row, "m_kill", PvpResultView.Said(r.Kill), r);
        Cell(l, Row, "m_death", PvpResultView.Said(r.Death), r);
        Cell(l, Row, "m_steal", PvpResultView.Said(r.Steal), r);
    }
}
