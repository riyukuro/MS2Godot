using System.Reflection;
using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Runtime state-reset and lifecycle checks for VIP, PC bang, and cash shop session state.
/// </summary>
public class CashPremiumRuntimeTests
{
    /// <summary>
    /// Verifies VipState.Reset, PcBangState.ResetSession, and CashMarketState.Reset clear character-scoped state
    /// (paired with headless scene check game/tests/cash_premium_server_enter.tscn driving LiveSession.TakeEntry).
    /// </summary>
    [Test]
    public void StateResetClearsVipPcBangAndCashMarketState()
    {
        var vip = new VipState();
        vip.ApplyClaimedList(new[] { 101, 102 });
        vip.ApplyGoodsRemaining(new[] { (1001, 2) });
        vip.Reset();
        Assert.That(vip.ClaimedIds, Is.Empty);
        Assert.That(vip.GoodsRemaining, Is.Empty);
        Assert.That(vip.GoodsReady, Is.False);

        var pcBang = new PcBangState();
        var info = new PcBangBonus(
            PcBangBonusKind.Info, 0, 1, 1000, 120_000, 0x01, 100000006,
            new[] { new PcBangPlayBonus(20000001, 1, 1, 0, 60_000, 0) },
            new[] { new PcBangGiftItem(20000002, 1, 1, 7) },
            Show: false, PlayedIndex: 0, RewardGiftId: 0, NoticeCode: 0);
        pcBang.Apply(info, featurePcBangEnabled: true, serverTick: 1000);
        Assert.That(pcBang.PcBangGrade, Is.EqualTo(1));
        pcBang.ResetSession();
        Assert.That(pcBang.PcBangGrade, Is.EqualTo(-1));
        Assert.That(pcBang.IsPcBang, Is.False);
        Assert.That(pcBang.PlayBonuses, Is.Empty);
        Assert.That(pcBang.Gifts, Is.Empty);
        Assert.That(pcBang.ReceivableCount, Is.EqualTo(0));

        var cash = new CashMarketState();
        cash.Apply(CashPacket.Read(new ByteReader(new byte[] { 1, 1, 0, 0, 0, 0xFA, 0x00, 0, 0 })));
        cash.Apply(CashPacket.Read(new ByteReader(new byte[] { 9, 0 })));
        Assert.That(cash.Balance, Is.EqualTo(250));
        Assert.That(cash.Enabled, Is.False);
        cash.Reset();
        Assert.That(cash.Balance, Is.EqualTo(0));
        Assert.That(cash.Enabled, Is.True);
        Assert.That(cash.InventoryPage, Is.EqualTo(1));
        Assert.That(cash.SaleProducts, Is.Empty);
        Assert.That(cash.InventoryProducts, Is.Empty);
    }

    /// <summary>
    /// Controllers subscribe to session-lived VipState / PcBangState / CashMarketState events only in OnLoadComplete,
    /// so a failed movie load (where OnLoadComplete never runs and CloseAtOnce returns without raising Unloaded) leaves
    /// zero dangling subscriptions on session state.
    /// </summary>
    [Test]
    public void FailedMovieLoadDoesNotLeakSessionSubscriptions()
    {
        static int SubscriberCount(object target, string eventName)
        {
            var f = target.GetType().GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(f, Is.Not.Null, $"{target.GetType().Name}.{eventName} field not found");
            return f.GetValue(target) is Delegate d ? d.GetInvocationList().Length : 0;
        }

        var vipState = new VipState();
        var vip = new VipDialogController(vipState);
        vip.CloseAtOnce();
        Assert.That(SubscriberCount(vipState, nameof(VipState.ClaimedListChanged)), Is.EqualTo(0), "VipDialogController leaked ClaimedListChanged");
        Assert.That(SubscriberCount(vipState, nameof(VipState.BenefitClaimed)), Is.EqualTo(0), "VipDialogController leaked BenefitClaimed");

        var vipGoods = new VipGoodsShopDialogController(vipState);
        vipGoods.CloseAtOnce();
        Assert.That(SubscriberCount(vipState, nameof(VipState.GoodsListChanged)), Is.EqualTo(0), "VipGoodsShopDialogController leaked GoodsListChanged");
        Assert.That(SubscriberCount(vipState, nameof(VipState.GoodsPurchased)), Is.EqualTo(0), "VipGoodsShopDialogController leaked GoodsPurchased");

        var pcBangState = new PcBangState();
        bool rewardShown = false;
        var pcBang = new PcBangDialogController(pcBangState) { ShowRewardBox = _ => rewardShown = true };
        pcBang.CloseAtOnce();
        Assert.That(SubscriberCount(pcBangState, nameof(PcBangState.Changed)), Is.EqualTo(0), "PcBangDialogController leaked Changed");
        Assert.That(SubscriberCount(pcBangState, nameof(PcBangState.StatusUpdated)), Is.EqualTo(0), "PcBangDialogController leaked StatusUpdated");
        Assert.That(SubscriberCount(pcBangState, nameof(PcBangState.Played)), Is.EqualTo(0), "PcBangDialogController leaked Played");
        Assert.That(SubscriberCount(pcBangState, nameof(PcBangState.RewardReceived)), Is.EqualTo(0), "PcBangDialogController leaked RewardReceived");
        pcBangState.Apply(new PcBangBonus(PcBangBonusKind.Info, 0, 1, 0, 0, 0, 0,
            Array.Empty<PcBangPlayBonus>(), new[] { new PcBangGiftItem(20000001, 1, 1, 7) }, false, 0, 0, 0), true, 0);
        pcBangState.Apply(new PcBangBonus(PcBangBonusKind.Reward, 2, 0, 0, 0, 0, 0,
            Array.Empty<PcBangPlayBonus>(), Array.Empty<PcBangGiftItem>(), false, 0, 7, 0), true, 0);
        Assert.That(rewardShown, Is.False, "unloaded PcBangDialogController must not react to RewardReceived");

        var cashState = new CashMarketState();
        var cash = new CashShopDialogController(cashState);
        cash.CloseAtOnce();
        Assert.That(SubscriberCount(cashState, nameof(CashMarketState.SaleListChanged)), Is.EqualTo(0), "CashShopDialogController leaked SaleListChanged");
        Assert.That(SubscriberCount(cashState, nameof(CashMarketState.BalanceChanged)), Is.EqualTo(0), "CashShopDialogController leaked BalanceChanged");
        Assert.That(SubscriberCount(cashState, nameof(CashMarketState.InventoryPageChanged)), Is.EqualTo(0), "CashShopDialogController leaked InventoryPageChanged");
        Assert.That(SubscriberCount(cashState, nameof(CashMarketState.BuySucceeded)), Is.EqualTo(0), "CashShopDialogController leaked BuySucceeded");
        cashState.Apply(CashPacket.Read(new ByteReader(new byte[] { 1, 1, 0, 0, 0, 0xFA, 0x00, 0, 0 })));
        Assert.That(cash.Cash, Is.EqualTo(0), "unloaded CashShopDialogController must not react to BalanceChanged");
    }
}
