using Maple2.PacketLib.Tools;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<DungeonPopupRewardController, PopupRewardWindow, PhonePopupRewardWindow, PopupRewardModel>;

/// <summary>The weekly reward's details drawn by the engine, as the desktop's window and as the phone's page.</summary>
[DataFixture]
public class PopupRewardWindowTests
{
    static readonly bool[] Forms = { false, true };
    static readonly PerDataSet<PackSet> packs = new();
    internal static readonly PopupRewardPlaces Wide = new(1393, 218, 50, new(1358, 11, 26, 27), new(26, 167, 148, 38), 194, 57, true, new(166, 56, 22, 22));
    const long Now = 1_000_000;

    sealed class Case
    {
        public Bench B;
        public DungeonRewardEnv Env;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public int Chat;

        /// <summary>A box answered as the box window does it: it is gone, then its answer is told.</summary>
        public void Answer(int button) { var b = Boxes[^1]; Boxes.Remove(b); b.Callback(button, b); B.Settle(); }
        public void Reset(int times = 1)
        {
            if (B.Pc != null) B.Press(B.Pc.At.Reset, times); else B.Tap("reset", times);
        }
    }

    static Case Make(bool phone, int weekly = 0, bool reset = true, double text = 1, PhoneScreen? screen = null, PopupRewardPlaces places = null)
    {
        var set = packs.Value ??= TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(set, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        if (reset) model.Features.Add(DungeonUnitedReward.ResetFeature);
        var k = new Case();
        var book = new DungeonRecordBook { ServerTime = () => Now, CharacterId = () => 77, Rooms = tables.DungeonRooms };
        Weekly(book, weekly);
        k.Env = new DungeonRewardEnv
        {
            Records = book, LocalLevel = () => 60, ServerTime = () => Now, Send = k.Sent.Add, ShowBox = k.Boxes.Add, ChatLine = (_, _) => k.Chat++,
            BoxShown = k.Boxes.Contains, CloseBox = b => k.Boxes.Remove(b),
        };
        k.B = new Bench(new DungeonPopupRewardController(k.Env), model, c => new PopupRewardWindowHost(c, places ?? Wide), static kit => new PhonePopupRewardWindow(kit), phone, text, screen);
        return k;
    }

    static void Weekly(DungeonRecordBook book, int weekly)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write((byte)6); w.Write(DungeonUnitedReward.WeeklyRecordRoom); w.Write(Now + 100000); w.Write((byte)weekly); w.Write((byte)0); w.Write(Now + 100000);
        w.Write((byte)0); w.Write((byte)0); w.Write(0); w.Write(0); w.Write(-1); w.Write(0); w.Write(-1L); w.Write((byte)0);
        book.Apply(RoomDungeonReply.Read(new ByteReader(ms.ToArray()), ProtocolProfile.Kms2525));
    }

    [Test, GameData]
    public void ItShowsWhatThePanelHolds()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, weekly: 5);
            var (m, r) = (k.B.Model, k.B.C.Reward);
            Assert.That(m.Steps, Has.Count.EqualTo(r.Steps.Count).And.Not.Empty);
            Assert.That(m.Weekly, Is.EqualTo(r.WeeklyText).And.Not.Empty);
            Assert.That((m.Daily, m.DailyVisible, m.Gauge), Is.EqualTo((r.DailyText, true, r.GaugeWidth)));
            for (int i = 0; i < m.Steps.Count; i++)
            {
                Assert.That(m.Steps[i].Reached, Is.EqualTo(r.Steps[i].Row.RewardCount <= 5), "step " + i);
                Assert.That(m.Steps[i].X, Is.EqualTo((double)r.Steps[i].Row.UiPosX));
                Assert.That(m.Steps[i].Count, Is.EqualTo(r.Steps[i].Count).And.Not.Empty);
                Assert.That(m.Steps[i].Binding != null, Is.EqualTo(r.Steps[i].ItemId != 0));
                if (m.Steps[i].Binding is not { } slot) continue;
                Assert.That(k.B.C.SlotMembers(slot, new()), Is.True, slot);
                Assert.That(k.B.C.GetSlotTooltip(slot), Is.Not.Null, slot);
            }
            Assert.That(m.Steps.Any(static s => s.Reached) && m.Steps.Any(static s => !s.Reached), Is.True);
            if (phone) Assert.That(k.B.Phone.Title, Is.Not.Empty);
            if (phone) Assert.That(k.B.Words, Does.Contain(PhoneMarkup.Text(m.Weekly)).And.Contain(PhoneMarkup.Text(m.Steps[^1].Count)));
        }
    }

    [Test, GameData]
    public void TheResetAsksOnceAndItsYesGoesOutOnce()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Reset(2);
            Assert.That(k.Boxes, Has.Count.EqualTo(1), "a double press asks once");
            Assert.That(k.Sent, Is.Empty);
            k.Answer(1);
            Assert.That(k.Sent, Is.Empty, "a no sends nothing");
            k.Reset();
            var box = k.Boxes.Single();
            k.Answer(0);
            box.Callback(0, box);
            Assert.That(k.Sent, Has.Count.EqualTo(1).And.All.InstanceOf<RoomDungeonUnitedRewardResetRequest>(), "one yes, one request");
            Assert.That(k.B.Model.ResetEnabled, Is.False);
            k.Reset(2);
            Assert.That(k.Boxes, Is.Empty, "no second question before the answer");

            Weekly(k.Env.Records, 0);
            k.B.C.OnRewardPacket(0x17);
            Assert.That((k.B.Model.ResetEnabled, k.Chat), Is.EqualTo((true, 1)));
            k.B.Settle();
            k.Reset();
            k.Answer(0);
            Assert.That(k.Sent, Has.Count.EqualTo(2), "the next week's reset goes out again");
            k.B.C.OnResetRefused();
            Assert.That((k.B.Model.ResetEnabled, k.Chat), Is.EqualTo((true, 1)), "a refusal frees the button and says nothing in the chat");
        }
    }

    [Test, GameData]
    public void TheCountsBeginAgainAtTheirResetAndFollowAClear()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, 3);
            long now = Now;
            k.Env.ServerTime = k.Env.Records.ServerTime = () => now;
            string three = k.B.Model.Weekly;
            Weekly(k.Env.Records, 5);
            k.B.C.OnRewardPacket(6);
            Assert.That(k.B.Model.Weekly, Is.Not.EqualTo(three), "a clear while it is open");
            string five = k.B.Model.Weekly;
            now += 99_999;
            k.B.C.Tick();
            Assert.That(k.B.Model.Weekly, Is.EqualTo(five));
            now++;
            k.B.C.Tick();
            Assert.That(k.B.Model.Weekly, Is.EqualTo(Make(phone).B.Model.Weekly), "the week is over");
        }
    }

    [Test, GameData]
    public void AResetTheServerNeverAnswersIsGivenUpAfterAWhile()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            long now = 1000;
            k.Env.Waiting.Now = () => now;
            k.Reset();
            k.Answer(0);
            now += 4900;
            k.B.C.Tick();
            Assert.That(k.B.Model.ResetEnabled, Is.False, "still waiting");
            now += 200;
            k.B.C.Tick();
            Assert.That(k.B.Model.ResetEnabled, Is.True, "given up");
            k.B.Settle();
            k.Reset();
            k.Answer(0);
            Assert.That(k.Sent, Has.Count.EqualTo(2));
        }
    }

    [Test, GameData]
    public void ItClosesWithItsQuestionOpenOrItsRequestOut()
    {
        foreach (bool phone in Forms)
            foreach (bool sent in Forms)
            {
                var k = Make(phone);
                k.Reset();
                if (sent) k.Answer(0);
                k.B.C.EscapeKey();
                k.B.Settle();
                Assert.That(k.B.C.IsClosed, Is.True);
                Assert.That(k.Boxes, Is.Empty, "the question went with its window");
                k.B.C.OnRewardPacket(0x17);
                k.B.C.OnResetRefused();
                Assert.That((k.Chat, k.Sent.Count), Is.EqualTo((0, sent ? 1 : 0)), "a late answer changes nothing");
            }
    }

    [Test, GameData]
    public void WithoutTheFeatureThereIsNoReset()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, reset: false);
            Assert.That(k.B.Model.ResetVisible, Is.False);
            if (phone) Assert.That(k.B.Find("reset"), Is.Null);
            else { k.Reset(); Assert.That(k.Boxes, Is.Empty); }
        }
    }

    /// <summary>The button stands at the foot of its area as on every page, and the steps in the middle of theirs.</summary>
    [Test, GameData]
    public void ThePagesButtonIsAtTheFootAndTheStepsInTheMiddle()
    {
        var page = Make(true).B.Phone;
        int gap = page.Kit.M.Gap;
        var left = page.Areas.Single(static a => a.Parts.Any(static p => p.Name == "reset"));
        Assert.That(left.Box.Bottom - left.Parts.Single(static p => p.Name == "reset").Box.Bottom, Is.EqualTo(gap));
        var right = page.Areas.Single(static a => a.List?.Parts.Count > 0);
        var (view, first, last) = (right.List.View, right.List.Parts.Min(static p => p.Box.Y), right.List.Parts.Max(static p => p.Box.Bottom));
        Assert.That(view.Y + (first + last) / 2.0, Is.EqualTo(right.Box.Y + right.Box.H / 2.0).Within(2 * gap));
    }

    [Test, GameData]
    public void TheCrossClosesItOnce()
    {
        var k = Make(false);
        int closed = 0;
        k.B.C.Unloaded += () => closed++;
        k.B.Press(k.B.Pc.At.Close, 2);
        k.B.Settle();
        Assert.That((k.B.C.IsClosed, closed), Is.EqualTo((true, 1)));
    }

    [Test, GameData]
    public void ThePadReachesTheItemsTheResetAndTheCross()
    {
        var k = Make(false);
        k.B.Pad();
        Assert.That(k.Boxes, Is.Empty);
    }

    [Test, GameData]
    public void ThePageFitsEveryPhone()
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
            foreach (double text in new[] { 1, 1.5, 2 })
                Make(true, 5, text: text, screen: screen).B.FitsFingers();
    }

    [Test, GameData]
    public void ThePhonesColumnsKeepTheirSides([Range(0, 11)] int more)
    {
        foreach (double text in new[] { 1, 1.5, 2 })
        {
            var k = Make(true, 5, text: text, screen: new PhoneScreen(1280 + more, 720, 270));
            foreach (string part in new[] { "item ", "gauge " }) k.B.KeepsSides(part);
        }
    }

    [Test, GameData]
    public void AnItemIsLookedAtOnThePage()
    {
        var k = Make(true);
        int i = k.B.Model.Steps.ToList().FindIndex(static s => s.Binding != null);
        k.B.Tap("item " + i);
        Assert.That(k.B.Phone.Popup, Is.Not.Null);
        Assert.That(k.B.Model.StepBack(), Is.True, "Back closes the details first");
        Assert.That(k.B.C.IsClosed, Is.False);
    }

    [Test, GameData]
    public void TheWindowIsWholeOnEveryStage() => Make(false).B.StaysWhole();
}
