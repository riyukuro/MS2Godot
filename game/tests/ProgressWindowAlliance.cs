using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The quests of an alliance at its officer, over a server that is the check itself (<see cref="AllianceStock"/>).</summary>
sealed class AllianceCase : TableCase
{
    public override string MovieField => "allianceQuestMovie";
    public override string ControllerField => "allianceQuest";
    public override Type Page => typeof(PhoneAllianceQuestWindow);
    AllianceQuestDialogController C => (AllianceQuestDialogController)D.Controller;
    AllianceStock stock;

    public static AllianceStock Stock(HudScene hud, UiModel model, Ms2.Quest.QuestTable quests, UiAssets assets, bool passed = true)
    {
        model.HasLocalPlayer = true;
        model.Player.Level = 99;
        model.Features.Add(AllianceQuestDialogController.TicketFeature);
        return new AllianceStock(model.Tables, quests, World.FieldContents.Npcs(assets.Packs), World.NpcTalk.ScriptsOf(assets.Packs), passed);
    }

    public override void Prepare() => stock = Stock(D.Hud, Model, Quests, D.Field<UiAssets>("assets"));
    public override void Open()
    {
        stock = Stock(D.Hud, Model, Quests, D.Field<UiAssets>("assets"));
        D.Call("ShowAllianceQuest", stock.Dialog(Model));
        GD.Print($"alliance: {stock.Alliance}, npc {C.NpcId}, rows {string.Join(' ', C.ListQuests().Select(q => q.Id + ":" + q.Rank))}, entity {C.Host.Get(C.Host.Entity, "width")} x {C.Host.Get(C.Host.Entity, "height")} at {C.Host.Get(C.Host.Entity, "x")},{C.Host.Get(C.Host.Entity, "y")}");
    }

    /// <summary>A long caption on the ticket's button: the movie widens the button over what the quest gives, ours has two lines.</summary>
    public override System.Collections.Generic.IEnumerable<Rect2> OwnParts => D.Window is AllianceQuestWindow w && V != null
        ? Enumerable.Range(0, V.Rows.Count).Where(i => V.Rows[i].Ticket.Length > 12).Select(i => new Rect2((float)(AllianceQuestWindow.ListX + AllianceQuestWindow.TicketX), (float)(w.List.YOf(i) + AllianceQuestWindow.ButtonY), 270, (float)AllianceQuestWindow.ButtonHigh)) : [];
    public override async Task Pictures() => await D.Look("open");

    void Only<T>(string what) { D.Check(stock.Sent.Count == 1 && stock.Sent[0] is T, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }
    void Nothing(string what) { D.Check(stock.Sent.Count == 0, $"{what}: sent {string.Join("; ", stock.Sent)}"); stock.Sent.Clear(); }
    AllianceQuestView V => C.Native;
    int Row(Func<AllianceRow, bool> of)
    {
        for (int i = 0; i < V.Rows.Count; i++) if (of(V.Rows[i])) return i;
        return -1;
    }

    /// <summary>The box is up and takes keys: its movie may still be read when the button is let go.</summary>
    async Task Asked()
    {
        for (int i = 0; i < 100 && MessageBoxQueue.Layer is not { CurrentBox: not null, InputGuarded: false }; i++) await D.Seconds(0.1);
        D.Check(MessageBoxQueue.Current() != null, "a box asks first");
        await D.Seconds(0.3);
    }

    /// <summary>Each button: one request until the answer, a question where it costs, and what the server says meanwhile.</summary>
    async Task Asks(Func<AllianceSpot, int, int, Task> press)
    {
        await D.Look("open");
        int count = V.Rows.Count, done = Row(static r => r.CanPress && r.Ticket.Length == 0), paid = Row(static r => r.CanPay);
        D.Check(count > 1 && done == 0, $"a quest that is done stands first: {done} of {count}");
        if (D.Canvas is Ui.Native.AllianceQuestCanvas own)
            D.Check(V.Rows.All(r => own.WordsOf(r).Rect.End.Y - 2 <= AllianceQuestWindow.ButtonY - AllianceQuestWindow.AboveButton + .01), "the words of a row end above its buttons");
        int id = V.Rows[0].Id;
        await press(AllianceSpot.Accept, 0, 2);
        await D.Seconds(0.3);
        Only<Ms2.Net.Packets.NpcTalkAllianceQuestRequest>("two presses on a quest");
        D.Check(V.Rows[Row(r => r.Id == id)].Waits, "the quest waits for the answer");
        await D.Look("waits");
        stock.Put(id, 2, false);
        C.OnQuestUpdated(id);
        await D.Seconds(0.3);
        D.Check(V.Rows[Row(r => r.Id == id)].Covered, "a rewarded quest says when it comes again");
        await D.Look("rewarded");
        paid = Row(static r => r.CanPay);
        D.Check(paid >= 0 || !stock.HasTicket, "a quest can be ended by tickets");
        if (paid >= 0)
        {
            int by = V.Rows[paid].Id;
            await press(AllianceSpot.Ticket, paid, 2);
            await Asked();
            Nothing("two presses only ask");
            await D.Look("ask-ticket", measure: false);
            await D.Press(Key.Escape);
            await D.Seconds(0.5);
            D.Check(D.IsOpen, "a no leaves the window");
            Nothing("a no");
            await press(AllianceSpot.Ticket, Row(r => r.Id == by), 1);
            await Asked();
            await D.Press(Key.Enter);
            await D.Seconds(0.5);
            D.Check(stock.Sent.Count == 1, $"a yes: sent {string.Join("; ", stock.Sent)}");
            stock.Sent.Clear();
            stock.Put(by, 1, true);
            C.OnQuestUpdated(by);
            await D.Seconds(0.3);
            D.Check(V.Rows[Row(r => r.Id == by)] is { CanPress: true } && V.CanEndAll, $"the quest is done: {V.Rows[Row(r => r.Id == by)]}, all {V.CanEndAll}");
            await press(AllianceSpot.EndAll, 0, 1);
            await Asked();
            await D.Press(Key.Enter);
            await D.Seconds(0.5);
            Only<Ms2.Net.Packets.QuestAllianceCompleteAllRequest>("all handed in");
            D.Check(!V.CanEndAll, "not twice before the answer");
        }
        if (V.CanTakeAll)
        {
            await press(AllianceSpot.TakeAll, 0, 1);
            await Asked();
            await D.Press(Key.Enter);
            await D.Seconds(0.5);
            Only<Ms2.Net.Packets.QuestAllianceAcceptAllRequest>("all taken");
        }
        await press(AllianceSpot.Officer, 0, 1);
        await D.Seconds(0.2);
        Only<Ms2.Net.Packets.NpcTalkAllianceRequest>("a talk with the officer");
        stock.Points(stock.Alliance, 0);
        C.SetFameHeader();
        C.RefreshList();
        await D.Seconds(0.3);
        await D.Look("no-fame");
    }

    public override Task Mouse(PlacedWindow window) => Asks((s, i, n) => D.Click(s, i, n));

    public override Task Fingers(PhoneWindow page)
    {
        var w = (PhoneAllianceQuestWindow)page;
        return Asks((s, i, n) => s switch
        {
            AllianceSpot.Accept => D.Tap(w.Quests, "take " + V.Rows[i].Id, n),
            AllianceSpot.Ticket => D.Tap(w.Quests, "ticket " + V.Rows[i].Id, n),
            AllianceSpot.TakeAll => D.Tap(w.Quests, "take all", n),
            AllianceSpot.EndAll => D.Tap(w.Quests, "end all", n),
            _ => D.Tap(w.Officer, "officer", n),
        });
    }
}
