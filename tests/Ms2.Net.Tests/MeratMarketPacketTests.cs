using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The sends of the merat market's dialogs: the blueprint market's preview (UIBlueprintMarketDialog::RequestCube, RequestCube mode 0x44)
/// and its search (modes 0x1c and 0x69 over the search condition). The preview sender is new, so its test does not compile on the old code.
/// </summary>
public class MeratMarketPacketTests
{
    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }

    [Test]
    public void ThePreviewAsksForTheCubeMode44WithTheBlueprintUid()
    {
        var p = new BlueprintPreviewRequest(0x0102030405060708L);
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        Assert.That(Bytes(p), Is.EqualTo(new byte[] { 0x44, 8, 7, 6, 5, 4, 3, 2, 1 }));
    }

    [Test]
    public void ThePreviewHasANumberInBothProfiles()
    {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.RequestCube), Is.EqualTo((ushort)Outbound.RequestCube));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.RequestCube), Is.GreaterThan(0));
    }

    [Test]
    public void ABlueprintSearchWithoutATextIsMode1cAndWithATextMode69()
    {
        var cond = new MeratSearchCond(0, 3, 0, 0, "", 1, 1, 0, 0, 0);
        var none = Bytes(MeretMarketSearchRequest.Blueprint(cond));
        var text = Bytes(MeretMarketSearchRequest.Blueprint(cond with { Text = "ab" }));
        Assert.That(none[0], Is.EqualTo(0x1c));
        Assert.That(text[0], Is.EqualTo(0x69));
        Assert.That(text.Length, Is.EqualTo(none.Length + 5), "two utf-16 characters and the true bool of mode 0x69");
        Assert.That(text[^1], Is.EqualTo(1));
    }

    [Test]
    public void ThePageMovesTheConditionAndAStepBackShiftsItByFour()
    {
        var cond = new MeratSearchCond(0, 3, 0, 0, "", 1, 1, 0, 0, 0);
        Assert.That(MeratSearchCond.ForPage(cond, 7, false), Is.EqualTo(cond with { Page = 7, PageCopy = 7 }));
        Assert.That(MeratSearchCond.ForPage(cond, 7, true), Is.EqualTo(cond with { Page = 3, PageCopy = 7 }));
    }

    [Test]
    public void LimitedBundleBuyPacketMatchesClientLayoutForKmsAndGms2Opcodes()
    {
        var buy = new MeretMarketBuy
        {
            Kind = 1,
            PremiumId = 5001,
            UgcId = 0,
            Quantity = 1,
            Option = 0,
            BookmarkId = 0,
            Index = 0,
            Total = 1,
            ShopId = 0,
            Gift = 0,
            Receiver = "",
            Message = "",
            Price = 500,
            StarPoint = true,
            PayType = 3,
        };
        var req = new MeretMarketBuyRequest(buy);
        Assert.That(ProtocolProfile.Kms2525.Number(req.Op), Is.EqualTo(0x39));
        Assert.That(ProtocolProfile.Gms2.Number(req.Op), Is.EqualTo(0x3A));

        var wk = new ByteWriter();
        req.Write(wk, ProtocolProfile.Kms2525);
        var kms = wk.Buffer.AsSpan(0, wk.Length).ToArray();

        var wg = new ByteWriter();
        req.Write(wg, ProtocolProfile.Gms2);
        var gms = wg.Buffer.AsSpan(0, wg.Length).ToArray();

        // Mode 0x1e + BuyPacket: KMS includes 4 trailing ints (16 bytes); GMS2 stops right after PayType.
        Assert.That(kms[0], Is.EqualTo(0x1e));
        Assert.That(gms[0], Is.EqualTo(0x1e));
        Assert.That(kms.Length, Is.EqualTo(gms.Length + 16));
        Assert.That(kms.AsSpan(0, gms.Length).ToArray(), Is.EqualTo(gms));

        var rk = new ByteReader(kms, 1);
        var backKms = MeretMarketBuy.Read(rk, ProtocolProfile.Kms2525);
        rk.ExpectEnd("KMS limited bundle buy");
        Assert.That((backKms.Kind, backKms.PremiumId, backKms.Quantity, backKms.Total, backKms.Price, backKms.StarPoint, backKms.PayType),
            Is.EqualTo((1, 5001, 1, 1, 500L, true, 3)));

        var rg = new ByteReader(gms, 1);
        var backGms = MeretMarketBuy.Read(rg, ProtocolProfile.Gms2);
        rg.ExpectEnd("GMS2 limited bundle buy");
        Assert.That((backGms.Kind, backGms.PremiumId, backGms.Quantity, backGms.Total, backGms.Price, backGms.StarPoint, backGms.PayType),
            Is.EqualTo((1, 5001, 1, 1, 500L, true, 3)));
    }
}
