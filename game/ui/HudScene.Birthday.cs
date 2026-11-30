using System;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

public partial class HudScene
{
    BirthdayCardDialogController birthdayCard;     // from open until the close
    MovieDialog birthdayCardMovie;                 // the movie, from open until the unload
    bool birthdayWatched;
    Action unwatchBirthday;                        // WatchBirthday's handlers, removed as the HUD leaves the tree

    bool BirthdayCardOpen => birthdayCard != null && !birthdayCard.IsClosed;

    /// <summary>A birthday npc's talk without a script opens UIBirthdayCardDialog (CNpc::OpenTalkUi / CloseTalkUi of 0x4f55).</summary>
    void WatchBirthday()
    {
        if (birthdayWatched || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        birthdayWatched = true;
        Action<int> talkOpen = id => { if (id == BirthdayCardDialogController.UiId) OpenBirthdayCard(live); };
        Action<int> talkClose = id => { if (id == BirthdayCardDialogController.UiId && BirthdayCardOpen) birthdayCard.Close(); };
        live.TalkUiOpen += talkOpen;
        live.TalkUiClose += talkClose;
        unwatchBirthday = () =>
        {
            live.TalkUiOpen -= talkOpen;
            live.TalkUiClose -= talkClose;
            birthdayWatched = false;
        };
    }

    void OpenBirthdayCard(Ms2Godot.Net.LiveSession live)
    {
        if (BirthdayCardOpen || GuideRefusesOpen("BirthdayCardDialog")) return;
        if (birthdayCardMovie != null) { birthdayCardMovie.Host.Unload(); birthdayCardMovie.QueueFree(); birthdayCardMovie = null; }
        var c = new BirthdayCardDialogController
        {
            Send = live.SendBirthdayWedding,
            LocalBirthday = () => live.Me?.User?.Birthday,
            ServerTime = () => live.ServerTime,
            PlaySound = live.PlayBirthdaySound,
            PlayerTalking = () => live.IsTalking(),
            SendNpcTalkEnd = live.EndTalk,
        };
        c.Unloaded += () => { birthdayCardMovie?.Host.Unload(); birthdayCardMovie?.QueueFree(); birthdayCardMovie = null; };
        birthdayCard = c;
        birthdayCardMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"birthday: {c.TypeName} load={birthdayCardMovie.Loaded}");
        uiRoot.AddChild(birthdayCardMovie);
    }

    WeddingBillboardDialogController weddingBillboard;     // from open until the close
    MovieDialog weddingBillboardMovie;                     // the movie, from open until the unload

    bool WeddingBillboardOpen => weddingBillboard != null && !weddingBillboard.IsClosed;

    /// <summary>CUIService::OpenDialog(0x4f90) from a UI interact object named WeddingBillboardDialog: an open one stays. Returns its ui id, or 0.</summary>
    int OpenWeddingBillboard()
    {
        if (WeddingBillboardOpen) return WeddingBillboardDialogController.UiId;
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("wedding billboard: needs the live session"); return 0; }
        if (GuideRefusesOpen("WeddingBillboardDialog")) return 0;
        if (weddingBillboardMovie != null) { weddingBillboardMovie.Host.Unload(); weddingBillboardMovie.QueueFree(); weddingBillboardMovie = null; }
        var c = new WeddingBillboardDialogController
        {
            Send = live.SendBirthdayWedding,
            Halls = WeddingHallTable.Load(assets.Packs),
            LocalName = () => hudModel.HasLocalPlayer ? hudModel.Player.Name : null,
            HallName = id => hudModel.Tables.MapName(id) ?? "",
            Attend = sn => GD.Print($"wedding billboard: invitation for wedding {sn} is not ported"),     // WeddingManager::SendInvitation, STILL-OPEN
        };
        live.WeddingBillboardReceived += c.OnTickets;
        c.Unloaded += () =>
        {
            live.WeddingBillboardReceived -= c.OnTickets;
            weddingBillboardMovie?.Host.Unload(); weddingBillboardMovie?.QueueFree(); weddingBillboardMovie = null;
        };
        weddingBillboard = c;
        weddingBillboardMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"wedding billboard: load={weddingBillboardMovie.Loaded}");
        uiRoot.AddChild(weddingBillboardMovie);
        return WeddingBillboardOpen ? WeddingBillboardDialogController.UiId : 0;
    }

    // the live run's steps (LiveSession.BirthdayRuns.cs)
    internal bool BirthdayCardOpenScripted() { if (Ms2Godot.Net.LiveSession.Instance is { } l) OpenBirthdayCard(l); return BirthdayCardOpen; }
    internal bool BirthdayCardIsOpen => BirthdayCardOpen;
    internal string BirthdayCardState => birthdayCard == null ? "none" : $"loaded={birthdayCardMovie?.Loaded} month={birthdayCard.ShownMonth} closed={birthdayCard.IsClosed}";
    internal void BirthdayCardCloseScripted() { if (BirthdayCardOpen) birthdayCard.Close(); }
    internal bool WeddingBillboardOpenScripted() => OpenWeddingBillboard() != 0;
    internal string WeddingBillboardState => weddingBillboard == null ? "none" : $"loaded={weddingBillboardMovie?.Loaded} tickets={weddingBillboard.TicketCount} shown=[{string.Join(",", weddingBillboard.Shown)}] page={weddingBillboard.Page}";
    internal int WeddingBillboardTickets => weddingBillboard?.TicketCount ?? -1;
    internal void WeddingBillboardCloseScripted() { if (WeddingBillboardOpen) weddingBillboard.Close(); }
}
