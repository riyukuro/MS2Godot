using System.Text;

namespace Ms2.Audio;

/// <summary>One sound of an FSB5 bank (the sample bank format of FMOD Designer 4.x / FMOD Ex).</summary>
public sealed class FsbSample
{
    public int Index;
    public string Name;
    public int Frequency;
    public int Channels;
    public long Samples;          // length in PCM samples
    public long DataOffset;       // absolute file offset of the payload
    public long DataSize;
    public int LoopStart = -1;    // in samples; -1 when the sample has no loop chunk
    public int LoopEnd = -1;
    public double Seconds => Frequency > 0 ? (double)Samples / Frequency : 0;
    /// <summary>The sound's <see cref="StereoChannels"/> once something has measured them, else null. Any thread: the object is
    /// published whole.</summary>
    internal volatile MeasuredStereo Measured;
    internal sealed record MeasuredStereo(StereoChannels Channels);
}

/// <summary>
/// Reader of an FSB5 file. Only the header, sample table and name table are read up front; payloads are read from the file on
/// demand. The client's banks hold MPEG (mode 11): a payload is a plain mp3 frame stream.
/// </summary>
public sealed class Fsb5
{
    public const int ModeMpeg = 11;
    static readonly int[] Rates = { 4000, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };

    public string Path { get; }
    /// <summary>The bank's file name (MS2Sound_Mob.fsb, ...).</summary>
    public string FileName { get; }
    public int Mode { get; private set; }
    public IReadOnlyList<FsbSample> Samples => samples;
    FsbSample[] samples;
    Dictionary<string, int> byName;

    /// <param name="fileName">the bank's file name when <paramref name="path"/> does not end in it (a server's data pack keeps its files
    /// under their hashes)</param>
    /// <exception cref="InvalidDataException">It is no FSB5 file, or a size, place or name in it does not fit the file.</exception>
    public Fsb5(string path, string fileName = null)
    {
        Path = path;
        FileName = fileName ?? System.IO.Path.GetFileName(path);
        using var f = File.OpenRead(path);
        var r = new BinaryReader(f);
        if (f.Length < 64 || Encoding.ASCII.GetString(r.ReadBytes(4)) != "FSB5") throw new InvalidDataException("not an FSB5 file: " + path);
        int version = r.ReadInt32();
        uint count = r.ReadUInt32(), table = r.ReadUInt32(), nameSize = r.ReadUInt32();
        long dataSize = r.ReadUInt32();
        Mode = r.ReadInt32();
        int hdr = version == 0 ? 64 : 60;
        long dataStart = hdr + (long)table + nameSize;
        if (dataStart > f.Length) throw Damaged("its tables end after the file");
        if (count * 8L > table || nameSize > 0 && count * 4L > nameSize) throw Damaged($"{count} sounds do not fit its tables");
        int n = (int)count;
        f.Position = hdr;
        var sh = r.ReadBytes((int)table);
        var nt = nameSize > 0 ? r.ReadBytes((int)nameSize) : Array.Empty<byte>();
        if (sh.Length != table || nt.Length != nameSize) throw Damaged("it is cut off");
        samples = new FsbSample[n];
        int p = 0;
        for (int i = 0; i < n; i++)
        {
            if (sh.Length - p < 8) throw Damaged($"sound {i} is not in its table");
            ulong v = BitConverter.ToUInt64(sh, p); p += 8;
            var s = new FsbSample { Index = i };
            bool next = (v & 1) != 0;
            int fi = (int)((v >> 1) & 0xf);
            s.Frequency = fi < Rates.Length ? Rates[fi] : 44100;
            s.Channels = (int)((v >> 5) & 1) + 1;
            s.DataOffset = dataStart + (long)((v >> 6) & 0xfffffff) * 16;
            s.Samples = (long)(v >> 34);
            while (next)
            {
                if (sh.Length - p < 4) throw Damaged($"sound {i} is not in its table");
                uint c = BitConverter.ToUInt32(sh, p); p += 4;
                next = (c & 1) != 0;
                int size = (int)((c >> 1) & 0xffffff);
                int type = (int)(c >> 25);
                if (size > sh.Length - p) throw Damaged($"sound {i} is not in its table");
                if (type == 3 && size >= 8)
                {
                    s.LoopStart = BitConverter.ToInt32(sh, p);
                    s.LoopEnd = BitConverter.ToInt32(sh, p + 4);
                }
                else if (type == 1 && size >= 1) s.Channels = sh[p];
                else if (type == 2 && size >= 4) s.Frequency = BitConverter.ToInt32(sh, p);
                p += size;
            }
            if (s.Channels is < 1 or > 16 || s.Frequency is < 1 or > 768000) throw Damaged($"sound {i} has {s.Channels} channels at {s.Frequency} Hz");
            if ((s.LoopStart, s.LoopEnd) != (-1, -1) && (s.LoopStart < 0 || s.LoopEnd < s.LoopStart || s.LoopEnd > s.Samples)) throw Damaged($"sound {i} loops outside itself");
            samples[i] = s;
        }
        for (int i = 0; i < n; i++)
        {
            var s = samples[i];
            s.DataSize = (i + 1 < n ? samples[i + 1].DataOffset : dataStart + dataSize) - s.DataOffset;
            if (s.DataSize < 0) throw Damaged($"sound {i} lies after the next one");
        }
        if (nameSize > 0)
        {
            byName = new Dictionary<string, int>(n, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < n; i++)
            {
                uint o = BitConverter.ToUInt32(nt, i * 4);
                int length = o < nt.Length ? nt.AsSpan((int)o).IndexOf((byte)0) : -1;
                if (length is < 0 or > LongestName) throw Damaged($"sound {i} has no name in its table");
                samples[i].Name = Encoding.UTF8.GetString(nt, (int)o, length);
                byName.TryAdd(samples[i].Name, i);
            }
        }

        InvalidDataException Damaged(string what) => new($"{FileName}: {what}");
    }

    /// <summary>More than any name has; every sound of a damaged file could name one long text.</summary>
    const int LongestName = 1024;

    public FsbSample Find(string name) => byName != null && byName.TryGetValue(name, out var i) ? samples[i] : null;

    /// <summary>The payload of a sample; for an MPEG bank this is an mp3 file.</summary>
    /// <exception cref="InvalidDataException">The file ends before it. (A bank that is cut off still gives the sounds it has.)</exception>
    public byte[] ReadPayload(FsbSample s)
    {
        using var f = File.OpenRead(Path);
        if (s.DataOffset + s.DataSize > f.Length) throw new InvalidDataException($"{FileName}: it is cut off");
        f.Position = s.DataOffset;
        var buf = new byte[s.DataSize];
        f.ReadExactly(buf);
        return buf;
    }

    /// <summary>Reads a sample's payload through <paramref name="buffer"/> and keeps nothing of it: the system then has these bytes of the
    /// file in its cache, and a later <see cref="ReadPayload"/> does not wait for the disk. The bytes read.</summary>
    public long ReadThrough(FsbSample s, byte[] buffer)
    {
        using var f = File.OpenHandle(Path);
        long done = 0;
        while (done < s.DataSize)
        {
            int n = RandomAccess.Read(f, buffer.AsSpan(0, (int)Math.Min(buffer.Length, s.DataSize - done)), s.DataOffset + done);
            if (n == 0) break;   // a bank cut short: the play reports it
            done += n;
        }
        return done;
    }
}
