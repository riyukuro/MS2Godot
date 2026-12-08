using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Wire;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// Wire tests for FieldBanner (RecvOp 0x113 KMS / 0x115 GMS2; scenestategame.cpp:1912, worldservice_1.cpp:8760)
/// and UGC banner packets (CUgcManager modes 0x00, 0x06, 0x07, 0x08, 0x12, 0x14; UgcBannerUploadRequest mode 1 kind 3).
/// </summary>
public class UgcBannerPacketTests
{
    [Test]
    public void FieldBannerOpcodeMatchesKmsAndGms2()
    {
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.FieldBanner), Is.EqualTo((ushort)0x0113));
        Assert.That(ProtocolProfile.Gms2.Number(Inbound.FieldBanner), Is.EqualTo((ushort)0x0115));
    }

    [Test]
    public void FieldBannerPacketReadsMode0AndMode1Entries()
    {
        var w = new ByteWriter();
        w.WriteByte(0);
        w.WriteInt(2);
        w.WriteInt(101);
        w.WriteByte(1);
        w.WriteInt(102);
        w.WriteByte(0);
        var p0 = FieldBannerPacket.Read(new ByteReader(w.ToArray()));
        Assert.That(p0.Mode, Is.EqualTo(0));
        Assert.That(p0.Entries.Count, Is.EqualTo(2));
        Assert.That(p0.Entries[0], Is.EqualTo((101u, true)));
        Assert.That(p0.Entries[1], Is.EqualTo((102u, false)));

        var w1 = new ByteWriter();
        w1.WriteByte(1);
        w1.WriteInt(205);
        w1.WriteByte(1);
        var p1 = FieldBannerPacket.Read(new ByteReader(w1.ToArray()));
        Assert.That(p1.Mode, Is.EqualTo(1));
        Assert.That(p1.Entries.Single(), Is.EqualTo((205u, true)));
    }

    [Test]
    public void UgcMessageReadsBannerModes()
    {
        // Mode 0x00: upload error
        var w0 = new ByteWriter();
        w0.WriteByte(0x00);
        w0.WriteByte(3);
        w0.WriteByte(5);
        var m0 = UgcMessage.Read(new ByteReader(w0.ToArray())) as UgcUploadError;
        Assert.That(m0, Is.EqualTo(new UgcUploadError(3, 5)));

        // Mode 0x14: pre-reserve
        var w14 = new ByteWriter();
        w14.WriteByte(0x14);
        w14.WriteLong(77);
        w14.WriteInt(2);
        new UgcBannerReserveSlot(11, 1, 77, 20261207, 14, 0).Write(w14);
        new UgcBannerReserveSlot(12, 1, 77, 20261207, 15, 0).Write(w14);
        var m14 = UgcMessage.Read(new ByteReader(w14.ToArray())) as UgcBannerPreReserve;
        Assert.That(m14, Is.Not.Null);
        Assert.That(m14!.BannerId, Is.EqualTo(77));
        Assert.That(m14.Reserves.Count, Is.EqualTo(2));
        Assert.That(m14.Reserves[0].Hour, Is.EqualTo(14));
        Assert.That(m14.Reserves[1].Key, Is.EqualTo(2026120700015UL));

        // Mode 0x08: reserve banner list
        var w8 = new ByteWriter();
        w8.WriteByte(0x08);
        w8.WriteLong(77);
        w8.WriteInt(1);
        w8.WriteLong(2026120700014L);
        w8.WriteUnicodeString("Tester");
        w8.WriteByte(0);
        var m8 = UgcMessage.Read(new ByteReader(w8.ToArray())) as UgcReserveBannerList;
        Assert.That(m8, Is.Not.Null);
        Assert.That(m8!.BannerId, Is.EqualTo(77));
        Assert.That(m8.Hours.Single(), Is.EqualTo(new UgcReserveBannerEntry(2026120700014UL, "Tester", 0)));

        // Mode 0x06: confirmed reserve keys
        var w6 = new ByteWriter();
        w6.WriteByte(0x06);
        w6.WriteLong(77);
        w6.WriteInt(1);
        w6.WriteLong(2026120700014L);
        var m6 = UgcMessage.Read(new ByteReader(w6.ToArray())) as UgcReserveBannersConfirmed;
        Assert.That(m6, Is.Not.Null);
        Assert.That(m6!.BannerId, Is.EqualTo(77));
        Assert.That(m6.Keys.Single(), Is.EqualTo(2026120700014UL));

        // Mode 0x07: banner registration
        var w7 = new ByteWriter();
        w7.WriteByte(0x07);
        w7.WriteLong(77);
        w7.WriteByte(1);
        WriteRegistBanner(w7, 77, "AdBanner", "http://cdn/ad.png");
        var m7 = UgcMessage.Read(new ByteReader(w7.ToArray())) as UgcBannerRegistration;
        Assert.That(m7, Is.Not.Null);
        Assert.That(m7!.BannerId, Is.EqualTo(77));
        Assert.That(m7.Banner?.UploadName, Is.EqualTo("AdBanner"));
        Assert.That(m7.Banner?.Url, Is.EqualTo("http://cdn/ad.png"));

        // Mode 0x12: loaded banners
        var w12 = new ByteWriter();
        w12.WriteByte(0x12);
        w12.WriteInt(1);
        w12.WriteByte(1);
        w12.WriteLong(5);
        w12.WriteUnicodeString("77");
        w12.WriteByte(1);
        w12.WriteInt(5000);
        w12.WriteLong(100);
        w12.WriteLong(200);
        w12.WriteUnicodeString("http://cdn/roll.png");
        w12.WriteUnicodeString("http://example.com");
        w12.WriteUnicodeString("Promo");
        w12.WriteInt(1);
        w12.WriteLong(77);
        w12.WriteByte(1);
        WriteRegistBanner(w12, 77, "AdBanner", "http://cdn/ad.png");
        w12.WriteInt(1);
        w12.WriteLong(77);
        w12.WriteInt(1);
        w12.WriteLong(2026120700015L);
        w12.WriteUnicodeString("Owner");
        w12.WriteByte(1);
        var m12 = UgcMessage.Read(new ByteReader(w12.ToArray())) as UgcBannersLoaded;
        Assert.That(m12, Is.Not.Null);
        Assert.That(m12!.RollingImages.Single().Title, Is.EqualTo("Promo"));
        Assert.That(m12.Registrations.Single().Banner?.UploadName, Is.EqualTo("AdBanner"));
        Assert.That(m12.Reservations.Single().Hours.Single().State, Is.EqualTo(1));
    }

    [Test]
    public void UgcBannerUploadRequestWritesSortedReserves()
    {
        var head = new UgcUploadHead(3, 1, 100, 200, 300, "banner", 0, "ugc/300.png");
        var req = new UgcBannerUploadRequest(head, 77, new[]
        {
            new UgcBannerReserveSlot(2, 1, 77, 20261207, 16, 0),
            new UgcBannerReserveSlot(1, 1, 77, 20261207, 14, 0),
        });
        var w = new ByteWriter();
        req.Write(w);
        var r = new ByteReader(w.ToArray());
        Assert.That(r.ReadByte(), Is.EqualTo(1));
        Assert.That(r.ReadLong(), Is.EqualTo(0));
        Assert.That(r.ReadByte(), Is.EqualTo(3));        // kind 3
        Assert.That(r.ReadShort(), Is.EqualTo(2));       // m_n1c
        Assert.That(r.ReadInt(), Is.EqualTo(1));
        Assert.That(r.ReadLong(), Is.EqualTo(100));
        Assert.That(r.ReadLong(), Is.EqualTo(200));
        _ = r.ReadUnicodeString();
        _ = r.ReadUnicodeString();
        Assert.That(r.ReadLong(), Is.EqualTo(300));
        Assert.That(r.ReadUnicodeString(), Is.EqualTo("banner"));
        Assert.That(r.ReadByte(), Is.EqualTo(0));
        Assert.That(r.ReadByte(), Is.EqualTo(0xff));
        Assert.That(r.ReadUnicodeString(), Is.EqualTo("ugc/300.png"));
        Assert.That(r.ReadLong(), Is.EqualTo(77));
        Assert.That(r.ReadByte(), Is.EqualTo(2));
        Assert.That(UgcBannerReserveSlot.Read(r).Hour, Is.EqualTo(14));
        Assert.That(UgcBannerReserveSlot.Read(r).Hour, Is.EqualTo(16));
        Assert.That(r.Available, Is.EqualTo(0));
    }

    [Test]
    public void BannerRecordsReadTheUploadPathOnKmsOnly()
    {
        // CUgcUploadProxy::Read (ugcdef.cpp:278-296) reads the path; the GMS2 server's active banner slot writes none
        foreach (var gms2 in new[] { false, true })
        {
            var profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
            var w7 = new ByteWriter();
            w7.WriteByte(0x07);
            w7.WriteLong(77);
            w7.WriteByte(1);
            WriteRegistBanner(w7, 77, "AdBanner", "http://cdn/ad.png", withPath: !gms2);
            var r7 = new ByteReader(w7.ToArray());
            var m7 = UgcMessage.Read(r7, profile) as UgcBannerRegistration;
            Assert.That(m7?.Banner, Is.Not.Null, profile.ToString());
            Assert.That(m7!.Banner!.UploadPath, Is.EqualTo(gms2 ? "" : "path.png"));
            Assert.That(m7.Banner.BannerId, Is.EqualTo(77));
            Assert.That(m7.Banner.Url, Is.EqualTo("http://cdn/ad.png"));
            Assert.That(r7.Available, Is.EqualTo(0));

            var w12 = new ByteWriter();
            w12.WriteByte(0x12);
            w12.WriteInt(0);
            w12.WriteInt(1);
            w12.WriteLong(77);
            w12.WriteByte(1);
            WriteRegistBanner(w12, 77, "AdBanner", "http://cdn/ad.png", withPath: !gms2);
            w12.WriteInt(1);
            w12.WriteLong(77);
            w12.WriteInt(1);
            w12.WriteLong(2026120700015L);
            w12.WriteUnicodeString("Owner");
            w12.WriteByte(1);
            var r12 = new ByteReader(w12.ToArray());
            var m12 = UgcMessage.Read(r12, profile) as UgcBannersLoaded;
            Assert.That(m12, Is.Not.Null);
            Assert.That(m12!.Registrations.Single().Banner?.Url, Is.EqualTo("http://cdn/ad.png"));
            Assert.That(m12.Reservations.Single().Hours.Single().Name, Is.EqualTo("Owner"));
            Assert.That(r12.Available, Is.EqualTo(0));
        }
    }

    [Test]
    public void UploadHeadWritesThePathOnKmsOnly()
    {
        // CUgcUpload::Write (ugcdef.cpp:1631) ends with the upload proxy's path; the GMS2 server's UgcHandler reads up to the state
        var head = new UgcUploadHead(3, 1, 100, 200, 300, "banner", 0, "ugc/300.png");
        foreach (var gms2 in new[] { false, true })
        {
            var profile = gms2 ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
            IProfileOutPacket[] packets =
            {
                new UgcBannerUploadRequest(head, 77, Array.Empty<UgcBannerReserveSlot>()),
                new UgcUploadRequest(0, head, 9),
                new UgcConfirmRequest(head),
            };
            foreach (var p in packets)
            {
                var w = new ByteWriter();
                p.Write(w, profile);
                var r = new ByteReader(w.ToArray());
                byte mode = r.ReadByte();
                if (mode == 1) Assert.That(r.ReadLong(), Is.EqualTo(0));
                Assert.That(r.ReadByte(), Is.EqualTo(3));
                Assert.That(r.ReadShort(), Is.EqualTo(2));
                r.ReadInt(); r.ReadLong(); r.ReadLong(); r.ReadUnicodeString(); r.ReadUnicodeString();
                Assert.That(r.ReadLong(), Is.EqualTo(300));
                Assert.That(r.ReadUnicodeString(), Is.EqualTo("banner"));
                Assert.That(r.ReadByte(), Is.EqualTo(0));
                Assert.That(r.ReadByte(), Is.EqualTo(0xff));
                if (!gms2) Assert.That(r.ReadUnicodeString(), Is.EqualTo("ugc/300.png"), p.GetType().Name);
                if (p is UgcBannerUploadRequest) { Assert.That(r.ReadLong(), Is.EqualTo(77)); Assert.That(r.ReadByte(), Is.EqualTo(0)); }
                if (p is UgcUploadRequest) Assert.That(r.ReadLong(), Is.EqualTo(9));
                Assert.That(r.Available, Is.EqualTo(0), $"{p.GetType().Name} {profile}");
            }
        }
    }

    static void WriteRegistBanner(ByteWriter w, long bannerId, string name, string url, bool withPath = true)
    {
        w.WriteByte(3);
        w.WriteInt(1);
        w.WriteLong(10);
        w.WriteLong(20);
        w.WriteUnicodeString("obj");
        w.WriteUnicodeString("Player");
        w.WriteLong(30);
        w.WriteUnicodeString(name);
        w.WriteByte(0);
        w.WriteByte(0);
        if (withPath) w.WriteUnicodeString("path.png");
        w.WriteLong(bannerId);
        w.WriteByte(0);
        w.WriteUnicodeString(url);
    }
}
