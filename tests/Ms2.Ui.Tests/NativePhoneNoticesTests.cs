using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;
using static Ms2.Ui.Hud.SystemTextController;

namespace Ms2.Ui.Tests;

/// <summary>The notice lines the engine draws, on a phone (<see cref="NativePhoneNotices"/>): the rules of the movie's lines
/// (<see cref="PhoneNoticesTests"/>), with letters of one width.</summary>
public class NativePhoneNoticesTests
{
    const string Long = "Either your level is too low or you have not finished the quests that belong to it, so you cannot see this yet, traveller.";
    static readonly PhoneScreen Big = new(3120, 1440, 512, 145);

    static NoticeRoom Room(double text = 1, float floor = 608) => NoticeRoom.Of(Big, text, 1, 0, floor, 773, 2512);

    /// <summary>Letters 11 units wide in rows of 30, in a field 700 wide.</summary>
    sealed class Letters(NativeSystemText lines) : INoticeLetters
    {
        public int Asked;
        public int Texts(int type) => type switch { SystemTextController.Quest => 3, Warning or GuildMegaphone or AiWarning => 2, _ => 1 };
        public (RectD Home, double Line, int Tail) Field(int type, int text) => (new(-350, 0, 700, 34), 30, 0);
        public int Rows(int type, int text, NoticeText at)
        {
            Asked++;
            var line = lines.Of(type);
            int n = (text switch { 0 => line.Text, 1 => line.Before, _ => line.Oldest }).Length;
            return Math.Max(1, (int)Math.Ceiling(n * 11 / (at.Box.W / at.Size - 4)));
        }
    }

    static (NativeSystemText Lines, NativePhoneNotices Phone, Letters Letters) Open()
    {
        var c = new SystemTextController { TickMs = () => 1000u };
        var host = new UiHost(NativeSystemText.NewHost(c).Player, c, new UiModel(null) { HasLocalPlayer = true });
        Assert.That(host.Load(), Is.True);
        var letters = new Letters(c.Native);
        return (c.Native, new NativePhoneNotices(c.Native, letters), letters);
    }

    static NoticeKind Kind(int type) => NoticeFit.Kinds.Single(k => k.Type == type);

    /// <summary>The rows of a line's newest text, in units under the movie's top.</summary>
    static (double Top, double Foot) Rows(NativePhoneNotices phone, int type)
    {
        var (kind, t) = (Kind(type), phone.Of(type, 0, out _));
        double top = (kind.Middle ? kind.Top + (34 - t.High) / 2 : kind.Top + t.Down) + phone.ClipOf(type, 0, 0).Y;
        return (top, top + t.High);
    }

    [Test]
    public void ALongTextStandsInTwoRowsBetweenTheEdges([Values(1, 1.5, 2)] double text, [Values(Warning, Info, Gm, GuildMegaphone, AiWarning, Interact, Letter)] int type)
    {
        var (lines, phone, _) = Open();
        var room = Room(text);
        lines.Say(type, Long);
        phone.Fit(room);
        var t = phone.Of(type, 0, out bool changed);
        Assert.That(changed, Is.True);
        Assert.That(phone.Of(type, 0, out changed), Is.EqualTo(t));
        Assert.That(changed, Is.False, "it is written once");
        Assert.That(t.Extra, Is.LessThanOrEqualTo(1));
        Assert.That(t.Box.W * room.Scale, Is.LessThanOrEqualTo(2 * room.Widest + 1));
        Assert.That(t.Box.X + t.Box.W / 2, Is.EqualTo(0).Within(.001), "about its own middle");
        var (_, foot) = Rows(phone, type);
        Assert.That(room.Top + foot * room.Scale, Is.LessThanOrEqualTo(608), "above the buttons");
    }

    [Test]
    public void LinesOfDifferentKindsStandApart([Values(1, 1.5)] double text, [Values(608, 420)] float floor)
    {
        var (lines, phone, _) = Open();
        int[] types = floor < 608 ? [GuildMegaphone, Warning] : [Gm, GuildMegaphone, Warning];
        foreach (int type in types) lines.Say(type, Long);
        var room = Room(text, floor);
        phone.Fit(room);
        var rows = types.Select(t => Rows(phone, t)).OrderBy(r => r.Top).ToList();
        for (int i = 1; i < rows.Count; i++) Assert.That(rows[i].Top, Is.GreaterThanOrEqualTo(rows[i - 1].Foot), string.Join(" ", rows));
        Assert.That(room.Top + rows[^1].Foot * room.Scale, Is.LessThanOrEqualTo(floor));
        Assert.That(room.Top + rows[0].Top * room.Scale, Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public void ALineKeepsItsPlaceWhenTheOneUnderItGoes()
    {
        var (lines, phone, _) = Open();
        var room = Room(1.5);
        lines.Say(Warning, Long);
        lines.StopClock();       // it stays
        lines.Say(GuildMegaphone, Long);
        phone.Fit(room);
        var before = Rows(phone, Warning);
        for (int i = 0; i < 400 && lines.Frame(GuildMegaphone) > 1; i++) lines.Turn();
        Assert.That(lines.Frame(GuildMegaphone), Is.EqualTo(1));
        phone.Fit(room);
        Assert.That(before.Top, Is.LessThan(Kind(Warning).Top), "it was raised");
        Assert.That(Rows(phone, Warning), Is.EqualTo(before));
    }

    [Test]
    public void TheQuestLinesGoUpByWhatTheOnesUnderThemTake()
    {
        var (lines, phone, _) = Open();
        foreach (string s in new[] { "first", Long + Long, "third" })
        {
            lines.Say(SystemTextController.Quest, s);
            for (int i = 0; i < 30; i++) lines.Turn();
        }
        Assert.That((lines.Of(SystemTextController.Quest).Oldest, lines.Of(SystemTextController.Quest).Text), Is.EqualTo(("first", "third")));
        phone.Fit(Room());
        var (middle, top) = (phone.Of(SystemTextController.Quest, 1, out _), phone.Of(SystemTextController.Quest, 2, out _));
        Assert.That(middle.Extra, Is.EqualTo(1));
        Assert.That(middle.Box.Y, Is.EqualTo(-30 * middle.Size).Within(.001), "two rows end where one did");
        Assert.That(top.Box.Y, Is.EqualTo(-30 * top.Size).Within(.001), "above both");
    }

    [Test]
    public void TheNameOfAFieldAndTheEmergencyLineKeepTheirOwnFields()
    {
        var (lines, phone, letters) = Open();
        lines.Say(FieldName, Long);
        lines.Say(Emergency, Long, 1);
        Assert.That(NativePhoneNotices.Showing(lines), Is.True);
        var room = Room(1.5);
        phone.Fit(room);
        Assert.That(letters.Asked, Is.Zero);
        Assert.That(NativePhoneNotices.IsFitted(FieldName) || NativePhoneNotices.IsFitted(Emergency), Is.False);
        var (x, _, size) = phone.ClipOf(Emergency, 0, 0);
        var place = NativePhoneNotices.Place(room, 0, 0);
        Assert.That(place.X + x * place.Scale, Is.GreaterThanOrEqualTo(145), "the art's left end");
        Assert.That(place.X + (x + 1920 * size) * place.Scale, Is.LessThanOrEqualTo(3120));
        lines.ShowFieldName(false);
        for (int i = 0; i < 700; i++) lines.Turn();
        Assert.That(NativePhoneNotices.Showing(lines), Is.False);
    }

    /// <summary>A warning rolls on by a clock: when its text has faded the line stands empty until the next tick.</summary>
    [Test]
    public void ALineThatHasFadedLeavesTheScreenToTheHelp([Values(Warning, SystemTextController.Quest)] int type)
    {
        var (lines, _, _) = Open();
        lines.Say(type, Long);
        int faded = 0, turns = 0;
        for (; turns < 1000 && lines.Showing; turns++)
        {
            lines.Turn();
            if (lines.Showing && !NativePhoneNotices.Showing(lines)) faded++;
            else if (!lines.Showing) Assert.That(NativePhoneNotices.Showing(lines), Is.False);
            else Assert.That(faded, Is.Zero, "it does not come back");
        }
        Assert.That(lines.Showing, Is.False);
        Assert.That(faded, Is.InRange(1, 96), "at most two ticks");
    }

    [Test]
    public void AStandingLineIsFittedOnceAndCostsNothing()
    {
        var (lines, phone, letters) = Open();
        lines.Say(Warning, Long);
        lines.Say(Gm, Long);
        var room = Room();
        phone.Fit(room);
        int asked = letters.Asked;
        Assert.That(asked, Is.Positive);
        Assert.That(Alloc.Least(() => { for (int i = 0; i < 1000; i++) if (NativePhoneNotices.Showing(lines)) phone.Fit(room); }), Is.Zero);
        Assert.That(letters.Asked, Is.EqualTo(asked));
        phone.Fit(Room(1.5));
        Assert.That(letters.Asked, Is.GreaterThan(asked), "another room");
        asked = letters.Asked;
        phone.Renew();
        phone.Fit(Room(1.5));
        Assert.That(letters.Asked, Is.GreaterThan(asked), "another font");
    }

    [Test]
    public void TheRoomIsHandedOnOnceAndTheTextsAreWrittenAgainWithoutIt()
    {
        var (lines, _, _) = Open();
        lines.TakeAnew();
        lines.PhoneRoom = Room();
        Assert.That(lines.TakeAnew(), Is.False, "the fitting itself says which texts changed");
        lines.Drawn();
        lines.PhoneRoom = Room();
        Assert.That(lines.Dirty, Is.False);
        lines.PhoneRoom = null;
        Assert.That((lines.Dirty, lines.TakeAnew()), Is.EqualTo((true, true)));
    }

    /// <summary>The older rows of a line stand above its newest one: what is above them begins higher.</summary>
    [Test]
    public void TheOlderRowsBelongToTheLinesHeight()
    {
        var kind = NoticeFit.Kinds[0];
        var height = new NoticeHeight();
        void Fit(double older)
        {
            height.Begin();
            height.Add(kind, 40, new NoticeText(new(0, 0, 300, 40), 18, High: 24), false, true);
            if (older > 0) height.Add(kind, 40, new NoticeText(new(0, 0, 300, 40), 18, High: older), true, true);
            height.End();
        }
        Fit(0);
        (double first, double last) = (height.First, height.Last);
        Fit(30);
        Assert.That((height.First, height.Last), Is.EqualTo((first - 30, last)));
    }
}
