using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The minimap's boss tooltip reward (BuildNpcRewardPreview, worldmapmanager.cpp:1133-1166) on a model made the way the
/// HUD makes the minimap's: over the HUD's model, so the one local player (WorldService::GetLocalPlayer) is the same.</summary>
public partial class HudTests
{
    [Test, GameData]
    public void MinimapBossTooltipCarriesItsRewardOnTheHudShapedModel()
    {
        var hud = Model();
        hud.HasLocalPlayer = true;
        int npc = hud.Tables.RewardPreviews.BossIds.FirstOrDefault();
        if (npc == 0) Assert.Ignore("no boss reward preview in this data");
        var first = hud.Tables.RewardPreviews.GetBoss(npc).First();
        hud.Player.JobGroup = first.ReqJobs.Count > 0 ? first.ReqJobs[0] : 1;
        hud.Player.Level = Math.Max(1, first.ReqLevelLow);
        hud.Features.Add(NpcRewardPreview.Feature);
        var model = new UiModel(hud.Tables, hud) { Keys = hud.Keys };      // HudScene.NewModel(hudModel)
        UiFixture.Apply(model);
        model.Features.Add(NpcRewardPreview.Feature);
        var (c, h) = NpcMinimap(model: model);
        Assert.That((model.HasLocalPlayer, model.IsFeatureEnabled(NpcRewardPreview.Feature), c.Model == model), Is.EqualTo((true, true, true)), "the dialog's model");
        c.AddNpc(FieldNpc(1, new Ms2.Formats.World.NpcRow { Id = npc, Class = 4, Level = 50 }, () => default));
        var tip = c.Npcs[0].UserFunction(new object[] { "tooltip" }) as AsObject;
        Assert.That(h.Get(tip, "reward"), Is.Not.Null.And.Not.EqualTo(Undefined.Value), "the boss tooltip's reward");
        Assert.That(h.Get(tip, "enableLClick"), Is.EqualTo(model.Tables.Common(NpcRewardPreview.EnableLClickCommon) ?? ""));
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
