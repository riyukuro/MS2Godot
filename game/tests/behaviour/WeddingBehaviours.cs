using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The windows of a wedding; their server (<see cref="WeddingStock"/>) answers when it is told to.</summary>
public abstract class WeddingBehaviour : PlacedBehaviour
{
    private protected WeddingStock Stock;
    /// <summary>1 promised, 2 married.</summary>
    protected virtual byte Couple => 1;
    public override ICollection<string> Done => new[] { "ShowBox" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "ProxyOf", "Now", "HasItem", "ProfilePath", "HallName", "Clock", "QuestionStands" };
    // a new question takes no Enter for a moment, by the clock of the PC
    public override bool Ready => MessageBoxQueue.Layer is not { InputGuarded: true };

    public override void Fresh()
    {
        Stock = new WeddingStock(Tables, Couple);
        Set("offlineWedding", Stock.World);
        Fill();
    }
    protected virtual void Fill() { }

    bool held;
    /// <summary>In a walk nothing is clicked while a part is held: it is let go again, over whatever lies there.</summary>
    protected string Hold(string press) { held = true; return press; }
    protected string Let(Random r)
    {
        if (!held) return null;
        if (r.Next(2) == 0) return "out";
        held = false;
        return "release";
    }
}

/// <summary>The married couple's window: the notes, the missions and the skills.</summary>
public sealed class WeddingCoupleBehaviour : WeddingBehaviour
{
    WeddingDialogController C => Field<WeddingDialogController>("weddingSide");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingSpot);
    protected override byte Couple => 2;
    QuestShotState journal;
    int[] missions;

    protected override void Fill()
    {
        var quests = Field<UiModel>("hudModel").Quests;
        missions = quests.Quests.Where(q => q.Type == 10).Select(q => q.Id).Order().Take(8).ToArray();
        Set("progressQuests", journal = WeddingStock.Missions(quests, missions));
        if (C != null) C.Tab = 0;      // the last page is kept from opening to opening
    }

    public override void Open() => Call("OpenWedding");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    /// <summary>The heart on the gauge beats all the time, at another moment in each.</summary>
    public override IEnumerable<WindowPart> Parts => C?.Native is not { } v ? base.Parts
        : base.Parts.Append(new("heart", -1, WeddingCanvas.HeartBox(v), Runs: true));

    public override IEnumerable<(string, string)> State()
    {
        yield return ("tab", (C?.Tab ?? 0).ToString());
        yield return ("history", (Field<MovieDialog>("weddingAffinityMovie") != null).ToString());
    }

    public override void Server(string what)
    {
        void Told(byte state, string mine = null) { Stock.Couple(state, -1, mine); C.OnAnswered(0); }
        C.Now = Stock.World.Now;       // it counts days, not the frames of the run
        switch (what)
        {
            case "married": Told(2); break;
            case "asked": Told(3); break;
            case "asks": Told(4); break;
            case "noted": Told(2, "See you at the lighthouse."); break;
            case "silent": Told(2, ""); break;
            case "refuses": C.OnAnswered(2); break;
            case "rewarded": if (missions.Length > 1) { journal.Reward(missions[1]); C.OnQuestUpdated(missions[1]); } break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over tab 2; over history 0; over picture 0; over write 0; over close; out",
        "click write 0; over drop 0; over save 0; out; type Hi; click drop 0; out",
        "click write 0; type Oh; click save 0; key Escape; click write 0; click save 0; key Enter; out; server noted; reopen; out",
        "click write 0; type A; key Escape",      // the movie is closed now: a list goes on from two different windows
        "click write 0; server silent; reopen; click tab 1; click tab 0; out",
        "click tab 1; over any take 1; over any gift 0; over any exp 0; click any take 1; out; server rewarded; out",
        "click tab 2; over any skill 0; over any skill 1; over any receive 0; click any receive 0; out; reopen",
        "server asks; reopen; over divorce 0; click divorce 0; key Escape; click divorce 0; key Enter; server refuses; out; server married; reopen; out",
        "server asked; reopen; out; click tab 1; server married; reopen; out; click tab 0; out",
        "press tab 1; out; release; press write 0; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click tab 1; click close; reopen; double tab 2",
    };

    // the heart at the end of the gauge beats on its own clock
    protected override IEnumerable<Rect2> Holders() { yield return new(545, 335, 60, 50); }

    public override string Wander(Random r) => Let(r) ?? r.Next(8) switch
    {
        0 or 1 => "click tab " + r.Next(3),
        2 => "over any take " + r.Next(4),
        3 or 4 => "over " + Pick(r, "tab 0", "tab 1", "history 0", "picture 0", "close"),
        5 => Hold("press tab 2"),
        6 => "out",
        _ => Pick(r, "reopen", "over any skill 1", "over any gift 2"),
    };
}

/// <summary>The history of the couple's affinity.</summary>
public sealed class WeddingHistoryBehaviour : WeddingBehaviour
{
    WeddingAffinityDialogController C => Field<WeddingAffinityDialogController>("weddingAffinitySide");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingAffinityMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingHistorySpot);
    protected override byte Couple => 2;
    // entries that fit their line: a longer one is written smaller in the native window, and cut in the movie
    protected override void Fill() { Stock.Told = [4, 5, 6]; Stock.Couple(Couple); }
    public override void Open() => Call("ToggleWeddingAffinity");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over close; out",
        "click tab 1; wheel @200,300 2; wheel @200,300 -1; out; click tab 0; out; click tab 1; out; reopen; click tab 1",
        "press tab 1; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click tab 1; click close; reopen; double tab 1",
    };

    public override string Wander(Random r) => Let(r) ?? r.Next(6) switch
    {
        0 or 1 => "click tab " + r.Next(2),
        2 => "over " + Pick(r, "tab 0", "tab 1", "close"),
        3 => Hold("press tab 1"),
        4 => "out",
        _ => Pick(r, "reopen", "wheel @200,300 1", "wheel @200,300 -1"),
    };
}

/// <summary>The weddings the player is invited to.</summary>
public sealed class WeddingHallsBehaviour : WeddingBehaviour
{
    WeddingHallListDialogController C => Field<WeddingHallListDialogController>("weddingHallList");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingHallListMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingHallListSpot);
    protected override void Fill() => Stock.Invitations(3, 7);
    public override void Open() => Call("OpenWeddingHallList");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override void Server(string what)
    {
        switch (what)
        {
            case "refuses": C.OnAnswered(2); return;
            case "cancels": Stock.Uninvites(104); break;
            case "invites": Stock.Invites(150, Stock.Halls.HallsOf(Stock.Package).First().Key, 9, "Quill", "Rowan"); break;
            default: base.Server(what); return;
        }
        C.MarkRefresh();
    }

    // a button is numbered by its row and its list: 0, 2, 4 are the weddings to come, 1, 3, 5 those under way
    public override string[] Script => new[]
    {
        "over enter 0; over enter 2; over enter 1; over enter 3; over close; out",
        "click enter 1; server refuses; out; click enter 0; server refuses; out",
        "wheel enter 0 1; wheel enter 2 3; wheel enter 1 1; click down 0; click up 0; press down 0; out; release; pull @419,130 by 0,40; click track 0; out",
        "server cancels; out; server invites; out; reopen",
        "press enter 0; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click close; reopen",
    };

    public override string Wander(Random r) => Let(r) ?? r.Next(8) switch
    {
        0 or 1 => "over any enter " + (r.Next(3) * 2 + 1),
        2 => "wheel any enter 1 " + Pick(r, "1", "-1"),
        3 => "click any " + Pick(r, "down 0", "up 0"),
        4 => "over " + Pick(r, "close", "any track 0"),
        5 => Hold("press any down 0"),
        6 => "out",
        _ => Pick(r, "reopen", "server cancels"),
    };
}

/// <summary>The wedding invitation: the names on it, the question for its price and the server's answer.</summary>
public sealed class WeddingCardBehaviour : WeddingBehaviour
{
    WeddingInvitationDialogController C => Field<WeddingInvitationDialogController>("weddingInvitation");
    MovieDialog Guests => Field<MovieDialog>("weddingGuestMovie");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingInvitationMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingInvitationSpot);
    protected override void Fill() => Stock.Book(Stock.Halls.HallsOf(Stock.Package).First().Key, 30, 4);
    public override void Open() => Call("OpenWeddingInvitation");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("guests", (C?.Guests.Count ?? 0).ToString());
        yield return ("list", (Guests != null).ToString());
    }

    public override void Server(string what)
    {
        void Pick(int count) => C.SetGuests(Enumerable.Range(0, count).Select(i => new WeddingGuest(1, 2300 + i, 1300 + i, WeddingStock.Name(i))).ToList());
        C.Now = Stock.World.Now;       // it counts hours, not the frames of the run
        switch (what)
        {
            case "picks": Pick(3); break;
            case "fills": Pick(60); break;
            case "refuses": C.OnAnswered(0x11); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over add 0; over send 0; over close; click send 0; out",
        "server picks; out; click send 0; key Escape; click send 0; key Enter; out; server refuses; out; click send 0; key Escape; out",
        "server fills; out; click down 0; click down 0; click up 0; wheel @200,150 2; wheel @200,150 -1; press down 0; out; release; out",
        "click add 0; out; key Escape; out; key Escape",
        "server picks; press send 0; out; release; press add 0; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; server picks; click close; reopen",
    };

    public override string Wander(Random r) => Let(r) ?? r.Next(8) switch
    {
        0 or 1 => "over " + Pick(r, "add 0", "send 0", "close"),
        2 => "wheel @200,150 " + Pick(r, "1", "-1"),
        3 => "server " + Pick(r, "picks", "fills"),
        4 => "click any " + Pick(r, "down 0", "up 0"),
        5 => Hold("press " + Pick(r, "add 0", "send 0")),
        6 => "out",
        _ => "reopen",
    };
}

/// <summary>Who gets an invitation: the friends, the guild, and a name that is looked for.</summary>
public sealed class WeddingGuestsBehaviour : WeddingBehaviour
{
    WeddingGuestDialogController C => Field<WeddingGuestDialogController>("weddingGuest");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingGuestMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingGuestSpot);
    protected override void Fill()
    {
        Stock.Book(Stock.Halls.HallsOf(Stock.Package).First().Key, 30, 4);
        Stock.People(14, 9);
        C?.ClearGuests();      // the picks are kept from opening to opening
    }
    public override void Open() { if (Dialog == null) Call("ToggleWeddingGuest"); }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        yield return ("page", C?.CurrentPage ?? "");
        yield return ("guests", string.Join(",", C?.Guests.Select(g => g.Name) ?? []));
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "finds": C.OnStrangerFound(31, 32, "Quill"); break;
            case "unknown": C.OnStrangerFound(0, 0, ""); break;
            case "refuses": C.OnAnswered(2); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over tab 2; over pick 0; over pick 1; over all 0; over add 0; over close; out",
        "click pick 0; click pick 2; out; click pick 0; out; click add 0; reopen; out; click tab 1; click pick 1; click tab 0; out",
        "click tab 1; click all 0; out; click pick 3; out; click all 0; out",
        "wheel pick 0 1; out; wheel pick 3 2; out; wheel pick 4 -1; click down 0; click up 0; press down 0; out; release; click track 0; out",
        "click tab 2; over name 0; over find 0; click name 0; type Quill; click find 0; server finds; out; click pick 0; out; click tab 0; click tab 2; out",
        "click tab 2; click name 0; type Zed; click find 0; server unknown; out; click find 0; server refuses; out; click name 0; type A; key Escape",
        "press tab 1; out; release; press add 0; out; release; press pick 1; out; release; press close; out; release; key Escape",
        "pull title by 60,40; pull title by -900,0; click tab 1; click close; reopen; double tab 2",
    };

    public override string Wander(Random r) => Let(r) ?? r.Next(9) switch
    {
        0 => "click tab " + r.Next(2),
        1 or 2 => "over " + Pick(r, "tab 0", "tab 1", "tab 2", "add 0", "close", "any all 0"),
        3 => "click any pick " + r.Next(4),
        4 => "over any pick " + r.Next(8),
        5 => "wheel any pick 2 " + Pick(r, "1", "-1"),
        6 => Hold("press tab " + r.Next(2)),
        7 => "out",
        _ => "reopen",
    };
}

/// <summary>The planner's booking of a hall: a new one, a change of it or its end.</summary>
public sealed class WeddingBookingBehaviour : WeddingBehaviour
{
    readonly int mode;
    public WeddingBookingBehaviour(int mode) => this.mode = mode;
    WeddingHallReservationDialogController C => Field<WeddingHallReservationDialogController>("weddingResv");
    public override MovieDialog Dialog => Field<MovieDialog>("weddingResvMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    protected override Type Spots => typeof(WeddingBookingSpot);
    public override ICollection<string> Done => new[] { "ShowBox", "ShowBill", "Notice", "ShowError", "EndTalk" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "ProxyOf", "Now", "HallName", "LowerCutGlobalY", "IllustGlobalX", "InField", "Portrait", "World", "CharacterId", "HasCoupon" };
    protected override void Fill()
    {
        if (mode == 0) return;
        var halls = Stock.Halls.HallsOf(Stock.Package).Select(h => h.Key).ToArray();
        Stock.Book(halls[halls.Length / 2], 50);
    }

    public override void Open()
    {
        Set("weddingResvPackage", Stock.Package);
        Set("weddingResvMode", mode);
        Call("OpenWeddingReservation");
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    /// <summary>The film of the hall and the glitter on its frame, and the medal: they never stand still, and play at another moment in each.</summary>
    /// <remarks>The light of the picked hour neither. The texts the movie cuts are parts of their own.</remarks>
    public override IEnumerable<WindowPart> Parts => C?.CurrentPage != WeddingHallReservationDialogController.PageSelect
        ? base.Parts.Select(p => p.Kind == "hour" && p.Index == C.Native.Hour ? p with { Runs = true } : p)
            .Concat(C?.Native is { OnSummary: true } ? [new WindowPart("who may come", -1, new Rect2(165, 562, 470, 32))] : [])
        : base.Parts.Append(new("about the hall", -1, new Rect2(330, 415, 430, 105))).Append(new("film", -1, new Rect2(340, 140, 400, 275), Runs: true)).Append(new("medal", -1, new Rect2(710, 140, 90, 110), Runs: true));

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        C.Now = Stock.World.Now;       // it counts days, not the frames of the run
        yield return ("page", C.CurrentPage ?? "");
        yield return ("hall", C.Hall.ToString());
        yield return ("time", C.Time.ToString());
        yield return ("public", C.Night.ToString());
        yield return ("bills", Stock.Bills.Count.ToString());
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "refuses": Stock.Bills[^1].Answer(1, false); break;
            case "pays": Stock.Bills[^1].Answer(0, false); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => mode switch
    {
        1 => new[]
        {
            "over left 0; over right 0; over tab 1; over close; out",
            "click left 0; over hall 0; click hall 0; out; wheel hall 1 5; click hall 1; out; click right 0; out",
            "click left 0; click hall 0; click right 0; click later 0; click hour 12; click public 0; out; click right 0; out; click right 0; out; reopen",
            "click tab 1; out; click left 0; click tab 1; out; click tab 0; out; click close; reopen",
            "pull title by 60,40; click right 0; reopen",
        },
        2 => new[] { "over left 0; over right 0; over close; out", "click left 0; reopen", "click right 0; reopen", "press left 0; out; release; press close; out; release; key Escape" },
        _ => new[]
        {
            "over hall 1; over gift 0; over tab 1; over tab 2; over close; over left 0; over right 0; out",
            "click hall 1; out; click hall 1; out; wheel hall 1 3; wheel hall 0 -3; click hall 0; out",
            "click right 0; out; click right 0; out; over info 0; over any hour 1; over any hour 21; over public 0; over later 0; over earlier 0; out",
            "click right 0; click hour 1; out; click hour 21; out; click hour 22; out; click later 0; out; click hour 9; out; click earlier 0; out; click later 0; out",
            "click right 0; click public 0; out; click public 0; out; click public 1; out; click public 0; out; click right 0; out",
            "click right 0; click later 0; click hour 12; click right 0; over left 0; over right 0; click right 0; server refuses; out; click right 0; out; server pays; reopen",
            "click right 0; click left 0; out; click tab 1; out; click tab 0; out; click tab 2; out",
            "press right 0; out; release; press close; out; release; key Escape",
            "pull title by 60,40; pull title by -900,0; click close; reopen",
        },
    };

    public override string Wander(Random r) => Let(r) ?? r.Next(13) switch
    {
        0 => "click any hall " + r.Next(2),
        1 => "wheel any hall 0 " + Pick(r, "1", "-1"),
        2 or 3 => "click any right 0",
        4 => "click any left 0",
        5 => "click any tab " + r.Next(3),
        6 => "click any " + Pick(r, "later 0", "earlier 0"),
        7 => "click any hour " + r.Next(24),
        8 => "click any public " + r.Next(2),
        9 => "over any " + Pick(r, "gift 0", "info 0", "hall 1", "hour 20"),
        10 => Hold("press any down 0"),
        11 => "out",
        _ => "reopen",
    };
}
