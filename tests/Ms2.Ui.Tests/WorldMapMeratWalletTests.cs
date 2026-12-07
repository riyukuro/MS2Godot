using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The merat air taxi box's yes asks GetMeratBalance (CClientPlatformBase::vfunc_40, ms2clientplatformbase.cpp:316, and
/// CCashCallManager::FUN_140b030b0, cashcallmanager.cpp:124): the four account wallet kinds summed
/// (unit_14092f420_accountsessionstate.cpp:570,643). ServerEnter stores them (OnServerEnter, scenestategame.cpp:2088-2105), every Meret
/// updates them in place (OnMeret, :7032), whatever window is open: the balance must be the session character's, not a window's own.
/// </summary>
public partial class WorldMapTests
{
    static byte[] ServerEnterWithWallet(bool gms2, long[] wallet)
    {
        var w = new ByteWriter();
        w.WriteInt(7); w.WriteLong(99); w.WriteShort(3); w.WriteLong(10); w.WriteLong(11); w.WriteLong(12);
        foreach (long v in wallet) w.WriteLong(v);
        w.WriteUnicodeString("pic"); w.WriteByte(0);
        if (gms2) w.WriteByte(1);
        w.WriteShort(0); w.WriteShort(0);
        w.WriteLong(0);
        if (gms2) { for (int i = 0; i < 5; i++) w.WriteUnicodeString(""); }
        else foreach (var s in new[] { "g", "u1", "u2", "u3" }) w.WriteUnicodeString(s);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    static ServerEnter Enter(bool gms2, params long[] merats)
    {
        var wallet = new long[14];
        System.Array.Copy(merats, wallet, merats.Length);
        wallet[4] = 500;     // the red merat is apart
        return ServerEnter.Read(new ByteReader(ServerEnterWithWallet(gms2, wallet)), gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525);
    }

    static CashCallFacts MeratFacts(long balance) => new()
    {
        HasPlayer = true, StateId = 1, CanEnterCashCall = true, Visited = false, MeratAirTaxiFeature = true,
        MeratAirTaxiPrice = CashCall.DefaultMeratAirTaxiPrice, MeratBalance = balance,
    };

    [GameData]
    [TestCase(false)]
    [TestCase(true)]
    public void TheEnterPacketsWalletIsTheBalanceTheBoxAndTheCallRead(bool gms2)
    {
        var me = new MyCharacter();
        me.Apply(Enter(gms2, 100, 90, 100, 100));
        Assert.That(me.MeratWallet, Is.EqualTo(new long[] { 100, 90, 100, 100 }));
        Assert.That(me.MeratBalance, Is.EqualTo(390), "the four kinds summed, the red merat left out");
        var r = CashTaxiRig(false);
        var c = r.C;
        c.FeatureEnabled = id => id == CashCall.MeratAirTaxiFeature;
        // a window model built after the enter, as the HUD builds its own
        var p = c.Model.Player;
        p.SeedMerats(me);
        c.Merats = () => CurrencyWallet.Merat(p);
        c.OnCallback("OnCashTaxi", new object[] { r.Target });
        Assert.That(r.Boxes, Has.Count.EqualTo(1));
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Called, Is.EqualTo(new[] { (int)r.Target }), "390 merats from the enter packet: the call");
        Assert.That(CashCall.Start(MeratFacts(me.MeratBalance), out int kind, out _), Is.EqualTo(CashCall.Outcome.Call));
        Assert.That(kind, Is.EqualTo(CashCall.KindMerat));
        // an account with nothing in the wallet
        me.Apply(Enter(gms2, 0, 0, 0, 0));
        Assert.That(me.MeratBalance, Is.Zero, "a new enter replaces the wallet");
        Assert.That(CashCall.Start(MeratFacts(me.MeratBalance), out _, out _), Is.EqualTo(CashCall.Outcome.Refused));
    }

    [Test]
    [GameData]
    public void AMeretAfterTheWorldMapOpensMovesTheBoxFromRefusedToTheCall()
    {
        var me = new MyCharacter();
        me.Apply(Enter(false, 0, 0, 0, 0));
        var r = CashTaxiRig(false);
        var c = r.C;
        c.FeatureEnabled = id => id == CashCall.MeratAirTaxiFeature;
        var p = c.Model.Player;
        p.SeedMerats(me);
        var feed = new CurrencyFeed(c.Model);
        c.Merats = () => CurrencyWallet.Merat(p);
        c.OnCallback("OnCashTaxi", new object[] { r.Target });
        var box = r.Boxes[0];
        r.Boxes.Clear();
        box.Callback(0, box);
        Assert.That(r.Boxes.Select(b => b.Msg), Is.EqualTo(new[] { MessageBoxData.Common(0x35) }), "no merats: notice 0x35");
        Assert.That(CashCall.Start(MeratFacts(me.MeratBalance), out _, out _), Is.EqualTo(CashCall.Outcome.Refused));
        r.Boxes.Clear();

        // the four kinds arrive while the map is open: 100 + 90 + 100 + 100
        var meret = new MeretUpdate(100, 90, 100, 100, 390);
        me.Apply(meret); feed.OnMeret(meret);
        box.Callback(0, box);
        Assert.That(r.Called, Is.EqualTo(new[] { (int)r.Target }), "390 across the four kinds: the call");
        Assert.That(CashCall.Start(MeratFacts(me.MeratBalance), out int kind, out _), Is.EqualTo(CashCall.Outcome.Call));
        Assert.That(kind, Is.EqualTo(CashCall.KindMerat));
        r.Called.Clear();

        // spent down to nothing: refused again
        var spent = new MeretUpdate(0, 0, 0, 0, -390);
        me.Apply(spent); feed.OnMeret(spent);
        box.Callback(0, box);
        Assert.That(r.Called, Is.Empty);
        Assert.That(r.Boxes.Select(b => b.Msg), Is.EqualTo(new[] { MessageBoxData.Common(0x35) }));
        Assert.That(CashCall.Start(MeratFacts(me.MeratBalance), out _, out _), Is.EqualTo(CashCall.Outcome.Refused));
        r.Boxes.Clear();

        // red merats alone are not account merats
        var red = new MeretUseUpdate(500, 500);
        feed.OnMeretUse(red);
        box.Callback(0, box);
        Assert.That(r.Called, Is.Empty, "the red merat does not pay the taxi");
        Assert.That(me.MeratBalance, Is.Zero);
    }

    [Test]
    public void AMeretBeforeAWindowExistsIsStillThereWhenItIsBuilt()
    {
        var me = new MyCharacter();
        me.Apply(Enter(false, 0, 0, 0, 0));
        me.Apply(new MeretUpdate(5, 6, 7, 8, 26));     // an early Meret, before any HUD scene
        var p = new PlayerState();
        p.SeedMerats(me);
        Assert.That(p.MeratWallet, Is.EqualTo(new long[] { 5, 6, 7, 8 }));
        Assert.That(CurrencyWallet.Merat(p), Is.EqualTo(26));
        Assert.That(p.Merats, Is.EqualTo(26));
    }
}
