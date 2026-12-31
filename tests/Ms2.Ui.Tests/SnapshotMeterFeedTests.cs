using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>An extended server's count in the two damage meters: whose, in which order, with which columns, and what a click does.</summary>
[DataFixture]
public class SnapshotMeterFeedTests
{
    sealed class Folder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
    }

    sealed class Rig
    {
        public long Now = 100_000;
        public readonly SnapshotMeterBook Book;
        public readonly SnapshotMeterChoices Choices;
        public readonly PartyBook Party = new();
        public readonly SnapshotMeterFeed Feed;
        public readonly BattleRecordManager Records;
        public readonly UiController C;
        public readonly NativeDamageMeter Meter;
        public readonly List<long> Opened = new();
        public readonly MeterDialog Dialog;

        public Rig(MeterDialog dialog = MeterDialog.Party, bool elsewhere = true, ICharacterFolder folder = null, params long[] members)
        {
            Dialog = dialog;
            Book = new() { Clock = () => Now };
            Choices = new(folder);
            Records = new() { Tick = () => (uint)Now, CharacterIdOf = id => id, NpcClassOf = _ => 6 };
            Party.BattleRecords = Records;
            Party.Apply(new PartyInfo(false, 7, 8, (members.Length > 0 ? members : [7L, 8, 9]).Select(static id => new PartyInfoMember(false,
                new PartyUser { CharacterId = id, Name = "Name" + id, Level = 20, Job = 10 })).ToArray(), false, 0), 8, true);
            Feed = new(Book, Choices, dialog, Party, static key => key.EndsWith("_titlebar") ? "* {0}" : key) { Self = static () => 8, Open = Opened.Add };
            C = dialog == MeterDialog.Party
                ? new PartyDpsController(Party, Records) { SelfCharacterId = static () => 8, Elsewhere = elsewhere ? Feed : null }
                : new IndividualDpsController(Records) { SelfCharacterId = static () => 8, Elsewhere = elsewhere ? Feed : null };
            var part = NativeDamageMeter.NewHost(C, dialog == MeterDialog.Solo);
            var host = new UiHost(part.Player, C, new UiModel(GameTables.Shared(TestData.Packs(DataSets.Dir()), "en"))) { ClientStageW = 1920, ClientStageH = 1080 };
            host.Load();
            C.LayoutAndClear(1920, 1080);
            Meter = C is PartyDpsController p ? p.Native : ((IndividualDpsController)C).Native;
        }

        public void Snap(params MeterMember[] rows)
        {
            Assert.That(Book.Read(SnapshotMeterFixture.Write(Dialog, 10_000, false, 0, 0, rows)), Is.True);
            Show();
        }
        public void Show()
        {
            if (C is PartyDpsController p) p.RebuildRanking();
            else ((IndividualDpsController)C).UpdateMeterText();
        }
        public string Rows => string.Join(" ", Meter.Rows.Take(Meter.Count).Select(r => r.Of.Id + "=" + r.Of.Value.Text.ToString()));
        public string More(int place) => string.Join(" ", Meter.Rows[place].Of.More.Select(m => m.Text.ToString()));
    }

    static MeterMember M(long id, long damage, long boss = 0, long taken = 0) =>
        new(id, new(damage, damage / 10, 5000, 9875, 1234, 80, 1, damage + 50, damage / 5, damage - 1000),
            new(boss, boss / 10, 5000, 10000, 50, 40, 0, boss, boss / 10, boss), taken, 100, 200, 3, 30, 40, 100, 0, 2);

    [GameData]
    public void ThePartyIsRankedByTheServersCount()
    {
        var r = new Rig();
        r.Snap(M(8, 1_234_567), M(7, 2_000), M(99, 9_999_999));
        Assert.That(r.Rows, Is.EqualTo("8=1,234,567 7=2,000 9=0"), "a member without a count has nothing, a stranger is not listed");
        Assert.That(r.Meter.Title, Is.EqualTo("* s_dps_type_caster_damage"));
        Assert.That(r.Meter.Own.Id, Is.EqualTo(8));
    }

    [GameData]
    public void AClickOnTheTitleGoesThroughAllThirteenValues()
    {
        var r = new Rig();
        r.Snap(M(8, 1_234_567, 5000, 70), M(7, 2_000, 9000, 60));
        var seen = new List<string>();
        for (int i = 0; i < SnapshotMeterFigures.Count; i++)
        {
            seen.Add(r.Meter.Title);
            Assert.That(r.C.OnCallback("onTextToggle", []), Is.True);
            r.Show();
        }
        Assert.That(seen, Is.Unique.And.Count.EqualTo(13));
        Assert.That(r.Meter.Title, Is.EqualTo(seen[0]), "round again");
        while (r.Choices.Of(MeterDialog.Party).Value != SnapshotFigure.Taken) r.Choices.NextValue(MeterDialog.Party);
        r.Show();
        Assert.That(r.Rows, Is.EqualTo("9=0 7=60 8=70"), "the least damage taken comes first");
    }

    [GameData]
    public void BossOnlyShowsTheBossesPartAndSkipsTheTwoValuesThatWouldRepeat()
    {
        var r = new Rig();
        r.Choices.NextValue(MeterDialog.Party);
        Assert.That(r.Choices.Of(MeterDialog.Party).Value, Is.EqualTo(SnapshotFigure.BossDamage));
        r.Choices.SetBossOnly(MeterDialog.Party, true);
        r.Snap(M(8, 1_234_567, 5000), M(7, 2_000, 9000));
        Assert.That(r.Rows, Is.EqualTo("7=9,000 8=5,000 9=0"));
        var seen = new HashSet<SnapshotFigure>();
        while (seen.Add(r.Choices.Of(MeterDialog.Party).Value)) r.Choices.NextValue(MeterDialog.Party);
        Assert.That(seen, Has.Count.EqualTo(11).And.No.Member(SnapshotFigure.BossDamage).And.No.Member(SnapshotFigure.BossPerSecond));
        Assert.That(r.Choices.Of(MeterDialog.Solo).BossOnly, Is.False, "each meter has its own");
    }

    [GameData]
    public void TheColumnsComeInTheirOrder()
    {
        var r = new Rig();
        foreach (var f in new[] { SnapshotFigure.HitRate, SnapshotFigure.PerSecond, SnapshotFigure.Kills }) Assert.That(r.Choices.Toggle(MeterDialog.Party, f), Is.True);
        Assert.That(r.Choices.Move(MeterDialog.Party, SnapshotFigure.Kills, -1), Is.True);
        Assert.That(r.Choices.Move(MeterDialog.Party, SnapshotFigure.HitRate, -1), Is.False);
        r.Snap(M(8, 1_234_567));
        Assert.That(r.Meter.Heads, Is.EqualTo(new[] { "s_dps_type_hit_rate", "s_dps_type_kills", "s_dps_type_dps" }));
        Assert.That(r.More(0), Is.EqualTo("98.75% 3 123K"));
        Assert.That(string.Join(" ", r.Meter.Own.More.Select(m => m.Text.ToString())), Is.EqualTo("98.75% 3 123K"));
        r.Choices.Toggle(MeterDialog.Party, SnapshotFigure.HitRate);
        r.Show();
        Assert.That(r.More(0), Is.EqualTo("3 123K"));
        r.Choices.Toggle(MeterDialog.Party, SnapshotFigure.Taken);
        r.Choices.Toggle(MeterDialog.Party, SnapshotFigure.Exp);
        Assert.That(r.Choices.Toggle(MeterDialog.Party, SnapshotFigure.Meso), Is.False, "four at most");
    }

    [GameData]
    public void AnOpenedPhoneMeterShowsTheFirstColumnsThatFit()
    {
        var r = new Rig();
        foreach (var f in new[] { SnapshotFigure.HitRate, SnapshotFigure.Kills, SnapshotFigure.PerSecond }) r.Choices.Toggle(MeterDialog.Party, f);
        r.Snap(M(8, 1_234_567));
        var m = r.Meter;
        Assert.That((m.Columns, m.Wished), Is.EqualTo((3, 3)));
        m.Touch = true;
        Assert.That((m.Open, m.Columns, m.Wished), Is.EqualTo((false, 0, 0)), "closed it is as narrow as ever");
        m.Press(m.At(40, NativeDamageMeter.FirstRow + 5));
        Assert.That((m.Open, m.Columns, m.Wished), Is.EqualTo((true, 3, 3)));
        m.TakeMarks();
        m.Fit(m.OpenHigh, 1);
        Assert.That((m.Columns, m.Wished, m.Wide), Is.EqualTo((1, 3, NativeDamageMeter.Width + NativeDamageMeter.ColumnWide)));
        Assert.That(m.TakeMarks(), Is.EqualTo(NativeDamageMeter.Marks.All));
        m.Fit(m.OpenHigh, 1);
        Assert.That(m.TakeMarks(), Is.EqualTo(NativeDamageMeter.Marks.None), "the same room");
        m.Touch = false;
        Assert.That(m.Columns, Is.EqualTo(3), "a mouse's meter has them all");
    }

    [GameData]
    public void AMemberIsOpenedByTheirRowAndTheWindowByItsButton()
    {
        var r = new Rig();
        r.Snap(M(8, 100), M(7, 50));
        r.Meter.Picked(7);
        r.C.OnCallback("onMore", []);
        Assert.That(r.Opened, Is.EqualTo(new long[] { 7, 0 }));
    }

    [GameData]
    public void TheNoticeTellsWhatTheMeterShows()
    {
        var r = new Rig();
        r.Snap(M(8, 1500), M(7, 2000));
        var (value, rows, time) = r.Feed.Notice();
        Assert.That(value, Is.EqualTo("s_dps_type_caster_damage"));
        Assert.That(rows, Is.EqualTo(new[] { ("Name7", "2,000"), ("Name8", "1,500"), ("Name9", "0") }));
        Assert.That(time, Is.EqualTo("00:00:10"));
    }

    [GameData]
    public void WithoutACountTheMeterIsTheClientsOwn()
    {
        foreach (var dialog in new[] { MeterDialog.Party, MeterDialog.Solo })
        {
            Rig with = new(dialog), without = new(dialog, elsewhere: false);
            foreach (var r in new[] { with, without }) { r.Show(); r.C.OnCallback("onTextToggle", []); r.Show(); }
            Assert.That(with.Meter.Title, Is.EqualTo(without.Meter.Title));
            Assert.That(with.Rows, Is.EqualTo(without.Rows));
            Assert.That((with.Meter.Columns, with.Meter.Tint, with.Meter.Wide), Is.EqualTo((0, 0u, NativeDamageMeter.Width)));
            Assert.That(without.Meter.Buttons.Select(b => b.Is), Has.No.Member(MeterButton.More));
            Assert.That(with.Choices.Version, Is.Zero, "the title's click was the client's own");
        }
    }

    [GameData]
    public void AfterAResetTheSmallerNumbersShowAndRankAnew()
    {
        var r = new Rig();
        r.Snap(M(8, 1_234_567), M(7, 2_000));
        r.Snap(M(8, 30), M(7, 500));
        Assert.That(r.Rows, Is.EqualTo("7=500 8=30 9=0"));
        r.Snap();
        Assert.That(r.Rows.Split(' '), Is.EquivalentTo(new[] { "7=0", "8=0", "9=0" }), "nobody has a count yet");
    }

    [GameData]
    public void AMeterWhoseCountStopsGoesBackToItsOwn()
    {
        var r = new Rig();
        r.Choices.Toggle(MeterDialog.Party, SnapshotFigure.Kills);
        r.Choices.SetTheme(SnapshotTheme.Yellow);
        string own = r.Meter.Title;
        r.Snap(M(8, 100));
        Assert.That((r.Meter.Columns, r.Meter.Tint != 0, r.Meter.Title != own), Is.EqualTo((1, true, true)));
        r.Book.Clear();
        r.Show();
        Assert.That((r.Meter.Columns, r.Meter.Tint, r.Meter.Title), Is.EqualTo((0, 0u, own)));
        Assert.That(r.Meter.Picked, Is.Null);
    }

    [Test]
    public void TheChoicesAreKept()
    {
        var folder = new Folder();
        var a = new SnapshotMeterChoices(folder);
        a.SetTheme(SnapshotTheme.Yellow);
        a.SetBossOnly(MeterDialog.Solo, true);
        a.NextValue(MeterDialog.Solo);
        a.Toggle(MeterDialog.Party, SnapshotFigure.OwnDamage);
        a.Toggle(MeterDialog.Party, SnapshotFigure.Healing);
        var b = new SnapshotMeterChoices(folder);
        Assert.That((b.Theme, b.Of(MeterDialog.Solo).BossOnly, b.Of(MeterDialog.Party).BossOnly), Is.EqualTo((SnapshotTheme.Yellow, true, false)));
        Assert.That(b.Of(MeterDialog.Solo).Value, Is.EqualTo(SnapshotFigure.PerSecond));
        Assert.That(b.Of(MeterDialog.Party).Columns, Is.EqualTo(new[] { SnapshotFigure.OwnDamage, SnapshotFigure.Healing }));
        Assert.That(folder.Files.Keys, Is.EqualTo(new[] { SnapshotMeterChoices.File }));
    }

    [TestCase("")]
    [TestCase("<Other/>")]
    [TestCase("<SnapshotMeter theme='yellow'><party value='3'")]
    [TestCase("\0\u0001\uffff not a file of ours")]
    [TestCase("<SnapshotMeter><party value='99999999999'/><partyColumn/></SnapshotMeter>")]
    [TestCase("<SnapshotMeter theme='green'><party value='77' bossOnly='x'/><partyColumn of='-1'/><partyColumn of='3'/><partyColumn of='3'/></SnapshotMeter>")]
    public void ABrokenFileIsReadAsFarAsItMakesSense(string text)
    {
        var folder = new Folder();
        folder.Files[SnapshotMeterChoices.File] = text;
        var c = new SnapshotMeterChoices(folder);
        Assert.That((c.Theme, c.Of(MeterDialog.Party).Value), Is.EqualTo((SnapshotTheme.Dark, SnapshotFigure.Damage)));
        Assert.That(c.Of(MeterDialog.Party).Columns.Count, Is.EqualTo(text.Contains("of=") ? 1 : 0));
    }

    [TestCase(0, "0")]
    [TestCase(9999, "9,999")]
    [TestCase(10000, "10.0K")]
    [TestCase(99999, "99.9K")]
    [TestCase(123456, "123K")]
    [TestCase(1234567, "1.2M")]
    [TestCase(-45678, "-45.6K")]
    [TestCase(98_765_432_100, "98.7B")]
    [TestCase(1_234_567_890_123_456, "1234T")]
    [TestCase(long.MinValue, "-9223372T")]
    [TestCase(long.MaxValue, "9223372T")]
    public void AColumnsNumberIsShort(long value, string text)
    {
        Span<char> to = stackalloc char[32];
        Assert.That(to[..SnapshotMeterFigures.WriteShort(to, value, false)].ToString(), Is.EqualTo(text));
        to[..SnapshotMeterFigures.Write(to, value, false)].ToString();
    }

    [GameData]
    public void AFullPartyWithFourColumnsMakesNoGarbage()
    {
        var r = new Rig(members: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
        foreach (var f in new[] { SnapshotFigure.HitRate, SnapshotFigure.PerSecond, SnapshotFigure.Kills, SnapshotFigure.OwnDamage }) r.Choices.Toggle(MeterDialog.Party, f);
        var bodies = Enumerable.Range(0, 40).Select(s => SnapshotMeterFixture.Snapshot(MeterDialog.Party, [1, 2, 3, 4, 5, 6, 7, 8, 9, 10], s)).ToArray();
        for (int i = 0; i < 200; i++) Pass(i);
        long bytes = Alloc.Least(() => { for (int i = 0; i < 200; i++) Pass(i); });
        Assert.That(bytes, Is.Zero);

        void Pass(int i)
        {
            r.Now += 100;
            r.Book.Read(bodies[i % bodies.Length]);
            r.Book.Tick();
            r.Show();
            r.Meter.Step(16);
        }
    }
}
