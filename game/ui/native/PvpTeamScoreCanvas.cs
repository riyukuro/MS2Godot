using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The two teams' scores during a team battle, drawn natively: the picture of <see cref="PvpTeamScoreWindow"/>.</summary>
public sealed partial class PvpTeamScoreCanvas : PlacedCanvas
{
    public const string Movie = "uipvpteamscoredialog";
    const string Dialog = "pvp_team_score_dialog", RedBar = Dialog + "/m_redGague", BlueBar = Dialog + "/m_blueGague", Details = "export_btn_type_d";
    const double DetailsWide = 52;
    static readonly StringName NodeName = "PvpTeamScoreCanvas";

    readonly PvpTeamScoreView view;
    DrawLayer red, blue;

    public PvpTeamScoreCanvas(PvpTeamScoreWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        view = host.Window.View;
        Name = NodeName;
    }

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog); p.Get(RedBar); p.Get(BlueBar);
        Only(p, Dialog, "m_redText"); Only(p, Dialog, "m_blueText");
        AskStretched(p, Details, PvpTeamScoreWindow.ButtonWide / DetailsWide);
    }

    protected override void Make()
    {
        base.Make();
        red = Bar(RedBar, "m_redGague");
        blue = Bar(BlueBar, "m_blueGague");

        DrawLayer Bar(string symbol, string child)
        {
            var layer = NewLayer(inside: Back);
            RenderingServer.CanvasItemSetClip(layer.Id, true);
            DrawPicture(layer, pics.Get(symbol), pics.PlaceOf(Dialog, child) ?? Vector2.Zero);
            return layer;
        }
    }

    /// <summary>A score only moves the line where its gauge is cut; the picture stays.</summary>
    protected override void FillMore(PlacedMarks marks)
    {
        if ((marks & PlacedMarks.Content) == 0) return;
        float a = (float)(PvpTeamScoreWindow.BarWide * PvpTeamScoreView.ShareOf(view.Red)), b = (float)(PvpTeamScoreWindow.BarWide * PvpTeamScoreView.ShareOf(view.Blue));
        Cut(red, (float)(PvpTeamScoreWindow.RedX + PvpTeamScoreWindow.BarWide) - a, a);
        Cut(blue, (float)PvpTeamScoreWindow.BlueX, b);

        static void Cut(DrawLayer bar, float from, float wide)
        {
            RenderingServer.CanvasItemSetCustomRect(bar.Id, true, new Rect2(from, (float)PvpTeamScoreWindow.BarY, wide, (float)PvpTeamScoreWindow.BarHigh));
            RenderingServer.CanvasItemSetVisible(bar.Id, wide > 0);
        }
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        One(front, Dialog, "m_redText", PvpResultView.Said(view.Red), Vector2.Zero);
        One(front, Dialog, "m_blueText", PvpResultView.Said(view.Blue), Vector2.Zero);
    }

    protected override Face? FaceOf(in Place p) => (PvpTeamScoreSpot)p.Part == PvpTeamScoreSpot.Result ? new(Details, PvpTeamScoreView.ListKey) { Wide = DetailsWide, Most = 70 } : null;
}
