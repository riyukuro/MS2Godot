using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Key = Godot.Key;

namespace Ms2Godot.Tests;

/// <summary>
/// The breakdown beside the damage meters (progress_window and phone_progress with --window damagecount --looks, and the data of an extended
/// server): a full party with long names, a breakdown that is waited for, a long one, one of two sections and none, and the columns. It has
/// no movie to be compared with.
/// </summary>
sealed class DamageCountCase : TableCase
{
    public override string MovieField => "damageCountMovie";
    public override string ControllerField => "damageCount";
    /// <summary>In no data's windows' table: there is no movie the window could be put beside.</summary>
    public override string OwnWord => "$s_dps_breakdown_own";
    public override System.Type Page => typeof(PhoneDamageCountWindow);
    public override bool OwnMiddle => true;

    const long Self = PartyFixture.SelfCharacterId;
    static readonly long[] Ids = [Self, .. Enumerable.Range(11, 9).Select(static i => (long)i)];
    System.Func<long> running;

    SnapshotMeterBook Book => D.Field<ExtendedSession>("offlineExtended").SnapshotMeter;
    DamageCountView View => ((DamageCountDialogController)D.Controller).Native;

    public override bool HoldTimes(bool hold)
    {
        if (hold) { long now = Book.Clock(); (running, Book.Clock) = (Book.Clock, () => now); }
        else Book.Clock = running;
        return true;
    }

    public override void Prepare()
    {
        // the meter itself is asked for again while no counts come, which is not the window's doing
        Book.Send = p => { if (p is not MeterRequest { Command: MeterRequest.Open }) D.Sent.Add(p); };
        var party = new PartyBook();
        party.Apply(new PartyInfo(false, 1, Self, [.. Ids.Select(static (id, i) => new PartyInfoMember(false,
            new PartyUser { CharacterId = id, Name = i % 3 == 0 ? "WWWWWWWWWWWW" : "Member " + i, Level = 60, Job = 100 * (i % 9 + 1) }))], false, 0), Self, true);
        D.Set("partyBook", party);
    }

    public override void Open()
    {
        ExtendedHost.MeterChoices.SetBossOnly(MeterDialog.Party, false);
        // the columns of a run before this one
        while (ExtendedHost.MeterChoices.Of(MeterDialog.Party).Columns is [var kept, ..]) ExtendedHost.MeterChoices.Toggle(MeterDialog.Party, kept);
        ExtendedHost.MeterChoices.SetTheme(SnapshotTheme.Dark);
        Snapshot(1);
        D.Call("OpenDamageCount", MeterDialog.Party, Ids[1]);
    }

    void Snapshot(int step) => Book.Read(new(SnapshotMeterFixture.Snapshot(MeterDialog.Party, Ids, step)));

    /// <summary>The server's answer to what the window shows, with as many entries.</summary>
    void Answer(int entries)
    {
        var skills = SnapshotMeterFixture.Skills(Model.Tables, entries);
        Book.Read(new(SnapshotMeterFixture.Answer(View.Question!.Value, 754_000, 98_765_432_109, [.. skills.Select(static id => (MeterSource.Skill, id)), (MeterSource.KillHeal, 0)])));
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (DamageCountWindow)window;
        D.Check(View.Waits && View.Question?.CharacterId == Ids[1], "the member's breakdown is asked for");
        D.Sent.Clear();
        await D.Look("waiting");
        Answer(14);
        await D.Look("lines");
        D.Check(w.View.Lines.Count > 14 && !w.View.Waits, "the answer fills the list");
        await D.Move(D.At(DamageCountWindow.RightX + 60, DamageCountWindow.ListY + 60));
        for (int i = 0; i < 3; i++) await D.Roll(true);
        await D.Look("scrolled");
        await D.Click(DamageCountSpot.Topic, 1, 2);
        await D.Seconds(0.3);
        D.Once<MeterBreakdownRequest>("two presses on another value ask once");
        Answer(3);
        await D.Look("two-sections");
        await D.Click(DamageCountSpot.Member, 3);
        await D.Seconds(0.3);
        D.Once<MeterBreakdownRequest>("another member is asked for once");
        Book.Read(new(SnapshotMeterFixture.WriteAnswer(View.Question!.Value, 0, 0, 0, new MeterSection(0, [], 0), new MeterSection(0, [], 0))));
        await D.Look("none");
        await D.Over((int)DamageCountSpot.Member, 1);
        await D.Look("member-over", aside: false);
        await D.Click(DamageCountSpot.Page, 1);
        await D.Look("columns");
        await D.Click(DamageCountSpot.Figure, (int)w.View.Figures.First(f => !w.View.IsColumn(f)));
        int before = w.View.Side.Columns.Count;
        var add = w.View.Figures.First(f => !w.View.IsColumn(f));
        await D.Click(DamageCountSpot.Figure, (int)add);
        D.Check(w.View.Side.Columns.Count == before + 1 && w.View.Side.Columns[^1] == add, "a figure is added as the last column");
        await D.Click(DamageCountSpot.Left, before);
        D.Check(w.View.Side.Columns[before - 1] == add, "the arrow moves it one to the front");
        while (w.View.Side.Columns.Count < SnapshotMeterChoices.MostColumns) await D.Click(DamageCountSpot.Figure, (int)w.View.Figures.First(f => !w.View.IsColumn(f)));
        await D.Click(DamageCountSpot.Theme, 1);
        await D.Look("columns-full");
        await D.Click(DamageCountSpot.Theme, 0);
        D.Nothing("the columns ask for nothing");
        await D.Click(DamageCountSpot.Reset, 0, 2);
        D.Once<MeterRequest>("two presses on Reset send it once");
        await D.Click(DamageCountSpot.Page, 0);
        await D.Seconds(0.3);
        D.Sent.Clear();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneDamageCountWindow)page;
        D.Check(View.Waits && View.Question?.CharacterId == Ids[1], "the member's breakdown is asked for");
        D.Sent.Clear();
        await D.Look("waiting");
        Answer(14);
        await D.Look("lines");
        await D.Swipe(w.Main, 1500);
        await D.Look("swiped");
        await D.Tap(w.Main, "topic 1", 2);
        await D.Seconds(0.3);
        D.Once<MeterBreakdownRequest>("two taps on another value ask once");
        Answer(3);
        await D.Look("two-sections");
        await D.Tap(w.Side, "member 3");
        await D.Seconds(0.3);
        D.Once<MeterBreakdownRequest>("another member is asked for once");
        Book.Read(new(SnapshotMeterFixture.WriteAnswer(View.Question!.Value, 0, 0, 0, new MeterSection(0, [], 0), new MeterSection(0, [], 0))));
        await D.Look("none");
        await D.Tap(w.Side, "columns");
        await D.Look("columns");
        int before = w.View.Side.Columns.Count;
        while (w.View.Side.Columns.Count < SnapshotMeterChoices.MostColumns && before++ < 9)
            await D.Tap(w.Main, "figure " + (int)w.View.Figures.First(f => !w.View.IsColumn(f)));
        var second = w.View.Side.Columns[1];
        await D.Tap(w.Main, "up 1");
        D.Check(w.View.Side.Columns[0] == second, "the arrow moves a column to the front");
        await D.Tap(w.Side, "theme 1");
        await D.Look("columns-full");
        await D.Tap(w.Side, "theme 0");
        D.Nothing("the columns ask for nothing");
        await D.Tap(w.Side, "reset", 2);
        D.Once<MeterRequest>("two taps on Reset send it once");
        await D.Tap(w.Side, "breakdown");
        await D.Seconds(0.3);
        D.Sent.Clear();
    }
}
