using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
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
}
