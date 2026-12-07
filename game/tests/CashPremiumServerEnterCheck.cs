using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/cash_premium_server_enter.tscn): populates Vip, PcBang, and CashMarket state on a
/// LiveSession as Character A, then drives LiveSession.TakeEntry (ServerEnter) for a character switch and verifies all
/// three states are cleared before entry.Replay (UIPcBangDialog::OnGameStart @0x141322c00, uipcbangdialog.cpp:130, 398).
/// Quits with 0 when all checks pass, else 1.
/// </summary>
public partial class CashPremiumServerEnterCheck : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();

    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add("threw " + e); }
        foreach (var f in fails) GD.Print("cash_premium_server_enter FAIL: " + f);
        GD.Print(fails.Count == 0 ? "cash_premium_server_enter OK" : $"cash_premium_server_enter {fails.Count} failures");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var live = new LiveSession();
        AddChild(live);

        // Populate Character A's VIP, PC bang, and cash shop state.
        live.Vip.ApplyClaimedList(new[] { 101, 102 });
        live.Vip.ApplyGoodsRemaining(new[] { (1001, 2) });
        live.PcBang.Apply(new PcBangBonus(
            PcBangBonusKind.Info, 0, 1, 1000, 120_000, 0x01, 100000006,
            new[] { new PcBangPlayBonus(20000001, 1, 1, 0, 60_000, 0) },
            new[] { new PcBangGiftItem(20000002, 1, 1, 7) },
            Show: false, PlayedIndex: 0, RewardGiftId: 0, NoticeCode: 0), featurePcBangEnabled: true, serverTick: 1000);
        live.CashMarket.Apply(CashPacket.Read(new ByteReader(new byte[] { 1, 1, 0, 0, 0, 0xFA, 0x00, 0, 0 })));
        live.CashMarket.Apply(CashPacket.Read(new ByteReader(new byte[] { 9, 0 })));

        Check(live.Vip.ClaimedIds.Count == 2 && live.Vip.GoodsReady, "precondition: Vip state populated");
        Check(live.PcBang.PcBangGrade == 1 && live.PcBang.PlayBonuses.Count == 1 && live.PcBang.Gifts.Count == 1, "precondition: PcBang state populated");
        Check(live.CashMarket.Balance == 250 && !live.CashMarket.Enabled, "precondition: CashMarket state populated");

        // Drive ServerEnter via LiveSession.TakeEntry (the character-switch entry path).
        var enter = new ServerEnter
        {
            ObjectId = 20000002,
            CharacterId = 20000002,
            Channel = 1,
            Wallet = new long[14],
            UnlockedMaps = Array.Empty<int>(),
            UnlockedTaxis = Array.Empty<int>(),
        };
        var field = new RequestFieldEnter(0, 2000001, 0, 0, 0, 0, default, default, 0);
        var gameEntry = new GameEntry(enter, null, field);
        typeof(LiveSession).GetField("entry", Private)!.SetValue(live, gameEntry);
        typeof(LiveSession).GetMethod("TakeEntry", Private)!.Invoke(live, null);

        Check(live.Vip.ClaimedIds.Count == 0, $"Vip.ClaimedIds not cleared after ServerEnter (count={live.Vip.ClaimedIds.Count})");
        Check(live.Vip.GoodsRemaining.Count == 0, $"Vip.GoodsRemaining not cleared after ServerEnter (count={live.Vip.GoodsRemaining.Count})");
        Check(!live.Vip.GoodsReady, "Vip.GoodsReady still true after ServerEnter");

        Check(live.PcBang.PcBangGrade == -1, $"PcBang.PcBangGrade expected -1 after ServerEnter, got {live.PcBang.PcBangGrade}");
        Check(!live.PcBang.IsPcBang, "PcBang.IsPcBang still true after ServerEnter");
        Check(live.PcBang.PlayBonuses.Count == 0, $"PcBang.PlayBonuses not cleared (count={live.PcBang.PlayBonuses.Count})");
        Check(live.PcBang.Gifts.Count == 0, $"PcBang.Gifts not cleared (count={live.PcBang.Gifts.Count})");
        Check(live.PcBang.ReceivableCount == 0, $"PcBang.ReceivableCount expected 0, got {live.PcBang.ReceivableCount}");

        Check(live.CashMarket.Balance == 0, $"CashMarket.Balance expected 0 after ServerEnter, got {live.CashMarket.Balance}");
        Check(live.CashMarket.Enabled, "CashMarket.Enabled expected true after ServerEnter");
        Check(live.CashMarket.InventoryPage == 1, $"CashMarket.InventoryPage expected 1, got {live.CashMarket.InventoryPage}");
        Check(live.CashMarket.SaleProducts.Count == 0, $"CashMarket.SaleProducts not cleared (count={live.CashMarket.SaleProducts.Count})");
        Check(live.CashMarket.InventoryProducts.Count == 0, $"CashMarket.InventoryProducts not cleared (count={live.CashMarket.InventoryProducts.Count})");
    }
}
