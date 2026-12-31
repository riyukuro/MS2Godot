using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Quest;
using Ms2.Ui.Hud;

namespace Ms2Godot.Tests;

/// <summary>The windows of a wedding over a server that is the check itself (<see cref="WeddingStock"/>).</summary>
abstract class WeddingCase : TableCase
{
    protected WeddingStock Stock;
    protected virtual byte State => 1;

    public override void Prepare() { }
    /// <summary>The server of the last opening is gone with what it was told.</summary>
    protected void Meet()
    {
        Stock = new WeddingStock(Model.Tables, State);
        D.Set("offlineWedding", Stock.World);
        Fill();
    }
    protected virtual void Fill() { }
    public override void PutBack() => D.Set("offlineWedding", null);
    protected int[] Halls => Stock.Halls.HallsOf(Stock.Package).Select(h => h.Key).ToArray();
}

/// <summary>The married couple's window with its messages, missions and skills.</summary>
sealed class WedCoupleCase : WeddingCase
{
    public override string MovieField => "weddingMovie";
    public override string ControllerField => "weddingSide";
    protected override byte State => 2;
    /// <summary>The wedding missions the files have.</summary>
    int[] Missions => Quests.Quests.Where(q => q.Type == 10).Select(q => q.Id).Order().Take(8).ToArray();
    protected override void Fill() => D.Set("progressQuests", WeddingStock.Missions(Quests, Missions));
    public override void PutBack() { base.PutBack(); D.Set("progressQuests", null); }
    public override void Open() { Meet(); D.Call("OpenWedding"); }

    public override async Task Pictures()
    {
        var c = (WeddingDialogController)Controller;
        Godot.GD.Print($"wedding data: missions {string.Join(",", Missions)}; skills {string.Join(" ", Stock.Table.Skills)}; grades {string.Join(",", Enumerable.Range(1, Stock.Table.MaxGrade).Select(Stock.Table.ExpValue))}");
        await D.Look("open");
    }
}

/// <summary>The history of the couple's affinity.</summary>
sealed class WedHistoryCase : WeddingCase
{
    public override string MovieField => "weddingAffinityMovie";
    public override string ControllerField => "weddingAffinitySide";
    protected override byte State => 2;
    public override void Open() { Meet(); D.Call("ToggleWeddingAffinity"); }
    public override Task Pictures() => D.Look("open");
}

/// <summary>The weddings the player is invited to.</summary>
sealed class WedHallsCase : WeddingCase
{
    public override string MovieField => "weddingHallListMovie";
    public override string ControllerField => "weddingHallList";
    protected override void Fill() => Stock.Invitations(3, 7);
    public override void Open() { Meet(); D.Call("OpenWeddingHallList"); }
    public override Task Pictures() => D.Look("open");
}

/// <summary>The card a couple invites with.</summary>
sealed class WedCardCase : WeddingCase
{
    public override string MovieField => "weddingInvitationMovie";
    public override string ControllerField => "weddingInvitation";
    protected override void Fill() { Stock.Book(Halls[0], 30, 4); Stock.People(14, 9); }
    public override void Open() { Meet(); D.Call("OpenWeddingInvitation"); }
    public override Task Pictures() => D.Look("open");
}

/// <summary>The choice of guests from friends, guild and others.</summary>
sealed class WedGuestsCase : WeddingCase
{
    public override string MovieField => "weddingGuestMovie";
    public override string ControllerField => "weddingGuest";
    protected override void Fill() { Stock.Book(Halls[0], 30, 4); Stock.People(14, 9); }
    public override void Open() { Meet(); D.Call("ToggleWeddingGuest"); }
    public override Task Pictures() => D.Look("open");
}

/// <summary>The planner's booking of a hall.</summary>
sealed class WedBookingCase : WeddingCase
{
    public override string MovieField => "weddingResvMovie";
    public override string ControllerField => "weddingResv";
    public override void Open() => Open(0);
    void Open(int mode)
    {
        Meet();
        D.Set("weddingResvPackage", Stock.Package);
        D.Set("weddingResvMode", mode);
        D.Call("OpenWeddingReservation");
    }
    public override Task Pictures() => D.Look("open");
}
