using System;
using System.Linq;
using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The wedding planner's booking wizard (UIWeddingHallReservationDialog, 0x4f8d). An NPC talk action "WeddingHallReservationDialog" opens it
/// (uitalkcinematic.cpp:1229): the planner of the talk names the package (WeddingTable::FindPackageByPlanner, none ends the action) and the
/// action's argument the mode. The partner's reservation, cancel and change requests (WeddingManager modes 0xD, 0x10, 0x11, 0x14) ask a
/// Yes/No box answered with the answer modes; the outcome packets (0xF, 0x13, 0x16) show notices.
/// </summary>
public partial class HudScene
{
    WeddingHallReservationDialogController weddingResv;
    MovieDialog weddingResvMovie;
    /// <summary>m_nPackage / m_nMode of the dialog, which the talk action sets before OpenOrQueueDialog.</summary>
    int weddingResvPackage, weddingResvMode;

    bool WeddingResvOpen => weddingResv != null && !weddingResv.IsClosed && weddingResvMovie != null;

    /// <summary>The action's pre-open step (:1229-1244): the planner's package (no package ends the action) and the mode argument.</summary>
    bool PrepareWeddingReservation(string argument)
    {
        if (Wedding() is not { } world) return false;
        if (!WeddingHallReservationDialogController.TryPrepare(WeddingHallsOf(world), world.TalkNpc(), argument, out int package, out int mode)) return false;
        // for the next opening: an open dialog keeps its own, a booking whose mode turned under it would send a change, which asks for no bill
        weddingResvPackage = package;
        weddingResvMode = mode;
        return true;
    }

    void OpenWeddingReservation()
    {
        if (Wedding() is not { } world) { GD.Print("wedding reservation: needs the live session"); return; }
        if (WeddingResvOpen) return;
        if (GuideRefusesOpen("WeddingHallReservationDialog")) return;
        if (weddingResvMovie != null) { weddingResvMovie.Host.Unload(); weddingResvMovie.QueueFree(); weddingResvMovie = null; }
        if (weddingResv == null)
        {
            weddingResv = new WeddingHallReservationDialogController
            {
                LowerCutGlobalY = () => World.NpcTalk.Current?.LowerCutGlobalY ?? -1,
                IllustGlobalX = () => World.NpcTalk.Current?.IllustGlobalX ?? -1,
                HallName = id => hudModel.Tables.MapName(id) ?? "",
                Notice = SystemNoticeText,
                ShowError = WeddingShowError,
            };
            weddingResv.Unloaded += () =>
            {
                if (formChanges) return;
                weddingResvMovie?.Host.Unload(); weddingResvMovie?.QueueFree(); weddingResvMovie = null;
            };
        }
        var c = weddingResv;
        c.Manager = world.Manager;
        c.Halls = WeddingHallsOf(world);
        c.Table = WeddingTableOf(world);
        c.Now = world.Now;
        c.CharacterId = world.CharacterId;
        c.World = world.Server;
        c.InField = world.InField;
        c.Portrait = world.Portrait;
        c.Send = world.Send;
        c.EndTalk = world.EndTalk;
        c.HasCoupon = world.HasCoupon;
        c.ShowBill = world.ShowBill;
        c.CloseBill = () => { if (BillOpen && billDialog.Data?.ShopKind == 3) billDialog.Close(); };
        c.Package = weddingResvPackage;
        c.Mode = weddingResvMode;
        weddingResvMovie = NewWeddingBookingView();
        uiRoot.AddChild(weddingResvMovie);
    }

    /// <summary>The manager's reservation requests and notices of one wedding packet (called by the wedding watcher).</summary>
    void WeddingReservationPacket(WeddingPacket m)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var r = new WeddingReservationRequests
        {
            Manager = live.Wedding,
            Halls = hudModel.Tables.WeddingHalls,
            CharacterId = () => live.CharacterId,
            ShownName = name => hudModel.ShownName(name),
            Str = key => hudModel.Tables.Common(key) ?? "",
            StrById = id => hudModel.Tables.Common(id) ?? "",
            HallName = id => hudModel.Tables.MapName(id) ?? "",
        };
        r.Show(m, text => ChatLog.AddSystemLine(text, TalkKind.SystemNotice), () => EnsureWeddingFlow()?.CloseWaitingBox(), MessageBoxQueue.Show, live.SendBirthdayWedding);
    }

    // the live run's steps
    internal bool WeddingReservationOpenScripted(string mode)
    {
        if (WeddingResvOpen) return true;
        if (!PrepareWeddingReservation(mode)) return false;
        OpenWeddingReservation();
        return WeddingResvOpen;
    }
    internal string WeddingReservationState => weddingResv == null ? "none"
        : $"mode={weddingResv.Mode} pkg={weddingResv.Package} tab={weddingResv.Tab} page={weddingResv.CurrentPage} hall={weddingResv.Hall} time={weddingResv.Time}";
}
