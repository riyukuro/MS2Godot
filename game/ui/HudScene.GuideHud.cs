using System;
using System.Collections.Generic;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The guide's dialog reads over this HUD (<see cref="Ms2Godot.Net.IGuideHudState"/>): each condition's
/// CUIService::FindObject of the dialog's id, then the dialog's own getter. Set on the session with the guide's pane.
/// Also holds the guide's arrow position sources (kinds 7-12, uiguideeventarrow.cpp:582-587) and OpenDialog dispatch
/// (CGuideActionOpenDialog::vfunc_3, guideaction.cpp:377-392).
/// </summary>
public partial class HudScene : Ms2Godot.Net.IGuideHudState
{
    /// <summary>Unk_BreakDialog&lt;UIInventoryDialog&gt;(0x4e2d) and vfunc_55 == 0 (unit_1413a76f0.cpp:137-139): the open
    /// inventory's tab (m_194, the view's tab).</summary>
    public int? InventoryTab =>
        inventory != null && inventoryMovie != null && !inventory.IsClosed ? inventory.View.Tab : null;

    /// <summary>GetUIDialog&lt;UIMasteryDialog&gt;(0x4f1e): the controller, built with the HUD; its getter answers -1 without the movie.</summary>
    public int? MasteryMainTab => mastery?.MainTabIndex();
    public int? MasterySubTab => mastery?.SubTabIndex();

    /// <summary>FindGameMenuDialog(0x4e28) (unit_1413a9df0_2.cpp:521): the HUD's game menu, an always-on dialog.</summary>
    public bool? MenuExpanded(string name) => gameMenu?.IsMenuExpanded(name);

    /// <summary>CItemData's type and HasCubeTextureMesh, as the inventory's arrows read them (<see cref="GuideInventoryOf"/>).</summary>
    public int ItemType(int itemId) => hudModel?.Tables.Items.Get(itemId)?.Type ?? 0;
    public bool ItemHasCubeTextureMesh(int itemId) => hudModel?.Tables.Items.Get(itemId)?.HasCubeTextureMesh ?? false;
    public string ItemFunctionScripted(int itemId) => hudModel?.Tables.Items.Get(itemId)?.FunctionName ?? "";

    // ---- guide arrow kinds 7-12 (uiguideeventarrow.cpp:582-587, :781-871) -----------------------------------------------

    /// <summary>GetMinimapMarkerPosition (@0x14195eee0, uiguideeventarrow.cpp:796-816): kind 7 player, kind 8 portal id.</summary>
    (double X, double Y)? GuideMinimapMarkerPos(int kind, int portalId) => minimapSide?.GuideMarkerPosition(kind, portalId);

    /// <summary>GetHouseMarkPosition (@0x14195f270, uiguideeventarrow.cpp:819-834): mark world pos projected at UI scale without pitch shift.</summary>
    (double X, double Y)? GuideHouseMarkPos(int group)
    {
        if (houseMark?.FindPosition(group) is not { } pos) return null;
        return ProjectActionTarget(pos) is { } pt ? (pt.X, pt.Y) : null;
    }

    /// <summary>GetPartyDialogPosition (@0x14195f3a0, uiguideeventarrow.cpp:837-848) -> UIPartyDialog::FUN_141a75680.</summary>
    (double X, double Y)? GuidePartyCameraPos() => party?.GuideCameraButtonPosition();

    /// <summary>GetMessengerTargetPosition (@0x14195f530, uiguideeventarrow.cpp:851-860): UIMessengerBrowser::GetFirstWindow root.</summary>
    GuideNode GuideMessengerFirstWindow() =>
        ChatLog?.Windows is { Count: > 0 } w ? GuideControllerDialog.Of(w[0])?.Root : null;

    /// <summary>GetCubeTypePosition (@0x14195f5a0, uiguideeventarrow.cpp:863-871): UIUGCCubePaletteDialog::GetCubeTypeRowPosition.</summary>
    (double X, double Y)? GuideCubeTypeRowPos(int typeId) => cubePalette?.GetCubeTypeRowPosition(typeId);

    // ---- guide OpenDialog (CGuideActionOpenDialog::vfunc_3 @0x141383070, guideaction.cpp:377-392) ----------------------

    static readonly Dictionary<int, string> GuideDialogNamesById = new()
    {
        [0x2711] = "MyInfoDialog",
        [0x4e21] = "SystemMenuDialog",
        [0x4e2d] = "InventoryDialog",
        [0x4e3e] = "QuestDialog",
        [0x4e42] = "WorldMapDialog",
        [0x4e49] = "MailListDialog",
        [0x4e4d] = "CommunityDialog",
        [0x4e73] = "AchieveDialog",
        [0x4e7a] = "DynamicAction",
        [0x4e85] = "ConstructHelpDialog",
        [0x4e97] = "BlackMarketDialog",
        [0x4ec1] = "MeratMarketDialog",
        [0x4ed8] = "HomeInfoDialog",
        [0x4ef3] = "GameOptionDialog",
        [0x4ef6] = "SkillCompactControl",
        [0x4efa] = "LevelUpGuideDialog",
        [0x4f0b] = "GameDictionaryDialog",
        [0x4f18] = "LearningQuestDialog",
        [0x4f1c] = "DungeonSearchDialog",
        [0x4f1e] = "MasteryDialog",
        [0x4f24] = "GameRankingDialog",
        [0x4f2d] = "SkillBookTreeDialog",
        [0x4f2f] = "LevelUpPackageDialog",
        [0x4f67] = "AdventureLevelDialog",
        [0x4f80] = "ChatEmoticonDialog",
        [0x4f84] = "DungeonControlCenter",
        [0x4f87] = "AdventureLevelOldDialog",
        [GuildDialogController.UiId] = "GuildDialog",
        [ClubDialogController.UiId] = "ClubDialog",
        [PartySearchDialogController.UiId] = "PartySearchDialog",
        [LapenshardSystemController.UiId] = "LapenshardSystemDialog",
        [GameMenuController.CharacterAbilityUiId] = "CharacterAbilityDialog",
        [BeautyListDialogController.UiId] = "BeautyListDialog",
        [ChangeJobDialogController.UiId] = "ChangeJobDialog",
        [DailyMissionController.UiId] = "DailyMissionDialog",
        [WeddingDialogController.UiId] = "WeddingDialog",
        [QuestPostBoxDialogController.UiId] = "QuestPostBoxDialog",
        [ArcadeMainDialogController.UiId] = "ArcadeMainDialog",
        [PetSystemDialogController.UiId] = "PetSystemDialog",
        [ClosetDialogController.UiId] = "ClosetDialog",
        [0x4ee6] = "FishingBookDialog",
        [KeySettingSelectController.UiId] = "KeySettingSelectDialog",
        [KeyboardGuideDialogController.UiId] = "KeyboardGuideDialog",
    };

    static readonly Dictionary<string, int> GuideDialogIdsByName = BuildGuideDialogIdsByName();

    static Dictionary<string, int> BuildGuideDialogIdsByName()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in GuideDialogNamesById) map[kv.Value] = kv.Key;
        map["SkillBookTreeDialog_jobchange01"] = 0x4f2d;
        return map;
    }

    /// <summary>CUIService::OpenDialog(id) for CGuideActionOpenDialog: opens only when currently closed.</summary>
    void OpenGuideDialogById(int id)
    {
        if (FindGuideDialogOf(id) is { IsOpen: true }) return;
        switch (id)
        {
            case 0x4ef3: OpenGameOption(0); return;
            case 0x4f18: OpenLearningQuest(); return;
            case 0x4f1c: OpenDungeonSearch(); return;
            case 0x4f84: OpenDungeonControlCenter(); return;
            case 0x4ed8: OpenHomeInfo(); return;
            case 0x4e85: SetConstructHelp(true); return;
            case ClosetDialogController.UiId: ToggleCloset(); return;
            case 0x4ee6: OpenFishingBook(); return;
            case KeySettingSelectController.UiId: OpenKeySettingSelect(); return;
            case KeyboardGuideDialogController.UiId: OpenKeyboardGuide(); return;
            default: GameMenuToggle(id); return;
        }
    }

    /// <summary>CGuideActionOpenDialog::vfunc_3 (@0x141383070, guideaction.cpp:385-390): opens a closed dialog by type name.</summary>
    void OpenGuideDialogByName(string name)
    {
        if (string.IsNullOrEmpty(name) || FindGuideDialog(name) is { IsOpen: true }) return;
        if (GuideDialogIdsByName.TryGetValue(name, out int id)) OpenGuideDialogById(id);
    }
}
