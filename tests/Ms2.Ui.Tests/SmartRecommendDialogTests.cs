using System.Xml.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UISmartRecommendNotifyDialog (0x4e9e, uismartrecommendnotifydialog), UISmartRecommendBillingDialog (0x4e9f,
/// uismartrecommendbillingdialog), CSmartRecommendShopTable (table/smartrecommendshop.xml), and SmartRecommendBilling
/// packet (KMS 0xA0/0x64, GMS2 0xA2/0x65).
/// </summary>
[DataFixture]
public class SmartRecommendDialogTests
{
    // Runtime failing-before proof: compiles on old code (TryInbound returns false on old code).
    [Test]
    public void SmartRecommendBillingOpcodesResolveOnBothProfiles()
    {
        Assert.That(ProtocolProfile.Kms2525.TryInbound(0xA0, out var kmsIn), Is.True);
        Assert.That(kmsIn.ToString(), Is.EqualTo("SmartRecommendBilling"));
        Assert.That(ProtocolProfile.Gms2.TryInbound(0xA2, out var gmsIn), Is.True);
        Assert.That(gmsIn.ToString(), Is.EqualTo("SmartRecommendBilling"));
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.SmartRecommendBilling), Is.EqualTo((ushort)0x64));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.SmartRecommendBilling), Is.EqualTo((ushort)0x65));
    }

    [Test]
    public void SmartRecommendTableAndPacketsRoundTrip()
    {
        var doc = XDocument.Parse("""
            <ms2>
              <recommend code="101" itemID="20000001" itemRank="2" itemCount="5"
                         itemDescription="desc" storeDescription="store" buyButtonText="buy"
                         npcImageType="1" requireMoney="5000" requireItemID="0" requireItemRank="1" requireItemCount="0" />
            </ms2>
            """);
        var table = SmartRecommendShopTable.Parse(doc);
        var row = table.Find(101);
        Assert.That(row, Is.Not.Null);
        Assert.That(row.ItemId, Is.EqualTo(20000001));
        Assert.That(row.ItemRank, Is.EqualTo(2));
        Assert.That(row.ItemCount, Is.EqualTo(5));
        Assert.That(row.RequireMoney, Is.EqualTo(5000));

        var w = new ByteWriter();
        new SmartRecommendBillingRequest(101).Write(w);
        Assert.That(w.Buffer.AsSpan(0, w.Length).ToArray(), Is.EqualTo(new byte[] { 0, 101, 0, 0, 0 }));

        var ok = SmartRecommendBillingReply.Read(new ByteReader(new byte[] { 1 }));
        Assert.That(ok.Accepted, Is.True);
        var no = SmartRecommendBillingReply.Read(new ByteReader(new byte[] { 0 }));
        Assert.That(no.Accepted, Is.False);
        Assert.Throws<PacketLayoutException>(() => SmartRecommendBillingReply.Read(new ByteReader(new byte[] { 1, 0 })));
    }

    [Test, GameData]
    public void NotifyAndBillingDialogsLoadValidateCostSendAndCloseOnAccept()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var src = TestData.Movies(packs);
        var tables = GameTables.Shared(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        int anyItemId = tables.Vip.BenefitItems[0].ItemId;
        var offer = new SmartRecommendItem(
            Code: 7, ItemId: anyItemId, ItemRank: 1, ItemCount: 2,
            ItemDescription: "offer desc", StoreDescription: "store desc", BuyButtonText: "buy now",
            NpcImageType: 1, RequireMoney: 1000, RequireItemId: 0, RequireItemRank: 1, RequireItemCount: 0);

        SmartRecommendItem handedToBilling = null;
        var sounds = new List<string>();
        uint tick = 100;
        var notify = new SmartRecommendNotifyDialogController
        {
            OpenBilling = i => handedToBilling = i,
            PlaySound = s => sounds.Add(s),
            ServerTick = () => tick,
            CloseDelayMs = () => 500,
        };
        notify.SetItem(offer);

        var sent = new List<IOutPacket>();
        var notices = new List<int>();
        bool acceptedFired = false;
        long mesos = 500;
        var billing = new SmartRecommendBillingDialogController
        {
            Send = p => sent.Add(p),
            PlayerMesos = () => mesos,
            SystemNoticeId = id => notices.Add(id),
            OnPurchaseAccepted = _ => acceptedFired = true,
        };
        billing.SetItem(offer);

        var (nRt, nPlayer) = src.Open(notify.Movie, x => x.Budget = 40_000_000);
        nPlayer.StageW = 1280; nPlayer.StageH = 720;
        var notifyHost = new UiHost(nPlayer, notify, model);
        var (bRt, bPlayer) = src.Open(billing.Movie, x => x.Budget = 40_000_000);
        bPlayer.StageW = 1280; bPlayer.StageH = 720;
        var billingHost = new UiHost(bPlayer, billing, model);
        Assert.That(notifyHost.Load(), Is.True, "notify load: " + string.Join("; ", nRt.Errors));
        Assert.That(billingHost.Load(), Is.True, "billing load: " + string.Join("; ", bRt.Errors));
        try
        {
            for (int i = 0; i < 10; i++) { nPlayer.Tick(); bPlayer.Tick(); }
            Assert.That(sounds, Does.Contain(SmartRecommendNotifyDialogController.NotifyOpenSound));
            Assert.That(notify.OnCallback("OnBuy", Array.Empty<object>()), Is.True);
            Assert.That(handedToBilling, Is.EqualTo(offer));

            // Rejected: not enough mesos -> notice 0x34, sends nothing.
            Assert.That(billing.OnCallback("OnConfirm", Array.Empty<object>()), Is.False);
            Assert.That(notices, Is.EqualTo(new[] { SmartRecommendBillingDialogController.LackMesoNoticeId }));
            Assert.That(sent, Is.Empty);

            // Allowed: enough mesos -> sends SmartRecommendBillingRequest(7).
            mesos = 2000;
            Assert.That(billing.OnCallback("OnConfirm", Array.Empty<object>()), Is.True);
            Assert.That(sent, Is.EqualTo(new IOutPacket[] { new SmartRecommendBillingRequest(7) }));

            // Accepted reply triggers OnPurchaseAccepted and closes billing dialog.
            billing.OnPacket(new SmartRecommendBillingReply(true));
            Assert.That(acceptedFired, Is.True);
            Assert.That(billing.IsClosed, Is.True);

            // Auto-close timer on notify toast.
            tick = 700;
            notify.Tick();
        }
        finally
        {
            billingHost.Unload();
            notifyHost.Unload();
        }
    }

    [Test, GameData]
    public void DoubleClickConfirmSendsOnceUntilRejectedReply()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var src = TestData.Movies(packs);
        var tables = GameTables.Shared(packs, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        int anyItemId = tables.Vip.BenefitItems[0].ItemId;
        var offer = new SmartRecommendItem(
            Code: 9, ItemId: anyItemId, ItemRank: 1, ItemCount: 1,
            ItemDescription: "desc", StoreDescription: "store", BuyButtonText: "buy",
            NpcImageType: 1, RequireMoney: 1000, RequireItemId: 0, RequireItemRank: 1, RequireItemCount: 0);

        var sent = new List<IOutPacket>();
        var billing = new SmartRecommendBillingDialogController
        {
            Send = p => sent.Add(p),
            PlayerMesos = () => 5000,
        };
        billing.SetItem(offer);

        var (bRt, bPlayer) = src.Open(billing.Movie, x => x.Budget = 40_000_000);
        bPlayer.StageW = 1280; bPlayer.StageH = 720;
        var billingHost = new UiHost(bPlayer, billing, model);
        Assert.That(billingHost.Load(), Is.True, "billing load: " + string.Join("; ", bRt.Errors));
        try
        {
            for (int i = 0; i < 10; i++) bPlayer.Tick();
            Assert.That(billing.OnCallback("OnConfirm", Array.Empty<object>()), Is.True);
            Assert.That(billing.OnCallback("OnConfirm", Array.Empty<object>()), Is.False,
                "second confirm while reply is pending must not send a duplicate request");
            Assert.That(sent.Count, Is.EqualTo(1));

            // Rejected reply clears the in-flight guard without closing the dialog.
            billing.OnPacket(new SmartRecommendBillingReply(false));
            Assert.That(billing.IsClosed, Is.False);
            Assert.That(billing.OnCallback("OnConfirm", Array.Empty<object>()), Is.True);
            Assert.That(sent.Count, Is.EqualTo(2));
        }
        finally
        {
            billingHost.Unload();
        }
    }
}
