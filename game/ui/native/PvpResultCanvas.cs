using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The result of a battle, drawn natively: the picture of <see cref="PvpResultWindow"/>.</summary>
public sealed partial class PvpResultCanvas : PvpListCanvas
{
    public const string Movie = "uipvpresultdialog";
    const string Dialog = "pvp_result_dialog", Row = "pvp_result_member", Medal = Row + "/m_rankMedal", Reward = "m_rewardMessage", RewardPath = Dialog + "/" + Reward;
    const int Medals = 3;
    const double IconSize = 60, SmallIcon = 26;
    static readonly string[] fields = ["m_rankText", "m_score", "m_kill", "m_death", "m_damage", "m_rewardCount"];
    static readonly StringName NodeName = "PvpResultCanvas";

    readonly PvpResultView view;

    public PvpResultCanvas(PvpResultWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); p.Get(RewardPath);
        AskRow(p, Row, fields); Only(p, Row, Gone); AskJobs(p);
        for (int i = 1; i <= Medals; i++) p.Get(Medal, i);
        Rests(p, Leave);
        AskBar(p, ListBar, PvpResultWindow.BarWide, PvpResultWindow.ListHigh - 2 * PvpResultWindow.Arrow);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var ground = Frame(pics, Dialog);
        DrawPicture(back, ground, Vector2.Zero);
        for (int i = 0; i < ground.Texts.Count; i++)
            if (i == 0) One(back, ground.Texts[i], Words(PvpResultView.TitleKey), Vector2.Zero);
            else if (i <= PvpResultView.Heads.Length) One(back, ground.Texts[i], Words(PvpResultView.Heads[i - 1]), Vector2.Zero);
        if (view.Reward.Length == 0) return;
        var at = pics.PlaceOf(Dialog, Reward) ?? Vector2.Zero;
        var line = pics.Get(RewardPath);
        DrawPicture(back, line, at);
        if (view.RewardIcon.Length > 0) DrawImage(back, view.RewardIcon, at, IconSize, IconSize);
        Lines(back, Named(line, "m_rewardText"), view.Reward, at);
    }

    protected override Face? FaceOf(in Place p) => (PvpResultSpot)p.Part == PvpResultSpot.Leave ? new(Leave, PvpResultView.CloseKey) { Most = LeaveLetters } : null;

    protected override void DrawRow(int list, int index, RowView v)
    {
        var r = view.Rows[index];
        var l = v.Under;
        if (view.Ended && r.Place is >= 1 and <= Medals) DrawPicture(l, pics.Get(Medal, r.Place), pics.PlaceOf(Row, "m_rankMedal") ?? Vector2.Zero);
        Cell(l, Row, "m_rankText", r.Rank, r);
        DrawJob(l, Row, r, Vector2.Zero);
        Cell(l, Row, NameField, r.Name, r);
        Cell(l, Row, "m_score", PvpResultView.Said(r.Score), r);
        Cell(l, Row, "m_kill", PvpResultView.Said(r.Kill), r);
        Cell(l, Row, "m_death", PvpResultView.Said(r.Death), r);
        Cell(l, Row, "m_damage", PvpResultView.Said(r.Damage), r);
        if (r.Icon.Length > 0)
        {
            DrawImage(l, r.Icon, pics.PlaceOf(Row, "m_rewardIcon") ?? Vector2.Zero, SmallIcon, SmallIcon);
            if (r.Reward > 0) Cell(l, Row, "m_rewardCount", PvpResultView.Times(r.Reward), r);
        }
        DrawGone(v.Over, Row, r);
    }
}
