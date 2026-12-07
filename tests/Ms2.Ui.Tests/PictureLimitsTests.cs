using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The limits on the pictures other players upload (the downloads' decode cap, the header walk, the texture
/// caches' bound): each refusal is no image.</summary>
public class PictureLimitsTests
{
    static byte[] Png(uint w, uint h)
    {
        var b = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        b[16] = (byte)(w >> 24); b[17] = (byte)(w >> 16); b[18] = (byte)(w >> 8); b[19] = (byte)w;
        b[20] = (byte)(h >> 24); b[21] = (byte)(h >> 16); b[22] = (byte)(h >> 8); b[23] = (byte)h;
        return b;
    }

    static byte[] Jpeg(int w, int h, int tail = 0)
    {
        var b = new List<byte> { 0xff, 0xd8, 0xff, 0xe0, 0, 4, 0, 0 };
        b.AddRange(new byte[] { 0xff, 0xc0, 0, 11, 8, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 1, 1, 0x11, 0 });
        b.AddRange(new byte[tail]);
        return b.ToArray();
    }

    [Test]
    public void APictureWithinTheSideIsDecodable()
    {
        Assert.That(UgcImageInfo.Decodable(Png(107, 107), ProfileImages.MaxPictureSide), Is.EqualTo(UgcImageInfo.Kind.Png));
        Assert.That(UgcImageInfo.Decodable(Png(1024, 1024), ProfileImages.MaxPictureSide), Is.EqualTo(UgcImageInfo.Kind.Png));
        Assert.That(UgcImageInfo.Decodable(Jpeg(200, 300), ProfileImages.MaxPictureSide), Is.EqualTo(UgcImageInfo.Kind.Jpeg));
    }

    /// <summary>A small file can claim a huge image: 33 bytes saying 30000 x 30000 is a 3.6 GB decode.</summary>
    [TestCase(30000u, 30000u)]
    [TestCase(1025u, 1u)]
    [TestCase(1u, 1025u)]
    [TestCase(0u, 10u)]
    public void APngClaimingMoreThanTheSideIsNotDecoded(uint w, uint h) =>
        Assert.That(UgcImageInfo.Decodable(Png(w, h), ProfileImages.MaxPictureSide), Is.EqualTo(UgcImageInfo.Kind.None));

    [Test]
    public void AJpegClaimingMoreThanTheSideIsNotDecoded() =>
        Assert.That(UgcImageInfo.Decodable(Jpeg(0xffff, 0xffff), ProfileImages.MaxPictureSide), Is.EqualTo(UgcImageInfo.Kind.None));

    [Test]
    public void AnythingElseIsNotDecoded()
    {
        Assert.That(UgcImageInfo.Decodable((byte[])null, 1024), Is.EqualTo(UgcImageInfo.Kind.None));
        Assert.That(UgcImageInfo.Decodable(Array.Empty<byte>(), 1024), Is.EqualTo(UgcImageInfo.Kind.None));
        Assert.That(UgcImageInfo.Decodable("<html>not found</html>"u8.ToArray(), 1024), Is.EqualTo(UgcImageInfo.Kind.None));
        Assert.That(UgcImageInfo.Decodable(new byte[] { 0x42, 0x4d, 0, 0, 0, 0, 0, 0 }, 1024), Is.EqualTo(UgcImageInfo.Kind.None));
    }

    [Test]
    public void TheDownloadCapIsTheUploadLimit() =>
        Assert.That(ProfileImages.MaxDownloadSize, Is.EqualTo(ProfileImages.MaxUploadSize));

    /// <summary>The JPEG header walk reads the segments up to the frame header and nothing after (it read the whole stream
    /// into memory before).</summary>
    [Test]
    public void TheJpegWalkStopsAtTheFrameHeader()
    {
        var s = new CountingStream(Jpeg(200, 300, tail: 8 << 20), seekable: false);
        Assert.That(UgcImageInfo.Size(s), Is.EqualTo((200, 300)));
        Assert.That(s.BytesRead, Is.LessThan(64));
    }

    [Test]
    public void TheJpegWalkSkipsLongSegmentsWithoutReadingThem()
    {
        var b = new List<byte> { 0xff, 0xd8, 0xff, 0xe1, 0xff, 0xff };     // APP1 of 65535 bytes
        b.AddRange(new byte[0xfffd]);
        b.AddRange(Jpeg(64, 32)[8..]);
        var seek = new CountingStream(b.ToArray(), seekable: true);
        Assert.That(UgcImageInfo.Size(seek), Is.EqualTo((64, 32)));
        Assert.That(seek.BytesRead, Is.LessThan(128), "a seekable stream skips the segment");
        Assert.That(UgcImageInfo.Size(new CountingStream(b.ToArray(), seekable: false)), Is.EqualTo((64, 32)));
    }

    [Test]
    public void ATruncatedJpegHasNoSize()
    {
        Assert.That(UgcImageInfo.Size(new MemoryStream(new byte[] { 0xff, 0xd8, 0xff, 0xe1, 0x10, 0x00, 1, 2 })), Is.Null);
        Assert.That(UgcImageInfo.Size(new MemoryStream(Jpeg(200, 300)[..12])), Is.Null);
        Assert.That(UgcImageInfo.Size(new MemoryStream(new byte[] { 0xff, 0xd8, 0xff, 0xe0, 0, 1 })), Is.Null, "a length under 2");
    }

    [Test]
    public void TheCacheDropsTheOneUsedLongestAgo()
    {
        var c = new LruCache<string, int>(2, StringComparer.OrdinalIgnoreCase);
        c.Set("a", 1);
        c.Set("b", 2);
        Assert.That(c.TryGetValue("A", out var a) && a == 1);   // a used: b is now the oldest
        c.Set("c", 3);
        Assert.That(c.Count, Is.EqualTo(2));
        Assert.That(c.TryGetValue("b", out _), Is.False);
        Assert.That(c.TryGetValue("a", out _) && c.TryGetValue("c", out _));
        c.Set("c", 4);
        Assert.That(c.TryGetValue("c", out var v) && v == 4 && c.Count == 2);
        Assert.That(c.Remove("a") && !c.Remove("a") && c.Count == 1);
    }

    [Test]
    public void TheCacheHandsBackWhatItLetsGo()
    {
        var gone = new List<string>();
        var c = new LruCache<string, string>(2, StringComparer.Ordinal, gone.Add);
        c.Set("a", "A1");
        c.Set("b", "B1");
        c.Set("c", "C1");                                    // a pushed out
        Assert.That(gone, Is.EqualTo(new[] { "A1" }));
        c.Set("b", "B1");                                    // the same value again: still held
        Assert.That(gone, Is.EqualTo(new[] { "A1" }));
        c.Set("b", "B2");                                    // replaced
        Assert.That(gone, Is.EqualTo(new[] { "A1", "B1" }));
        Assert.That(c.Remove("c") && !c.Remove("c"));
        Assert.That(gone, Is.EqualTo(new[] { "A1", "B1", "C1" }));
        Assert.That(c.TryGetValue("b", out var b) && b == "B2" && c.Count == 1);
    }

    [Test]
    public void TheCacheIsBoundedWhateverComesIn()
    {
        var c = new LruCache<string, int>(ProfileImages.TextureCacheSize);
        for (int i = 0; i < 10_000; i++) c.Set("p" + i, i);
        Assert.That(c.Count, Is.EqualTo(ProfileImages.TextureCacheSize));
        Assert.That(c.TryGetValue("p9999", out _) && !c.TryGetValue("p0", out _));
    }

    sealed class CountingStream(byte[] data, bool seekable) : Stream
    {
        readonly MemoryStream inner = new(data, false);
        public long BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => seekable;
        public override bool CanWrite => false;
        public override long Length => seekable ? inner.Length : throw new NotSupportedException();
        public override long Position { get => seekable ? inner.Position : throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) { int r = inner.Read(buffer, offset, count); BytesRead += r; return r; }
        public override long Seek(long offset, SeekOrigin origin) => seekable ? inner.Seek(offset, origin) : throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
