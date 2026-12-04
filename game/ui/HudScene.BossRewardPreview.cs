using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIBossRewardPreviewDialog (0x4efb, <see cref="BossRewardPreviewDialogController"/>), opened by a boss icon on the world map
/// (uiworldmapdialog.cpp OnBoss) and by a click on a boss npc mark on the minimap (uiminimapentity.cpp:490-505, the npc proxy's
/// vfunc_3): RequestCloseDialog(0x4efb) always, then SetNpcId (@0x140f25ad0), then OpenDialog when SetNpcId took the npc.
/// </summary>
public partial class HudScene
{
    BossRewardPreviewDialogController bossRewardPreview;
    MovieDialog bossRewardPreviewMovie;

    void OpenBossRewardPreview(int npc)
    {
        CloseBossRewardPreviewMovie();
        var c = new BossRewardPreviewDialogController
        {
            Npcs = World.FieldContents.Npcs(assets.Packs),
            Previews = hudModel.Tables.RewardPreviews,
        };
        if (!c.SetNpcId(npc) || GuideRefusesOpen(BossRewardPreviewDialogController.Name)) return;
        c.Unloaded += CloseBossRewardPreviewMovie;
        bossRewardPreview = c;
        bossRewardPreviewMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"boss reward preview: npc {npc} items {c.Items.Count} load={bossRewardPreviewMovie.Loaded}");
        uiRoot.AddChild(bossRewardPreviewMovie);
    }

    void CloseBossRewardPreviewMovie()
    {
        bossRewardPreview = null;
        if (bossRewardPreviewMovie == null) return;
        var m = bossRewardPreviewMovie;
        bossRewardPreviewMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }
}
