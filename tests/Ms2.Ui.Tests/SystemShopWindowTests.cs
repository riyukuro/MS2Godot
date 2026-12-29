using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The small window beside someone who fishes or plays, as the engine draws it for a mouse, over the real controller (needs MS2_DATA).</summary>
[DataFixture]
public class SystemShopWindowTests
{
    static (ProgressHand Hand, SystemShopController C) Open(int mode, uint auto)
    {
        var model = ProgressData.Of.Model(50);
        int bait = model.Tables.Items.Ids().First(id => model.Tables.Items.Get(id) is { StringTag: { Length: > 0 } tag } && ItemTags.ByName(tag) == 100);
        var c = new SystemShopController
        {
            Mode = mode, HasAutoFishingBuff = static () => true, CanPlayEnsemble = static () => true, GetAutoFishingCount = () => (int)auto, GetAutoInstrumentCount = () => auto, GetBaitId = () => bait,
            FindBaitItem = id => InventoryController.ToItem(new Ms2.Net.Packets.EquipItem { Id = id, Uid = 8, Rarity = 1, Amount = 12 }, model.Tables.Items),
        };
        var view = new SystemShopView();
        c.Native = view;
        var hand = new ProgressHand(c, model, false, () => { var h = new SystemShopWindowHost(c, view, static () => { }); return (h, h.Window); }, null);
        if (mode == 4) c.RefreshFishing(); else c.RefreshInstrument();
        return (hand, c);
    }

    [TestCase(4)]
    [TestCase(5)]
    [GameData]
    public void TheSignOfTheTimeThatGoesOnExplainsItself(int mode)
    {
        var (hand, c) = Open(mode, 5);
        var tips = new List<object[]>();
        hand.PcHost.Player.External = (name, args) => { if (name == "Tooltip") tips.Add(args); return null; };
        var at = hand.Pc.PlaceOf(new PlaceHit((int)PlayHelpSpot.Icon, 0));
        Assert.That(at, Is.Not.Null);
        TestContext.Out.WriteLine(at + " " + hand.Pc.HitTest(at.Value.X + 10, at.Value.Y + 10));
        hand.Pc.MouseMove(at.Value.X + 10, at.Value.Y + 10);
        hand.Run(0.1);
        Assert.That(tips.Any(static t => t[0] is "createTooltip"), Is.True, "tips: " + tips.Count);
        hand.Close();
    }
}
