using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The closing photo (RoomDungeon mode 0x0B) and the emote list / learn have a stock form and a longer one. The packet's own length tells
/// them apart on every server: photo entries of 20 or 24 bytes, emote list entries of 16 or 26 bytes, a learned emote of 16 or 24 bytes.
/// Exactly the stock length is tried first, then exactly the long one; any other length is handled as before (the photo is refused, the emote
/// list and learn are read in the stock form).
/// </summary>
public class LengthFormTests {
    static readonly ProtocolProfile[] Profiles = { ProtocolProfile.Gms2, ProtocolProfile.Gms2Extended };
    static readonly ProtocolProfile[] PhotoProfiles = { ProtocolProfile.Kms2525, ProtocolProfile.Gms2, ProtocolProfile.Gms2Extended };

    // the closing photo is mode 10 on KMS2 and 0x0B on GMS2
    static byte[] Photo(ProtocolProfile p, int count, bool wide, int extra = 0, int missing = 0) {
        var w = new ByteWriter();
        w.WriteByte((byte) (p.IsGms2 ? 0x0B : 10)); w.WriteByte(1); w.WriteInt(count);
        for (int i = 0; i < count; i++) {
            w.WriteLong(0x1000 + i); w.WriteInt(i + 1); w.WriteInt(8);
            if (wide) w.WriteLong(5_000_000_000L + i); else w.WriteInt(100 + i);
        }
        var b = w.ToArray();
        b = missing > 0 ? b[..^missing] : b;
        return extra > 0 ? b.Concat(new byte[extra]).ToArray() : b;
    }

    [TestCase(0)] [TestCase(1)] [TestCase(5)] [TestCase(200)]
    public void ThePhotoFormIsToldByItsLength(int count) {
        foreach (var p in PhotoProfiles)
            foreach (bool wide in new[] { false, true }) {
                var m = RoomDungeonReply.Read(new ByteReader(Photo(p, count, wide)), p);
                Assert.That(m.Closing, Has.Count.EqualTo(count), $"{p.Name} wide {wide}");
                for (int i = 0; i < count; i++)
                    Assert.That(m.Closing![i].Value, Is.EqualTo(wide ? 5_000_000_000L + i : 100 + i), $"{p.Name} wide {wide} entry {i}");
            }
    }

    [TestCase(1, false, 1, 0)] [TestCase(1, true, 1, 0)] [TestCase(5, false, 1, 0)] [TestCase(5, true, 1, 0)]
    [TestCase(1, false, 0, 1)] [TestCase(1, true, 0, 1)] [TestCase(5, false, 0, 1)] [TestCase(5, true, 0, 1)]
    [TestCase(0, false, 1, 0)]
    public void APhotoOfAnyOtherLengthIsRefused(int count, bool wide, int extra, int missing) {
        foreach (var p in PhotoProfiles)
            Assert.Catch(() => RoomDungeonReply.Read(new ByteReader(Photo(p, count, wide, extra, missing)), p), $"{p.Name}");
    }

    [Test] public void APhotoCountBeyondTheBytesOrNegativeIsRefused() {
        foreach (int count in new[] { -1, int.MinValue, 2, int.MaxValue, 0x6666_6667 }) {
            foreach (var p in PhotoProfiles) {
                var w = new ByteWriter();
                w.WriteByte((byte) (p.IsGms2 ? 0x0B : 10)); w.WriteByte(1); w.WriteInt(count); w.WriteLong(1); w.WriteInt(2); w.WriteInt(3); w.WriteInt(4);
                Assert.Throws<InvalidDataException>(() => RoomDungeonReply.Read(new ByteReader(w.ToArray()), p), $"{p.Name} count {count}");
            }
        }
    }

    static byte[] EmoteList(uint count, int entryBytes, int extra = 0, int missing = 0) {
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt((int) count);
        for (int i = 0; i < count; i++) {
            w.WriteInt(90200000 + i); w.WriteInt(1);
            if (entryBytes == 16) w.WriteLong(1000 + i);
            else { w.WriteByte(1); w.WriteLong(1000 + i); w.WriteLong(0x1234); w.WriteByte(1); }
        }
        var b = w.ToArray();
        b = missing > 0 ? b[..^missing] : b;
        return extra > 0 ? b.Concat(new byte[extra]).ToArray() : b;
    }

    [TestCase(0u)] [TestCase(1u)] [TestCase(7u)] [TestCase(300u)]
    public void TheEmoteListFormIsToldByItsLength(uint count) {
        foreach (var p in Profiles)
            foreach (int size in new[] { 16, 26 }) {
                var r = new ByteReader(EmoteList(count, size));
                var m = (EmoteMessage.List) EmoteMessage.Read(r, p);
                Assert.That(m.Entries, Has.Count.EqualTo((int) count), $"{p.Name} {size}");
                for (int i = 0; i < count; i++)
                    Assert.That(m.Entries[i], Is.EqualTo(new EmoteEntry(90200000 + i, 1, false, 1000 + i, 0, false)), $"{p.Name} {size} entry {i}");
                Assert.That(r.Available, Is.EqualTo(0), $"{p.Name} {size}");
            }
    }

    [Test] public void AnEmoteListOfAnyOtherLengthIsReadInTheStockForm() {
        foreach (var p in Profiles) {
            // one byte more: the stock form is read and the byte is left
            var more = new ByteReader(EmoteList(3, 16, extra: 1));
            Assert.That(((EmoteMessage.List) EmoteMessage.Read(more, p)).Entries, Has.Count.EqualTo(3), p.Name);
            Assert.That(more.Available, Is.EqualTo(1), p.Name);
            var moreLong = new ByteReader(EmoteList(3, 26, extra: 1));
            Assert.That(((EmoteMessage.List) EmoteMessage.Read(moreLong, p)).Entries, Has.Count.EqualTo(3), p.Name + " long +1");
            // one byte less than the long form: stock form as before; a stock entry list that is short is refused by the reader
            Assert.Catch(() => EmoteMessage.Read(new ByteReader(EmoteList(3, 16, missing: 1)), p), p.Name + " stock -1");
        }
    }

    [Test] public void TheLearnedEmoteFormIsToldByItsLength() {
        byte[] Learn(int tail, int missing = 0, int extra = 0) {
            var w = new ByteWriter();
            w.WriteByte(1); w.WriteInt(90200034); w.WriteInt(1); w.WriteLong(1_700_000_000L);
            if (tail > 0) w.WriteLong(0x1234);
            var b = w.ToArray();
            b = missing > 0 ? b[..^missing] : b;
            return extra > 0 ? b.Concat(new byte[extra]).ToArray() : b;
        }
        var expected = new EmoteEntry(90200034, 1, false, 1_700_000_000L, 0, false);
        foreach (var p in Profiles) {
            foreach (int tail in new[] { 0, 8 }) {
                var r = new ByteReader(Learn(tail));
                Assert.That(((EmoteMessage.Learn) EmoteMessage.Read(r, p)).Entry, Is.EqualTo(expected), $"{p.Name} tail {tail}");
                Assert.That(r.Available, Is.EqualTo(0), $"{p.Name} tail {tail}");
            }
            var one = new ByteReader(Learn(8, extra: 1));   // 25 bytes: the stock form, the rest left as before
            Assert.That(((EmoteMessage.Learn) EmoteMessage.Read(one, p)).Entry, Is.EqualTo(expected), p.Name);
            Assert.That(one.Available, Is.EqualTo(9), p.Name);
            var less = new ByteReader(Learn(8, missing: 1));   // 23 bytes: the stock form, 7 left
            Assert.That(((EmoteMessage.Learn) EmoteMessage.Read(less, p)).Entry, Is.EqualTo(expected), p.Name);
            Assert.That(less.Available, Is.EqualTo(7), p.Name);
        }
    }

    [Test] public void TheKmsEmoteFormIsNotTouched() {
        // KMS2 entries: i32 id, i32 level, u8 permanent, i64 expiry, i64 sort, u8 favorite; read by its own branch, not by length
        var w = new ByteWriter();
        w.WriteByte(0); w.WriteInt(1); w.WriteInt(90200011); w.WriteInt(3); w.WriteByte(1); w.WriteLong(1_700_000_000L); w.WriteLong(55); w.WriteByte(1);
        var m = (EmoteMessage.List) EmoteMessage.Read(new ByteReader(w.ToArray()), ProtocolProfile.Kms2525);
        Assert.That(m.Entries, Is.EqualTo(new[] { new EmoteEntry(90200011, 3, true, 1_700_000_000L, 55, true) }));
    }
}
