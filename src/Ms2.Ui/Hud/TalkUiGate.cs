using Ms2.Formats.Text;
using Ms2.Ui.Guide;

namespace Ms2.Ui.Hud;

/// <summary>
/// The talk ui checks of UITalkManager::FUN_141b1fcf0 (uitalkcinematic.cpp:1419-1426) for the dialog of the npc's
/// <see cref="NpcTalkUi.UiIdOf"/>: when it is not 0, CUIService::FUN_141adc7f0 (uiservice.cpp:1639) asks that dialog's
/// vfunc_73 (a dialog that is not registered answers 0 too) and a 0 ends the talk start; the shop dialog 0x4e3b is then
/// closed (RequestCloseDialog) before the talk goes on. The state the checks read comes from the hooks the HUD fills.
/// </summary>
public sealed class TalkUiGate
{
    /// <summary>CContentShutdown::Content of UIStoreDialog::vfunc_73 (uistatuseventlistener.cpp:563) and UIBlackMarketDialog::vfunc_73 (uiblackmarketdialog.cpp:154).</summary>
    public const int StoreContent = 0xc, BlackMarketContent = 7;

    /// <summary>The notice of a shut down content (FUN_141275260(0x2f7, 1, 1)) and the box of a bank that is open (FUN_140d73bc0(0x9e, 0, 0, "")).</summary>
    public const int ShutdownNotice = 0x2f7, StoreOpenBox = 0x9e;

    /// <summary>The key of the black market's notice for a dead player (GetStringCommonByKey, uiblackmarketdialog.cpp:160).</summary>
    public const string DeadKey = "s_blackmarket_error_not_useable_by_dead";

    /// <summary>The dialog's GetTypeName (what UIDialog::vfunc_73's IsDialogLimited looks the dialog up by; uishopdialog.cpp:608,
    /// uistatuseventlistener.cpp:486, uimaillistdialog.cpp:1370, uiblackmarketdialog.cpp:117, uibirthdaycarddialog.cpp:65,
    /// unit_140bf60f0_uialliancequestdialog.cpp:257); null for an id with no talk dialog. The shop, mail send, birthday card and
    /// alliance quest dialogs keep UIDialog's vfunc_73 and vfunc_75 in their vftables (0x141925040, 0x141925120).</summary>
    public static string TypeNameOf(int uiId) => uiId switch
    {
        Shop.ShopController.UiId => "ShopDialog",
        StoreDialogController.UiId => "StoreDialog",
        NpcTalkUi.MailSendId => "MailSendDialog",
        NpcTalkUi.BlackMarketId => "BlackMarketDialog",
        NpcTalkUi.BirthdayId => "BirthdayCardDialog",
        NpcTalkUi.FameId => "AllianceQuestDialog",
        _ => null,
    };

    /// <summary>GuideManager::IsDialogLimited by the type name (<see cref="GuideManager.RefusesDialogOpen"/>).</summary>
    public Func<string, bool> DialogLimited = GuideManager.RefusesDialogOpen;
    /// <summary>CContentShutdown::Get(content). STILL-OPEN: no content shutdown state is kept, so nothing is shut down.</summary>
    public Func<int, bool> ContentShutdown = _ => false;
    /// <summary>The bank dialog is open (UIStoreDialog::CanUse without its talking test: a running talk ended the start before).</summary>
    public Func<bool> StoreOpen = () => false;
    /// <summary>The own player is dead (IsDead of the local player).</summary>
    public Func<bool> OwnDead = () => false;
    /// <summary>A system notice of the common string key (FUN_141275260(id, 1, 1)).</summary>
    public Action<string> Notice = _ => { };
    /// <summary>A message box of the common string id (FUN_140d73bc0(id, 0, 0, "")).</summary>
    public Action<int> Box = _ => { };
    /// <summary>RequestCloseDialog(id).</summary>
    public Action<int> CloseDialog = _ => { };

    /// <summary>The checks, then the close of the shop: false ends the talk start (the refusal has shown its notice or box).</summary>
    public bool Start(int uiId)
    {
        if (uiId != 0 && !Allows(uiId)) return false;
        if (uiId == Shop.ShopController.UiId) CloseDialog(uiId);
        return true;
    }

    /// <summary>The dialog's vfunc_73 (UIStoreDialog's and UIBlackMarketDialog's own, else UIDialog's), 1 as true.</summary>
    public bool Allows(int uiId)
    {
        switch (uiId)
        {
            case StoreDialogController.UiId:
                if (ContentShutdown(StoreContent)) { Notice(CommonStringIds.Key(ShutdownNotice)); return false; }
                if (StoreOpen()) { Box(StoreOpenBox); return false; }
                break;
            case NpcTalkUi.BlackMarketId:
                if (ContentShutdown(BlackMarketContent)) { Notice(CommonStringIds.Key(ShutdownNotice)); return false; }
                if (OwnDead()) { Notice(DeadKey); return false; }
                break;
        }
        return BaseAllows(uiId);
    }

    /// <summary>UIDialog::vfunc_73 (uidialog.cpp:666-692): a dialog a guide event holds shut shows notice 0x88b. The tutorial half
    /// never applies (the dialogs' flag FUN_141926960 is set by default), and DAT_143af62dc (dialogs blocked) has no state here.</summary>
    bool BaseAllows(int uiId)
    {
        if (TypeNameOf(uiId) is not { } name || !DialogLimited(name)) return true;
        Notice(GuideManager.DialogLimitNotice);
        return false;
    }
}
