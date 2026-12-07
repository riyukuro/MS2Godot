using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UICashShopDialog (uicashshopdialog, 0x4ebc, uicashshopdialog.cpp), Cash packet (KMS 0xAD/0x6A, GMS2 0xAF/0x6B),
/// and GameMenu entry 16 ("cashshop"). External charge stays a no-op with the client's message.
/// </summary>
[DataFixture]
public class CashShopDialogTests
{
    // Runtime failing-before proofs: compile on old code (NotPortedListed / TryInbound false), pass after port.
    [Test]
    public void GameMenuCashShopEntryAndOpcodesResolve()
    {
        var entry = GameMenuTable.Defs.Single(d => d.Id == 16);
        Assert.That(entry.Name, Is.EqualTo("cashshop"));
        Assert.That(GameMenuBindings.StateOf(entry), Is.EqualTo(GameMenuBindings.State.Bound));
        Assert.That(GameMenuBindings.DialogOf(entry, _ => true), Is.EqualTo(0x4ebc));

        Assert.That(ProtocolProfile.Kms2525.TryInbound(0xAD, out var kmsIn), Is.True);
        Assert.That(kmsIn.ToString(), Is.EqualTo("Cash"));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0xAF, out var gmsIn), Is.True);
        Assert.That(gmsIn.ToString(), Is.EqualTo("Cash"));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Cash), Is.EqualTo((ushort)0x6A));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Cash), Is.EqualTo((ushort)0x6B));
    }

    [Test]
    public void CashPacketReadsKmsServerRepliesAndWritesOpenRequests()
    {
        var prod = CashPacket.Read(new ByteReader(new byte[] { 0, 0, 0, 0, 0 }));
        Assert.That(prod.Kind, Is.EqualTo(CashPacketKind.SaleList));
        Assert.That(prod.SaleProducts, Is.Empty);

        var bal = CashPacket.Read(new ByteReader(new byte[] { 1, 1, 0, 0, 0, 0xE8, 0x03, 0, 0 }));
        Assert.That(bal.Kind, Is.EqualTo(CashPacketKind.Balance));
        Assert.That(bal.ResultCode, Is.EqualTo(1));
        Assert.That(bal.CashBalance, Is.EqualTo(1000));

        var inv = CashPacket.Read(new ByteReader(new byte[] { 5, 1, 0, 0, 0, 2, 0, 0, 0, 0, 0, 0, 0 }));
        Assert.That(inv.Kind, Is.EqualTo(CashPacketKind.InventoryPage));
        Assert.That(inv.Page, Is.EqualTo(2));
        Assert.That(inv.InventoryProducts, Is.Empty);

        var enabledOff = CashPacket.Read(new ByteReader(new byte[] { 9, 0 }));
        Assert.That(enabledOff.Kind, Is.EqualTo(CashPacketKind.Enabled));
        Assert.That(enabledOff.EnabledFlag, Is.False);

        static byte[] OutBytes(IOutPacket p)
        {
            var w = new ByteWriter();
            p.Write(w);
            return w.Buffer.AsSpan(0, w.Length).ToArray();
        }
        Assert.That(OutBytes(CashRequest.SaleProducts()), Is.EqualTo(new byte[] { 0 }));
        Assert.That(OutBytes(CashRequest.Balance()), Is.EqualTo(new byte[] { 1 }));
        Assert.That(OutBytes(CashRequest.InventoryPage(1)), Is.EqualTo(new byte[] { 5, 1, 0, 0, 0 }));
    }

    [Test, GameData]
    public void CashShopOpensSendsMode1Mode0Mode5PagesAndKeepsChargeAsNoOp()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var src = TestData.Movies(packs);
        var tables = GameTables.Shared(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        var state = new CashMarketState();
        var sent = new List<IOutPacket>();
        var boxes = new List<int>();

        var c = new CashShopDialogController(state)
        {
            Send = p => sent.Add(p),
            ShowBoxId = id => boxes.Add(id),
        };
        var (rt, player) = src.Open(c.Movie, x => x.Budget = 40_000_000);
        player.StageW = 1280; player.StageH = 720;
        var host = new UiHost(player, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        try
        {
            for (int i = 0; i < 10; i++) player.Tick();
            // UICashShopDialog::OnLoadComplete (uicashshopdialog.cpp:424-426): 1, 0, 5(1).
            Assert.That(sent, Is.EqualTo(new IOutPacket[]
            {
                CashRequest.Balance(),
                CashRequest.SaleProducts(),
                CashRequest.InventoryPage(1),
            }));

            state.Apply(CashPacket.Read(new ByteReader(new byte[] { 1, 1, 0, 0, 0, 0xFA, 0x00, 0, 0 })));
            Assert.That(c.Cash, Is.EqualTo(250));

            state.Apply(CashPacket.Read(new ByteReader(new byte[] { 0, 0, 0, 0, 0 })));
            state.Apply(CashPacket.Read(new ByteReader(new byte[] { 5, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 })));

            sent.Clear();
            Assert.That(c.OnCallback("onPrevPage", Array.Empty<object>()), Is.True);
            Assert.That(sent, Is.Empty, "page 1 cannot go to previous page");

            Assert.That(c.OnCallback("onNextPage", Array.Empty<object>()), Is.True);
            Assert.That(sent, Is.EqualTo(new IOutPacket[] { CashRequest.InventoryPage(2) }));

            // External charge button stays a no-op with client message (no real-money flow).
            sent.Clear();
            Assert.That(c.OnCallback("onChargeCash", Array.Empty<object>()), Is.True);
            Assert.That(sent, Is.Empty);
            Assert.That(boxes, Is.EqualTo(new[] { CashShopDialogController.ClosedBoxStringId }));
        }
        finally
        {
            host.Unload();
        }
    }
}
