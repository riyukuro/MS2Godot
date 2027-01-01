using System.Text;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// A damaged sound bank, and the sounds of a server's data pack (docs/server-data.md): a size or place that does not fit the file is
/// refused with one kind of exception before anything is read or allocated by it, and a pack's damaged file never hides the player's own.
/// </summary>
[DataFixture]
public class DamagedBankTests
{
    /// <summary>A bank of these sounds, each with 32 bytes of its own number; the first one loops.</summary>
    static byte[] Bank(params string[] names)
    {
        var table = new MemoryStream();
        var text = new MemoryStream();
        var data = new MemoryStream();
        for (int i = 0; i < names.Length; i++)
        {
            // bit 0: more follows; then the rate, the channels, the place in units of 16 bytes and the length
            ulong v = (i == 0 ? 1ul : 0) | 8ul << 1 | 0ul << 5 | (ulong)(data.Length / 16) << 6 | 1000ul << 34;
            table.Write(BitConverter.GetBytes(v));
            if (i == 0) { table.Write(BitConverter.GetBytes(3u << 25 | 8u << 1)); table.Write(BitConverter.GetBytes(10)); table.Write(BitConverter.GetBytes(900)); }
            data.Write(Enumerable.Repeat((byte)(i + 1), 32).ToArray());
        }
        int at = 4 * names.Length;
        foreach (var n in names) { text.Write(BitConverter.GetBytes(at)); at += n.Length + 1; }
        foreach (var n in names) text.Write(Encoding.ASCII.GetBytes(n + "\0"));
        var o = new MemoryStream();
        o.Write("FSB5"u8);
        foreach (int v in new[] { 1, names.Length, (int)table.Length, (int)text.Length, (int)data.Length, 11 }) o.Write(BitConverter.GetBytes(v));
        o.Write(new byte[60 - (int)o.Length]);
        table.WriteTo(o); text.WriteTo(o); data.WriteTo(o);
        return o.ToArray();
    }

    static string Written(string dir, byte[] b)
    {
        string path = Path.Combine(dir, Guid.NewGuid().ToString("N"));
        File.WriteAllBytes(path, b);
        return path;
    }

    static void InFolder(Action<string> test)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ms2-bank-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { test(dir); }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void A_whole_bank_is_read() => InFolder(dir =>
    {
        var bank = new Fsb5(Written(dir, Bank("one", "two")), "Own.fsb");
        Assert.Multiple(() =>
        {
            Assert.That(bank.FileName, Is.EqualTo("Own.fsb"));
            Assert.That(bank.Samples.Select(s => s.Name), Is.EqualTo(new[] { "one", "two" }));
            Assert.That((bank.Samples[0].LoopStart, bank.Samples[0].LoopEnd), Is.EqualTo((10, 900)));
            Assert.That(bank.ReadPayload(bank.Find("two")), Is.EqualTo(Enumerable.Repeat((byte)2, 32)));
        });
    });

    /// <summary>Every byte of the head and the tables at several values, every length, and random damage of a fixed seed: the bank opens or is
    /// refused as damaged; what it then gives fits the file.</summary>
    [Test]
    public void Damage_is_refused_or_harmless() => InFolder(dir =>
    {
        var whole = Bank("one", "two", "three");
        string path = Path.Combine(dir, "bank");
        int opened = 0, refused = 0;
        void Try(byte[] b, string what)
        {
            File.WriteAllBytes(path, b);
            long before = GC.GetAllocatedBytesForCurrentThread(); // alloc-window: one read against a limit of megabytes
            try
            {
                var bank = new Fsb5(path);
                foreach (var s in bank.Samples)
                    try { Assert.That(bank.ReadPayload(s), Has.Length.LessThanOrEqualTo(b.Length)); } catch (InvalidDataException) { }
                opened++;
            }
            catch (InvalidDataException) { refused++; }
            catch (Exception e) when (e is not AssertionException) { Assert.Fail($"{what}: {e}"); }
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(1 << 20), what); // alloc-window: one read against a limit of megabytes
        }
        for (int i = 0; i < whole.Length - 96; i++)
            foreach (byte v in (byte[])[0, 1, 0x7f, 0x80, 0xff])
            {
                var b = (byte[])whole.Clone();
                b[i] = v;
                Try(b, $"byte {i} = {v}");
            }
        for (int n = 0; n < whole.Length; n++) Try(whole[..n], $"cut at {n}");
        var rng = new Random(20261231);
        for (int k = 0; k < 3000; k++)
        {
            var b = (byte[])whole.Clone();
            for (int n = rng.Next(1, 9); n > 0; n--) b[rng.Next(b.Length)] = (byte)rng.Next(256);
            Try(b, $"random {k}");
        }
        TestContext.Out.WriteLine($"{opened} opened, {refused} refused");
        Assert.That(opened, Is.GreaterThan(100));
        Assert.That(refused, Is.GreaterThan(100));
    });

    [Test]
    [GameData]
    public void Every_bank_of_the_game_opens()
    {
        string sound = Path.Combine(DataSets.Dir(), "Sound");
        if (!Directory.Exists(sound)) Assert.Ignore($"no Sound folder under {DataSets.Var}");
        int banks = 0, sounds = 0;
        foreach (var path in SoundLibrary.ScanBankFiles(sound).Values)
        {
            var bank = new Fsb5(path);
            long length = new FileInfo(path).Length;
            banks++;
            sounds += bank.Samples.Count;
            Assert.That(bank.Samples.Where(s => s.DataOffset + s.DataSize > length), Is.Empty, path);
        }
        TestContext.Out.WriteLine($"{banks} banks, {sounds} sounds");
        Assert.That(banks, Is.GreaterThan(10));
    }

    [Test]
    public void A_packs_bank_counts_before_the_players_and_a_damaged_one_does_not() => InFolder(dir =>
    {
        File.WriteAllBytes(Path.Combine(dir, "A.fsb"), Bank("a"));
        File.WriteAllBytes(Path.Combine(dir, "B.fsb"), Bank("b"));
        var damaged = Bank("new", "more");
        BitConverter.GetBytes(100_000).CopyTo(damaged, 60 + 28);      // the first name's place; the pack's own check does not follow it
        using var folder = new PackFolder();
        var pack = folder.Loose("Sound/a.fsb", Bank("new")).Loose("Sound/b.fsb", damaged).Loose("Sound/C.fsb", Bank("c")).Open();
        var map = SoundLibrary.ScanBankFiles(dir, pack);
        Assert.Multiple(() =>
        {
            Assert.That(map.Keys, Is.EquivalentTo(new[] { "A.fsb", "B.fsb", "C.fsb" }));
            Assert.That(new Fsb5(map["A.fsb"]).Samples[0].Name, Is.EqualTo("new"));
            Assert.That(new Fsb5(map["b.fsb"]).Samples[0].Name, Is.EqualTo("b"));
            Assert.That(folder.Log, Has.Count.EqualTo(1));
            Assert.That(folder.Log, Has.One.Contains("Sound/b.fsb"));
        });
    });

    [Test]
    public void A_packs_damaged_sound_project_is_not_used()
    {
        using var folder = new PackFolder();
        var pack = folder.Loose("Sound/MS2Sound.fev", [.. "RIFF"u8, .. new byte[4], .. "FEV "u8, .. new byte[40]]).Open();
        Assert.That(SoundLibrary.PackFev(pack), Is.Null);
        Assert.That(folder.Log, Has.One.Contains("MS2Sound.fev"));
        Assert.That(SoundLibrary.PackFev(null), Is.Null);
    }
}
