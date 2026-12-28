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

    int bossRewardAsked;     // which press the window is being prepared for: a later one, or a close, ends the wait of an earlier one

    /// <summary>Items whose data no window has read yet are read on a worker first, as the shop does with its goods: on the Korean data a boss's
    /// rewards come from several large files, and read in the window's first frame they took it to 50 ms and more.</summary>
    async void OpenBossRewardPreview(int npc)
    {
        CloseBossRewardPreviewMovie();
        int asked = bossRewardAsked;
        var c = new BossRewardPreviewDialogController
        {
            Npcs = World.FieldContents.Npcs(assets.Packs),
            Previews = hudModel.Tables.RewardPreviews,
        };
        if (!c.SetNpcId(npc) || GuideRefusesOpen(BossRewardPreviewDialogController.Name)) return;
        var ids = c.ItemIds(hudModel);
        if (!Array.TrueForAll(ids, hudModel.Tables.Items.HasLoaded))
        {
            await hudModel.Tables.PrefetchItems(ids);     // it throws nothing: an unreadable row is left out as before
            if (asked != bossRewardAsked || !IsInstanceValid(this) || !IsInsideTree()) return;
        }
        c.Unloaded += CloseBossRewardPreviewMovie;
        bossRewardPreview = c;
        bossRewardPreviewMovie = NewPlainView(BossRewardLook(), c);
        GD.Print($"boss reward preview: npc {npc} items {c.Items.Count} load={bossRewardPreviewMovie.Loaded}");
        uiRoot.AddChild(bossRewardPreviewMovie);
    }

    void CloseBossRewardPreviewMovie()
    {
        bossRewardAsked++;
        bossRewardPreview = null;
        if (bossRewardPreviewMovie == null) return;
        var m = bossRewardPreviewMovie;
        bossRewardPreviewMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }
}
