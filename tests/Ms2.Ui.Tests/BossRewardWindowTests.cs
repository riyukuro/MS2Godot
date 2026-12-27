using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<BossRewardPreviewDialogController, BossRewardWindow, PhoneBossRewardWindow, BossRewardModel>;

/// <summary>The rewards of a field boss in the engine's own window, on the desktop and on a phone.</summary>
[DataFixture]
public class BossRewardWindowTests
{
    static readonly bool[] Forms = { false, true };

    static Bench Open(bool phone, bool player = true, double text = 1, PhoneScreen? screen = null)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        var npcs = NpcTable.For(packs, "en");
        int npc = tables.RewardPreviews.BossIds.OrderByDescending(id => tables.RewardPreviews.GetBoss(id).Count).ThenBy(static id => id).First();
        var first = tables.RewardPreviews.GetBoss(npc)[0];
        var model = new UiModel(tables) { HasLocalPlayer = player };
        model.Player.JobGroup = first.ReqJobs.Count > 0 ? first.ReqJobs[0] : 1;
        model.Player.Level = Math.Max(1, first.ReqLevelLow);
        var c = new BossRewardPreviewDialogController { Npcs = npcs, Previews = tables.RewardPreviews };
        Assert.That(c.SetNpcId(npc), Is.True);
        return new(c, model, static c => new BossRewardWindowHost(c), static kit => new PhoneBossRewardWindow(kit), phone, text, screen);
    }

    [Test, GameData]
    public void ItShowsWhatTheControllerHas()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone);
            var npc = b.C.Npcs.Find(b.C.NpcId);
            Assert.That((b.Model.Portrait, b.Model.Slots.Count), Is.EqualTo((npc.Portrait ?? "", BossRewardPreviewDialogController.SlotCount)));
            Assert.That(b.Model.Title, Is.Not.Empty);
            Assert.That(b.C.Items, Is.Not.Empty);
            var members = new List<(string Name, object Value)>();
            for (int i = 0; i < b.Model.Slots.Count; i++)
                Assert.That(b.C.SlotMembers(b.Model.Slots[i], members), Is.EqualTo(i < b.C.Items.Count), "slot " + i);
            Assert.That(b.C.SlotMembers("no slot", members), Is.False);
        }
    }

    [Test, GameData]
    public void WithoutAPlayerTheSlotsAreEmpty()
    {
        foreach (bool phone in Forms)
        {
            var b = Open(phone, player: false);
            Assert.That((b.C.Items.Count, b.Model.Slots.Count), Is.EqualTo((0, BossRewardPreviewDialogController.SlotCount)));
        }
    }

    /// <summary>The longest name keeps the page's margin at both sides, also in the largest letters.</summary>
    [Test, GameData]
    public void ALongNameKeepsThePagesMargin()
    {
        foreach (double text in new[] { 1, 1.5, 2 })
        {
            var b = Open(true, text: text);
            for (int letters = 10; letters < 60; letters++)
            {
                b.Model.SetTitle(new string('m', letters));
                b.Phone.Settle();
                var area = b.Phone.Areas.Single(static a => a.Parts.Any(static p => p.Name == "name 0"));
                foreach (var p in area.Parts.Where(static p => p.Name.StartsWith("name ", StringComparison.Ordinal)))
                    Assert.That(Math.Min(p.Box.X - area.Box.X, area.Box.Right - p.Box.Right), Is.GreaterThanOrEqualTo(2 * b.Phone.Kit.M.Gap - 1), $"{letters} letters, text {text}");
            }
        }
    }

    [Test, GameData]
    public void TheCrossClosesItOnce()
    {
        var b = Open(false);
        int closed = 0;
        b.Pc.CloseAsked += () => closed++;
        b.Pc.MouseDown(399, 23);
        b.Pc.MouseUp(200, 300, false);
        Assert.That(closed, Is.Zero, "let go beside it");
        b.Press(BossRewardWindow.CloseBox);
        Assert.That((closed, b.C.IsClosed, b.C.NpcId), Is.EqualTo((1, true, 0)));
    }

    [Test, GameData]
    public void EscapeAndThePagesCrossCloseIt()
    {
        var b = Open(false);
        Assert.That(b.C.EscapeKey(), Is.True);
        Assert.That(b.C.IsClosed, Is.True);
        b = Open(true);
        b.Tap("close");
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void ThePadReachesTheItemsAndTheCross()
    {
        Assert.That((BossRewardPart)Open(false).Pad().At.Kind, Is.EqualTo(BossRewardPart.Slot));
    }

    [Test, GameData]
    public void ThePageFitsEveryPhone()
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
            foreach (double text in new[] { 1, 1.5, 2 })
            {
                var b = Open(true, text: text, screen: screen);
                b.FitsFingers();
                Assert.That(b.Find("item 0"), Is.Not.Null);
                Assert.That(b.Find("item 17"), Is.Not.Null);
            }
    }

    [Test, GameData]
    public void AnItemIsLookedAtOnThePage()
    {
        var b = Open(true);
        b.Tap("item 0");
        Assert.That(b.Model.StepBack(), Is.True, "Back closes the item's page first");
        Assert.That(b.C.IsClosed, Is.False);
        Assert.That(b.Model.StepBack(), Is.False);
    }

    [Test, GameData]
    public void TheWindowIsWholeOnEveryStage() => Open(false).StaysWhole();
}
