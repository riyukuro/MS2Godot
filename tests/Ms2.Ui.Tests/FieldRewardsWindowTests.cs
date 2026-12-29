using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<RewardDashboardDialogController, FieldRewardsWindow, PhoneFieldRewardsWindow, FieldRewardsModel>;

/// <summary>The field rewards in the engine's own window, on the desktop and on a phone: the list by level band, the pick, the numbers
/// of the server and the time left.</summary>
[DataFixture]
public class FieldRewardsWindowTests
{
    static readonly bool[] Forms = { false, true };
    static readonly FieldRewardItem[] NoItems = [];
    const int Low = 2000051, Mid = 2000023, Next = 2000062;

    int seconds;
    FieldRewardBook book;
    int[] ids;

    /// <summary>Three fields in two bands: the lowest gives one item, the next three of which one is not in the data, the last nothing.</summary>
    Bench Open(bool phone, double text = 1, PhoneScreen? screen = null, int items = 0, int fields = 0, bool empty = false)
    {
        var tables = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
        ids = UiFixture.InventoryItems().Select(static i => i.Id).Concat(tables.Items.Ids().Order()).Where(i => tables.Items.Get(i) != null).Distinct().Take(20).ToArray();
        seconds = 5400;
        book = new FieldRewardBook { Clock = () => 0 };
        var levels = new Dictionary<int, int> { [Mid] = 25, [Low] = 4, [Next] = 27 };
        var list = new List<(int, int, FieldRewardItem[])>
        {
            (Mid, 40, [new(ids[0], 1, 5, 0), new(999999999, 1, 8, 0), new(ids[1], 1, 1234, 0)]),
            (Low, 12, items > 0 ? ids.Take(items).Select(static (id, i) => new FieldRewardItem(id, 1, 5 + i, 0)).ToArray() : [new(ids[2], 1, 9, 0)]), (Next, 0, NoItems),
        };
        for (int i = 0; i < fields; i++) { list.Add((3000000 + i, 1, NoItems)); levels[3000000 + i] = 30; }
        if (!empty) book.Apply(At(FieldRewardBookTests.Snapshot(7, list.ToArray())));
        var c = new RewardDashboardDialogController { Book = book, MapLevel = m => levels[m] };
        return new(c, new UiModel(tables) { HasLocalPlayer = true }, static c => new FieldRewardsWindowHost(c), static kit => new PhoneFieldRewardsWindow(kit), phone, text, screen);
    }

    FieldRewardMessage At(FieldRewardMessage m) { m.SecondsLeft = seconds; return m; }

    static PhoneArea Side(Bench b, string name) => b.Phone.Areas.First(a => a.Name == name);
    static int RowOf(Bench b, int map) => b.Model.Rows.FindIndex(r => r.MapId == map);

    static void Pick(Bench b, int map)
    {
        if (b.Phone != null) { b.Tap("field " + map); return; }
        b.Pc.List.Show(RowOf(b, map), (int)FieldRewardsWindow.RowHeight);
        b.Press(FieldRewardsWindow.ListX + 30, b.Pc.List.YOf(RowOf(b, map)) + 15);
    }

    [Test, GameData]
    public void TheListGoesByBandAndTheFirstFieldIsPicked()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            Assert.That(b.Model.Rows.Select(static r => (r.MapId, r.Min, r.Max)), Is.EqualTo(new[] { (-1, 1, 9), (Low, 0, 0), (-1, 20, 29), (Mid, 0, 0), (Next, 0, 0) })
                .Using<(int Map, int Min, int Max)>(static (a, e) => a.Map == e.Map && (a.Map >= 0 || (a.Min, a.Max) == (e.Min, e.Max))));
            Assert.That((b.C.SelectedMap, b.Model.Selected, b.Model.Shown, b.Model.DropsLeft), Is.EqualTo((Low, Low, true, 12)));
            Assert.That(b.Model.Name, Is.Not.Empty);
            Assert.That((b.Model.Slots.Count, b.Model.AmountOf(0), b.Model.AmountOf(1)), Is.EqualTo((1, "9", "")));
        }
    }

    [Test, GameData]
    public void APressPicksAFieldAndAHeadingDoesNothing()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            int picks = 0;
            var picked = b.Model.Picked;
            b.Model.Picked = m => { picks++; picked(m); };
            if (!phone)
            {
                b.Press(FieldRewardsWindow.ListX + 30, b.Pc.List.YOf(0) + 15);
                b.Press(FieldRewardsWindow.ListX + 30, b.Pc.List.YOf(2) + 15);
            }
            else Assert.That((b.Find("band 0")!.Value.Part.Clicks, b.Find("band 0")!.Value.Part.Tap), Is.EqualTo((false, (Action)null)));
            b.Model.Pick(0);
            Pick(b, Low);
            Assert.That((picks, b.C.SelectedMap), Is.EqualTo((0, Low)), "headings and the field that is shown");
            Pick(b, Mid);
            Pick(b, Mid);
            Assert.That((picks, b.C.SelectedMap, b.Model.Selected), Is.EqualTo((1, Mid, Mid)));
            Assert.That(b.C.Items.Select(static i => i.Data.Id), Is.EqualTo(new[] { ids[0], ids[1] }), "an item without data takes no slot");
            Assert.That((b.Model.Slots.Count, b.Model.AmountOf(0), b.Model.AmountOf(1)), Is.EqualTo((2, "5", "1234")));
            Pick(b, Next);
            Assert.That((b.C.SelectedMap, b.Model.Slots.Count, b.Model.Shown), Is.EqualTo((Next, 0, true)), "a field without an item");
        }
    }

    [Test, GameData]
    public void TheSlotsShowTheirItems()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone, items: 20);
            Assert.That(b.Model.Slots, Has.Count.EqualTo(BossRewardPreviewDialogController.SlotCount), "what the window has places for");
            var members = new List<(string Name, object Value)>();
            foreach (string slot in b.Model.Slots) Assert.That(b.C.SlotMembers(slot, members), Is.True, slot);
            Assert.That(b.C.SlotMembers("no slot", members), Is.False);
            if (phone) { b.Tap("item 0"); Assert.That((b.Model.StepBack(), b.C.IsClosed), Is.EqualTo((true, false)), "Back closes the item's page first"); }
            else Assert.That(b.Pc.HitTest(FieldRewardsWindow.SlotX + 30, FieldRewardsWindow.SlotY + 30).Part, Is.EqualTo((int)FieldRewardsPart.Slot));
        }
    }

    [Test, GameData]
    public void NumbersOfTheServerShowAtOnceAndKeepTheSlots()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            Pick(b, Mid);
            var slots = b.Model.Slots.ToList();
            book.Apply(FieldRewardBookTests.Update(7, Mid, ids[0], 4, 39));
            Assert.That((b.Model.AmountOf(0), b.Model.AmountOf(1), b.Model.DropsLeft), Is.EqualTo(("4", "1234", 39)));
            book.Apply(FieldRewardBookTests.Update(7, Mid, 999999999, 1, 38));
            Assert.That((b.Model.AmountOf(0), b.Model.AmountOf(1), b.Model.DropsLeft), Is.EqualTo(("4", "1234", 38)), "the item without data shifts no amount");
            Assert.That(b.Model.Slots, Is.EqualTo(slots));
            if (phone)
            {
                var shown = new List<(string Name, object Value)>();
                Assert.That(b.Phone.ShownOn(b.Model.Slots[1], shown), Is.True);
                Assert.That(shown.Where(m => m.Name == "itemCount").Select(m => m.Value), Is.EqualTo(new object[] { "1234" }), "the amount stands on the item");
            }
            b.Settle();
            book.Apply(FieldRewardBookTests.Update(7, Low, ids[2], 3, 3));
            Assert.That((b.Model.AmountOf(0), b.Model.DropsLeft), Is.EqualTo(("4", 38)), "another field's");
            if (!phone) Assert.That(b.Pc.TakeMarks(), Is.EqualTo(PlacedMarks.None));
        }
    }

    [Test, GameData]
    public void ANewListKeepsThePickAndAClearEmptiesIt()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            Pick(b, Mid);
            book.Apply(At(FieldRewardBookTests.Snapshot(8, (Next, 5, NoItems), (Mid, 6, NoItems))));
            Assert.That((b.C.SelectedMap, b.Model.Selected, b.Model.DropsLeft, b.Model.Slots.Count), Is.EqualTo((Mid, Mid, 6, 0)));
            book.Apply(At(FieldRewardBookTests.Snapshot(9, (Next, 5, NoItems))));
            Assert.That(b.C.SelectedMap, Is.EqualTo(Next), "the pick is gone: the first one");
            book.Clear();
            Assert.That((b.C.SelectedMap, b.Model.Selected, b.Model.Shown, b.Model.Name, b.Model.Rows.Count, b.Model.Slots.Count), Is.EqualTo((-1, -1, false, "", 0, 0)));
            Assert.That((b.Model.LevelText(static k => k), b.Model.TimeText(static k => k), b.Model.DropsText(static k => k)), Is.EqualTo(("", "", "")));
            if (phone) Assert.That(b.Find("hint 0"), Is.Not.Null, "the page says what it is for");
            Assert.That(b.C.EscapeKey(), Is.True);
            Assert.That(b.C.IsClosed, Is.True);
            Assert.That(() => book.Apply(At(FieldRewardBookTests.Snapshot(10, (Mid, 5, NoItems)))), Throws.Nothing, "a closed window no longer listens");
        }
        var none = Open(false, empty: true);
        Assert.That((none.C.SelectedMap, none.Model.Rows.Count), Is.EqualTo((-1, 0)), "nothing came yet");
    }

    /// <summary>The time is drawn again when another minute begins, and at no other moment.</summary>
    [Test, GameData]
    public void TheTimeGoesByTheMinute()
    {
        static string Two(string k) => "{0}:{1}";
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            int left = 5400;
            b.Model.SecondsLeft = () => left;
            b.Settle();
            Assert.That(b.Model.TimeText(Two), Is.EqualTo("1:30"));
            int Drawn()
            {
                if (b.Phone != null) Side(b, "field").Dirty = false;
                b.C.Tick();
                b.Host.Advance(.05);
                b.Phone?.Settle();
                return b.Phone != null ? Side(b, "field").Dirty ? 1 : 0 : b.Pc.TakeMarks() == PlacedMarks.None ? 0 : 1;
            }
            Assert.That(Drawn(), Is.Zero);
            left = 5341;
            Assert.That((Drawn(), b.Model.TimeText(Two)), Is.EqualTo((0, "1:30")), "a begun minute counts");
            left = 5340;
            Assert.That((Drawn(), b.Model.TimeText(Two)), Is.EqualTo((1, "1:29")));
            Assert.That(Drawn(), Is.Zero);
            left = -5;
            Assert.That((Drawn(), b.Model.TimeText(Two)), Is.EqualTo((1, "0:0")));
        }
    }

    [Test]
    public void TheBandsWordsAreTheMovies()
    {
        static string Key(string k) => k + " {0} {1}";
        Assert.That(FieldRewardsModel.LabelOf(new(-1, "", 20, 29), Key), Is.EqualTo("$s_reward_dashboard_level_band 20 29"));
        Assert.That(FieldRewardsModel.LabelOf(new(-1, "", 70, 0), Key), Does.StartWith("$s_reward_dashboard_level_band_open 70"));
        Assert.That(FieldRewardsModel.LabelOf(new(5, "A field", 0, 0), Key), Is.EqualTo("A field"));
    }

    [Test, GameData]
    public void TheCrossClosesItOnce()
    {
        var b = Open(false);
        int closed = 0;
        b.Pc.CloseAsked += () => closed++;
        b.Pc.MouseDown(730, 28);
        b.Pc.MouseUp(400, 300, false);
        Assert.That(closed, Is.Zero, "let go beside it");
        b.Press(730, 28);
        Assert.That((closed, b.C.IsClosed), Is.EqualTo((1, true)));
        b = Open(true);
        b.Tap("close");
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void TheWholeWindowStaysOnTheStage() => Open(false).StaysWhole();

    [Test, GameData]
    public void ThePadReachesTheFieldsAndTheItems()
    {
        var b = Open(false, items: 7);
        var at = PadWalk.On(b.Host).At;
        Assert.That(((FieldRewardsPart)at.Kind, at.Index), Is.EqualTo((FieldRewardsPart.Field, RowOf(b, Low))), "it begins on the chosen field");
        b.Pad();
    }

    [Test, GameData]
    public void ThePageFitsEveryPhone()
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
            foreach (double text in new[] { 1, 1.5, 2 })
            {
                var b = Open(true, text: text, screen: screen, items: 18, fields: 30);
                b.FitsFingers();
                var view = Side(b, "fields").List;
                Assert.That((view.View.H + b.Phone.Kit.M.Gap) % view.Row, Is.Zero, "whole rows at rest");
                Assert.That(b.Find("item 17"), Is.Not.Null);
                b.Tap("field 3000029");
                Assert.That(b.C.SelectedMap, Is.EqualTo(3000029));
            }
    }

    static string Words(string k) => k switch { "$s_reward_dashboard_next_refill" => "next {0}:{1}", "$s_reward_dashboard_ends_in" => "ends {0}:{1}", _ => k[(k.LastIndexOf('.') + 1)..] + "!" };

    /// <summary>The refills as the movie shows them (updateGuide): when the next one comes while one is to come, and the words on refills
    /// where there are more than one, else those on the drop rates.</summary>
    [Test, GameData]
    public void TheRefillsAreShownAsTheMovieDoes()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            var refill = (Seconds: 3900, All: 3, Come: 2);
            b.Model.Refill = () => refill;
            Pick(b, Mid);
            Assert.That((b.Model.RefillText(Words), b.Model.GuideText(Words), b.Model.GuideTip(Words)), Is.EqualTo(("next 1:5", "$s_reward_dashboard_refill_guide!", "$s_reward_dashboard_refill_tooltip!")));
            refill = (3900, 3, 3);
            Assert.That((b.Model.RefillText(Words), b.Model.Refills), Is.EqualTo(("", true)), "all came");
            refill = (0, 1, 1);
            Assert.That((b.Model.RefillText(Words), b.Model.GuideText(Words), b.Model.GuideTip(Words)), Is.EqualTo(("", "$s_reward_dashboard_drop_guide!", "$s_reward_dashboard_drop_tooltip!")));
            refill = (3900, 3, 2);
            Assert.That((b.Model.RefillText(static k => k), b.Model.GuideText(static k => k), b.Model.GuideTip(static k => k)), Is.EqualTo(("", "", "")), "files without the words");
            book.Clear();
            Assert.That((b.Model.RefillText(Words), b.Model.GuideText(Words), b.Model.GuideTip(Words)), Is.EqualTo(("", "", "")), "no field");
        }
    }

    /// <summary>The server's numbers reach the window, and a refill's minute draws it again.</summary>
    [Test, GameData]
    public void TheRefillTimeComesFromTheServerAndGoesByTheMinute()
    {
        var b = Open(false);
        Assert.That(b.Model.Refill(), Is.EqualTo((book.NextRefillSeconds, book.Refills, book.Refilled)));
        Assert.That((b.Model.Refills, b.Model.RefillMinutes), Is.EqualTo((true, 1)));
        int left = 600;
        b.Model.Refill = () => (left, 3, 1);
        b.C.Tick(); b.Settle(); b.Pc.TakeMarks();
        b.C.Tick();
        Assert.That(b.Pc.TakeMarks(), Is.EqualTo(PlacedMarks.None));
        left = 540;
        b.C.Tick();
        Assert.That((b.Pc.TakeMarks() != PlacedMarks.None, b.Model.RefillMinutes), Is.EqualTo((true, 9)));
    }

    /// <summary>The movie's info mark is a place with a tooltip; a movie without it leaves none, and a phone has a button that opens the
    /// words as a page.</summary>
    [Test, GameData]
    public void TheInfoMarkSaysHowTheRewardsCome()
    {
        var b = Open(false);
        Assert.That(b.Pc.HitTest(705, 112).Part, Is.Not.EqualTo((int)FieldRewardsPart.Info));
        b.Pc.PlaceInfo(700, 107);
        Assert.That(b.Pc.HitTest(705, 112).Part, Is.EqualTo((int)FieldRewardsPart.Info));
        book.Clear();
        Assert.That(b.Pc.HitTest(705, 112).Part, Is.Not.EqualTo((int)FieldRewardsPart.Info), "no field, no words");

        b = Open(true);
        b.Phone.Translate = static k => k;
        Pick(b, Mid);
        Assert.That((b.Find("guide"), b.Find("refill")), Is.EqualTo(((object)null, (object)null)), "files without the words");
        b.Phone.Translate = Words;
        Pick(b, Low);
        Assert.That(b.Find("refill"), Is.Not.Null);
        b.Tap("guide");
        Assert.That(b.Find("about 0 0"), Is.Not.Null);
        Assert.That((b.Model.StepBack(), b.C.IsClosed), Is.EqualTo((true, false)), "Back closes the words first");
    }

    /// <summary>On a phone the field's texts, the button and the squares begin at one left edge, with a row of squares that is full too.</summary>
    [Test, GameData]
    public void ThePhonesFieldHasOneLeftEdge()
    {
        foreach (int items in new[] { 0, 20 })
            foreach (double text in new[] { 1, 1.5 })
            {
                var b = Open(true, text, items: items);
                b.Phone.Translate = Words;
                Pick(b, Mid);
                Pick(b, Low);
                foreach (string part in new[] { "level", "drops", "guide", "possible", "item 0" })
                    Assert.That(b.Find(part)?.Box.X, Is.EqualTo(b.Find("name")!.Value.Box.X), $"{part}, {items} items, text {text}");
            }
    }
}
