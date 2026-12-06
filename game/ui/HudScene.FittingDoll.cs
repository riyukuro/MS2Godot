using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The fitting doll window, UIFittingDollDialog (0x4e77, movie uifittingdolldialog) as <see cref="FittingDollDialogController"/>.
/// It opens from the action key on a doll (actionkeyobject.cpp:2167); the doll entity is not ported, so only
/// <see cref="OpenFittingDoll"/> opens it, with the doll's view. The FittingDoll messages (CSceneStateGame::OnFittingDoll
/// @0x14172b350) reach the open window: equip / unequip (modes 6, 7) set DAT_143af25f8, the doll's result (mode 0xb) is the
/// window's notice (FUN_14121b840), the pose results 0x17 / 0x18 (mode 8, feature 0xd4) are common string boxes.
/// </summary>
public partial class HudScene
{
    FittingDollDialogController fittingDoll;
    MovieDialog fittingDollMovie;
    System.Action unwatchFittingDoll;

    bool FittingDollOpen => fittingDoll != null && !fittingDoll.IsClosed;

    /// <summary>Opens the window for a doll (UIFittingDollDialog, OpenDialog 0x4e77 with DAT_143af25f0 = the doll id).</summary>
    public void OpenFittingDoll(long dollId, System.Func<long, FittingDollView> doll)
    {
        if (FittingDollOpen) { fittingDoll.Close(); return; }
        if (fittingDollMovie != null) { fittingDollMovie.Host.Unload(); fittingDollMovie.QueueFree(); fittingDollMovie = null; }
        WatchFittingDoll();
        var c = new FittingDollDialogController
        {
            DollId = dollId,
            Doll = doll,
            Send = p =>
            {
                if (Ms2Godot.Net.LiveSession.Instance is { } l) l.SendFittingDoll(p);
                else GD.Print($"fitting doll: {p.GetType().Name} not sent (offline)");
            },
            HasPlayer = () => GetTree().GetFirstNodeInGroup(Player.Group) is Player,
            ShowNotice = FittingDollNoticeShown,
        };
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        c.Unloaded += () =>
        {
            m.Host.Unload();
            m.QueueFree();
            if (fittingDollMovie == m) fittingDollMovie = null;
        };
        fittingDoll = c; fittingDollMovie = m;
        uiRoot.AddChild(m);
    }

    /// <summary>FUN_14121b840: the system notice (FUN_141275260 by string id, FUN_1412752d0 by key). STILL-OPEN: the result
    /// parameter of the default text 0x85e (Unk_FdMessage's argument) is not put into the text.</summary>
    void FittingDollNoticeShown(FittingDollNotice n)
    {
        if (n.Key != null) SystemNotice(n.Key);
        else SystemNoticeId(n.StringId);
    }

    void SystemNoticeId(int id)
    {
        string text = hudModel.Tables.Common(id);
        if (string.IsNullOrEmpty(text) || SystemText == null) return;
        systemNotices++; lastSystemNotice = text;
        SystemText.ShowMessage(text, SystemTextController.Warning, 0);
        ChatLog.AddSystemLine(text, TalkKind.SystemNotice);
    }

    void WatchFittingDoll()
    {
        if (unwatchFittingDoll != null || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        void On(FittingDollMessage m)
        {
            switch (m)
            {
                case FittingDollMessage.Equip or FittingDollMessage.Unequip:
                    if (FittingDollOpen) fittingDoll.EquipmentChanged = true;   // DAT_143af25f8 = 1 (modes 6 and 7)
                    break;
                case FittingDollMessage.Notice n:
                    FittingDollNoticeShown(FittingDollNotice.For(n.Id));   // mode 0xb: FUN_14121b840
                    break;
                case FittingDollMessage.Pose { Result: 0x17 or 0x18 } p when hudModel.IsFeatureEnabled(0xd4):
                    MessageBoxQueue.ShowCommon(p.Result == 0x17 ? 0x86c : 0x86d, 0, null, "");   // FUN_140d73bc0(id, 0, 0, "")
                    break;
            }
        }
        live.FittingDollReceived += On;
        unwatchFittingDoll = () => { live.FittingDollReceived -= On; unwatchFittingDoll = null; };
    }
}
