namespace Ms2.Ui.Hud;

/// <summary>
/// GetImageFileInfo's D3DXGetImageInfoFromFile for the upload folder's formats: the size from the file's header (the image
/// itself is not decoded), by content as D3DX does. PNG (IHDR), DDS (DDS_HEADER) and JPEG (the first SOF segment); null
/// for anything else or a short header.
/// </summary>
public static class UgcImageInfo
{
    /// <summary>The file kinds the header tells apart.</summary>
    public enum Kind { None, Png, Dds, Jpeg }

    public static (int Width, int Height)? Size(Stream s) => Header(s) is { } h ? (h.Width, h.Height) : null;

    /// <summary>The kind and size from the header; null for anything else or a short header.</summary>
    public static (Kind Kind, int Width, int Height)? Header(Stream s)
    {
        var head = new byte[32];
        int n = ReadUp(s, head, 0, head.Length);
        if (n >= 24 && head[0] == 0x89 && head[1] == (byte)'P' && head[2] == (byte)'N' && head[3] == (byte)'G'
            && head[12] == (byte)'I' && head[13] == (byte)'H' && head[14] == (byte)'D' && head[15] == (byte)'R')
            return With(Kind.Png, Positive(BE32(head, 16), BE32(head, 20)));
        if (n >= 20 && head[0] == (byte)'D' && head[1] == (byte)'D' && head[2] == (byte)'S' && head[3] == (byte)' ')
            return With(Kind.Dds, Positive(LE32(head, 16), LE32(head, 12)));
        if (n >= 4 && head[0] == 0xff && head[1] == 0xd8) return With(Kind.Jpeg, Jpeg(new Reader(head, 2, n, s)));
        return null;
    }

    /// <summary>
    /// The kind of an image that may be decoded: the header read, and no more than <paramref name="maxSide"/> pixels each
    /// way (the decode's memory is width x height x 4 whatever the file's length: a small file can claim a huge image).
    /// <see cref="Kind.None"/> for anything else.
    /// </summary>
    public static Kind Decodable(Stream s, int maxSide) =>
        Header(s) is { } h && h.Width <= maxSide && h.Height <= maxSide ? h.Kind : Kind.None;

    public static Kind Decodable(byte[] bytes, int maxSide) =>
        bytes == null || bytes.Length == 0 ? Kind.None : Decodable(new MemoryStream(bytes, false), maxSide);

    static (Kind, int, int)? With(Kind k, (int W, int H)? size) => size is { } s ? (k, s.W, s.H) : null;

    /// <summary>The bytes read so far, then the stream's, one at a time; a skip seeks when the stream can.</summary>
    sealed class Reader(byte[] head, int at, int n, Stream s)
    {
        public int Next() => at < n ? head[at++] : s.ReadByte();

        public bool Skip(int count)
        {
            int fromHead = Math.Min(count, n - at);
            at += fromHead;
            count -= fromHead;
            if (count == 0) return true;
            if (s.CanSeek)
            {
                if (s.Length - s.Position < count) return false;
                s.Seek(count, SeekOrigin.Current);
                return true;
            }
            var buf = new byte[Math.Min(count, 4096)];
            while (count > 0)
            {
                int r = s.Read(buf, 0, Math.Min(count, buf.Length));
                if (r <= 0) return false;
                count -= r;
            }
            return true;
        }
    }

    /// <summary>The first frame's size, the segments before it skipped by their lengths (nothing after the frame header
    /// is read).</summary>
    static (int, int)? Jpeg(Reader r)
    {
        while (true)
        {
            if (r.Next() != 0xff) return null;
            int m = r.Next();
            while (m == 0xff) m = r.Next();                                     // fill bytes
            if (m < 0) return null;
            if (m == 0x01 || m >= 0xd0 && m <= 0xd7) continue;                  // no length
            if (m == 0xd9 || m == 0xda) return null;                            // end or scan before any frame
            int hi = r.Next(), lo = r.Next();
            if (hi < 0 || lo < 0) return null;
            int seg = hi << 8 | lo;
            bool sof = m >= 0xc0 && m <= 0xcf && m != 0xc4 && m != 0xc8 && m != 0xcc;
            if (sof)
            {
                int precision = r.Next(), h1 = r.Next(), h0 = r.Next(), w1 = r.Next(), w0 = r.Next();
                if (precision < 0 || h1 < 0 || h0 < 0 || w1 < 0 || w0 < 0) return null;
                return Positive(w1 << 8 | w0, h1 << 8 | h0);
            }
            if (seg < 2 || !r.Skip(seg - 2)) return null;
        }
    }

    static (int, int)? Positive(long w, long h) => w > 0 && h > 0 && w <= int.MaxValue && h <= int.MaxValue ? ((int)w, (int)h) : null;
    static long BE32(byte[] b, int o) => (long)b[o] << 24 | (long)b[o + 1] << 16 | (long)b[o + 2] << 8 | b[o + 3];
    static long LE32(byte[] b, int o) => b[o] | (long)b[o + 1] << 8 | (long)b[o + 2] << 16 | (long)b[o + 3] << 24;

    static int ReadUp(Stream s, byte[] buf, int off, int count)
    {
        int total = 0;
        while (total < count)
        {
            int r = s.Read(buf, off + total, count - total);
            if (r <= 0) break;
            total += r;
        }
        return total;
    }
}
