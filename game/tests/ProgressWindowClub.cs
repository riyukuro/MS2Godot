using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Tests;

/// <summary>The clubs over a server that is the check itself (<see cref="ClubStock"/>).</summary>
sealed class ClubCase : TableCase
{
    public override string MovieField => "clubMovie";
    public override string ControllerField => "club";
    public override Type Page => typeof(PhoneClubWindow);
    ClubDialogController C => (ClubDialogController)D.Controller;
    ClubStock stock;
    string own;

    public override void Prepare() => own ??= Model.Player.Name;
    // the server of the last opening is gone with what it was told
    public override void Open()
    {
        Model.Player.Name = ClubStock.Me;
        stock = new ClubStock(Model.Tables, ProgressWindowCheck.Phone);
        D.Set("offlineClubs", stock.Book);
        D.Call("OpenClub");
        stock.Listen(C);
        C.RefreshData();
    }
    public override void PutBack() => Model.Player.Name = own;

    public override async Task Pictures()
    {
        await D.Look("open");
        if (!D.WalksAlong || ProgressWindowCheck.Phone) return;
        await D.On(100, 114, true);
        await D.Look("member");
        await D.On(100, 145, true);
        await D.Look("alone");
        await D.On(100, 84, true);
        await D.Look("leader");
        await D.On(100, 114);
        await D.Look("over-club", aside: false);
        await D.On(400, 220);
        await D.Look("over-row", aside: false);
        await D.On(270, 720);
        await D.Look("over-button", aside: false);
        await D.On(100, 84);
        await D.Look("over-chosen", aside: false);
    }

    void Only<T>(string what) { D.Check(stock.Sent.Count == 1 && stock.Sent[0] is T, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }
    void Nothing(string what) { D.Check(stock.Sent.Count == 0, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }
    ClubView V => C.Native;
    bool Can(params ClubDeed[] deeds) => Enum.GetValues<ClubDeed>().All(d => V.Can(d) == deeds.Contains(d));

    /// <summary>The box is up and takes keys: its movie may still be read when the button is let go.</summary>
    async Task Asked()
    {
        for (int i = 0; i < 100 && MessageBoxQueue.Layer is not { CurrentBox: not null, InputGuarded: false }; i++) await D.Seconds(0.1);
        D.Check(MessageBoxQueue.Current() != null, "a box asks first");
        await D.Seconds(0.3);
    }

    /// <summary>Each deed: a question once, a yes once, and nothing more until the answer; and what others do meanwhile.</summary>
    async Task Asks(Func<int, Task> pick, Func<ClubDeed, int, Task> deed, Func<int, Task> menu)
    {
        await D.Look("open");
        D.Check(V.Clubs.Count == 3 && V.Chosen == 0 && Can(ClubDeed.Invite, ClubDeed.Leave, ClubDeed.Rename, ClubDeed.Buff), "a leader can do all");
        await deed(ClubDeed.Leave, 2);
        await Asked();
        Nothing("two presses only ask");
        await D.Look("ask-leave", measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        D.Check(D.IsOpen, "a no leaves the window");
        Nothing("a no");
        await deed(ClubDeed.Rename, 1);
        await Asked();
        await D.Type("Tea");
        await D.Look("ask-name", measure: false);
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        Only<ClubRenameRequest>("a new name");
        D.Check(!V.Can(ClubDeed.Rename) && V.Can(ClubDeed.Leave), "the button waits for the answer");
        await D.Look("waits");
        stock.Renames(ClubStock.Lead, "Tea");
        await D.Seconds(0.3);
        D.Check(V.Club.Name == "Tea" && !V.Can(ClubDeed.Rename), "a new name stays for a time");
        await deed(ClubDeed.Buff, 1);
        await Asked();
        await D.Look("ask-buff", measure: false);
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        Nothing("the box of the buffs, closed");

        // a member leaves while the menu is open on them
        int gone = V.Members.Count - 1;
        string name = V.Members[gone].Name;
        await menu(gone);
        await D.Seconds(0.4);
        await D.Look("menu", measure: false);
        stock.Leaves(ClubStock.Lead, name);
        await D.Seconds(0.3);
        D.Check(V.Members.Count == gone && V.Members.All(m => m.Name != name), "who leaves is out of the list");
        await D.Press(Key.Escape);
        await D.Seconds(0.4);
        D.Check(D.IsOpen, "escape shuts the menu, not the window");
        await D.Look("left");

        await pick(1);
        await D.Seconds(0.3);
        D.Check(V.Chosen == 1 && Can(ClubDeed.Leave), "a member can only leave");
        await D.Look("member");
        stock.Leads(ClubStock.Member, "Amber", ClubStock.Me);
        await D.Seconds(0.3);
        D.Check(V.Can(ClubDeed.Invite) && V.Members[0].Name == ClubStock.Me, "the new leader can do all at once");
        await D.Look("leads-now");
        await deed(ClubDeed.Leave, 1);
        await Asked();
        await D.Press(Key.Enter);
        await D.Seconds(0.5);
        Only<ClubLeaveRequest>("a yes");
        stock.Gone(ClubStock.Member);
        await D.Seconds(0.3);
        D.Check(V.Clubs.Count == 2 && V.Chosen == 1 && V.Club.Id == ClubStock.Alone, "the club is gone from the list");
        await D.Look("alone");
        await deed(ClubDeed.Leave, 1);
        await Asked();
        stock.Gone(ClubStock.Alone);
        await D.Seconds(0.3);
        await D.Press(Key.Enter);
        await D.Seconds(0.3);
        Nothing("the question goes with its club");
        stock.Gone(ClubStock.Lead);
        await D.Seconds(0.3);
        D.Check(V.Club == null, "no club is left");
        await D.Look("none");
    }

    public override Task Mouse(PlacedWindow window) => Asks(i => D.Click(ClubSpot.Club, i), (d, n) => D.Click(ClubSpot.Deed, (int)d, n), async i =>
    {
        await D.Over((int)ClubSpot.Member, i);
        await D.RightPress();
    });

    public override Task Fingers(PhoneWindow page)
    {
        var w = (PhoneClubWindow)page;
        return Asks(i => D.Tap(w.Clubs, "club " + V.Clubs[i].Id), (d, n) => D.Tap(w.Clubs, "do " + d, n), i => D.Tap(w.Members, "member " + V.Members[i].Id));
    }
}
