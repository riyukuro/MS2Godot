using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// WorldMapManager::BuildNpcRewardPreview (@0x141b99dc0, worldmapmanager.cpp:1133-1166), the reward items a boss tooltip carries: the
/// world map's boss icon (GetBossIconTooltip), the minimap's boss npc (UIMinimapEntityProxy::vfunc_5) and the level-up guide's boss
/// row (BuildBossTooltip) call it on their tooltip object.
/// </summary>
public static class NpcRewardPreview
{
    /// <summary>The feature it needs (IsFeatureEnabled(0x1a), the dungeon room one).</summary>
    public const int Feature = 0x1a;
    /// <summary>The click hint it sets (GetStringCommon(0x764)).</summary>
    public const int EnableLClickCommon = 0x764;

    /// <summary>
    /// The members the call adds, null when it returns early (the feature off, no local player, or no GetBoss row for the npc): "reward",
    /// an object that holds "previewItems" only when the player has valid items (RewardPreviewInfo::GetValid: job group and level, the
    /// data's order), one {itemGrade: the entry's grade, itemSkin: the data's HasSkinType, iconPath: the data's icon} per item whose data
    /// exists; and "enableLClick", common 0x764. An empty reward object is still set.
    /// </summary>
    public static Dictionary<string, object> Build(UiModel model, int npc)
    {
        if (model == null || !model.IsFeatureEnabled(Feature) || !model.HasLocalPlayer) return null;
        return model.Tables.RewardPreviews.GetBoss(npc) is { } preview ? Build(model, preview) : null;
    }

    /// <summary><see cref="Build(UiModel, int)"/> past its early returns, over the npc's GetBoss row.</summary>
    internal static Dictionary<string, object> Build(UiModel model, IReadOnlyList<RewardPreviewItem> preview)
    {
        var tables = model.Tables;
        var reward = new Dictionary<string, object>();
        var valid = RewardPreviewTable.GetValid(preview, model.Player.JobGroup, model.Player.Level);
        if (valid.Count > 0)
        {
            var array = new List<object>();
            reward["previewItems"] = array;
            foreach (var e in valid)
            {
                if (tables.Items.Get(e.ItemId) is not { } data) continue;
                array.Add(new Dictionary<string, object>
                {
                    ["itemGrade"] = e.Rank,
                    ["itemSkin"] = data.HasSkinType,
                    ["iconPath"] = data.IconPath,      // FUN_14016a730(GetIconPath(), 0): the path as wide text
                });
            }
        }
        return new Dictionary<string, object>
        {
            ["reward"] = reward,
            ["enableLClick"] = tables.Common(EnableLClickCommon) ?? "",
        };
    }

    /// <summary>The call on a tooltip map: <see cref="Build"/>'s members copied in (nothing when it returns early).</summary>
    public static void Apply(UiModel model, int npc, IDictionary<string, object> tip)
    {
        if (tip == null || Build(model, npc) is not { } members) return;
        foreach (var (k, v) in members) tip[k] = v;
    }
}
