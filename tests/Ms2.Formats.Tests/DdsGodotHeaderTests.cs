using Ms2.Formats.Pack;
using Ms2.Formats.Pixels;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// DdsPixels.ForGodotReader hands Godot's DDS reader every block-compressed texture of the model archives with a header it
/// takes: Godot refuses a top level whose dwFlags lack DDSD_LINEARSIZE while dwPitchOrLinearSize is not 0 (textures/effect/
/// none002.dds, a Light Bringer effect texture, failed to load with a ParseError), and one whose flag is set with a size
/// other than the level's. The client's own reader takes these files as they are.
/// </summary>
[DataFixture]
public class DdsGodotHeaderTests
{
    static readonly string[] Archives =
    {
        "Resource/Model/Textures", "Resource/Model/Effect", "Resource/Model/Item", "Resource/Model/Npc",
        "Resource/Model/Map", "Resource/Model/Character", "Resource/Gfx", "Resource/Image",
    };

    /// <summary>The block size of a fourCC format Godot's reader decodes (0 for one it does not size here: DX10 and others).</summary>
    static int BlockBytes(uint fourCc) => fourCc switch
    {
        0x31545844 => 8,                                     // DXT1
        0x32545844 or 0x33545844 or 0x34545844 or 0x35545844 => 16,   // DXT2..DXT5
        0x31495441 or 0x55344342 or 0x53344342 => 8,         // ATI1, BC4U, BC4S
        0x32495441 or 0x55354342 or 0x53354342 => 16,        // ATI2, BC5U, BC5S
        _ => 0,
    };

    /// <summary>Godot's header rule on a block-compressed top level (texture_loader_dds.cpp _dds_load_layer): with
    /// DDSD_LINEARSIZE set the field is the level's byte size, without it the field is 0.</summary>
    static bool GodotTakes(byte[] d)
    {
        uint flags = BitConverter.ToUInt32(d, 8), pitch = BitConverter.ToUInt32(d, 20);
        if ((flags & DdsPixels.LinearSizeFlag) == 0) return pitch == 0;
        int block = BlockBytes(BitConverter.ToUInt32(d, 84));
        if (block == 0) return true;
        long h = BitConverter.ToUInt32(d, 12), w = BitConverter.ToUInt32(d, 16);
        return pitch == Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * block;
    }

    static byte[] Dxt5(uint flags, uint pitch)
    {
        var d = new byte[128 + 16];
        "DDS "u8.CopyTo(d);
        BitConverter.TryWriteBytes(d.AsSpan(4), 124);
        BitConverter.TryWriteBytes(d.AsSpan(8), flags);
        BitConverter.TryWriteBytes(d.AsSpan(12), 4); BitConverter.TryWriteBytes(d.AsSpan(16), 4);
        BitConverter.TryWriteBytes(d.AsSpan(20), pitch);
        BitConverter.TryWriteBytes(d.AsSpan(80), 4u); BitConverter.TryWriteBytes(d.AsSpan(84), 0x35545844u);
        for (int i = 128; i < d.Length; i++) d[i] = (byte)i;
        return d;
    }

    [Test]
    public void AnUnflaggedLinearSizeIsZeroedAndTheRestKept()
    {
        var bad = Dxt5(0x1007, 16);   // CAPS | HEIGHT | WIDTH | PIXELFORMAT, no LINEARSIZE, size 16 kept
        var fixedFile = DdsPixels.ForGodotReader(bad);
        Assert.That(GodotTakes(bad), Is.False);
        Assert.That(GodotTakes(fixedFile), Is.True);
        Assert.That(BitConverter.ToUInt32(bad, 20), Is.EqualTo(16u), "the read bytes are not changed");
        Assert.That(fixedFile.AsSpan(0, 20).SequenceEqual(bad.AsSpan(0, 20)) && fixedFile.AsSpan(24).SequenceEqual(bad.AsSpan(24)), Is.True);

        var good = Dxt5(0x81007, 16);
        Assert.That(DdsPixels.ForGodotReader(good), Is.SameAs(good), "a header Godot takes is handed over with no copy");
        var none = Dxt5(0x1007, 0);
        Assert.That(DdsPixels.ForGodotReader(none), Is.SameAs(none));
    }

    /// <summary>Every Godot DDS load in game/ hands its bytes over through ForGodotReader: a load that skips it refuses the
    /// same files the model loader takes (the shadow, backdrop and UI pictures read Resource/Image, which has such headers
    /// too).</summary>
    [Test]
    public void EveryGodotDdsLoadGoesThroughTheHeaderFix()
    {
        const string call = "LoadDdsFromBuffer(";
        var game = GameDir();
        var bare = new List<string>();
        int loads = 0;
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
                for (int at = lines[i].IndexOf(call, StringComparison.Ordinal); at >= 0; at = lines[i].IndexOf(call, at + 1, StringComparison.Ordinal))
                {
                    loads++;
                    var arg = lines[i].AsSpan(at + call.Length).TrimStart();
                    if (!arg.StartsWith("Ms2.Formats.Pixels.DdsPixels.ForGodotReader(") && !arg.StartsWith("DdsPixels.ForGodotReader("))
                        bare.Add($"{Path.GetRelativePath(game, path)}:{i + 1}");
                }
            // the load of a span (a reused read buffer) goes through the engine call by name: only PackedBytes.LoadTexture
            // makes it, after the in-place fix (DdsPixels.FixForGodotReader)
            bool helper = Path.GetFileName(path) == "PackedBytes.cs";
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Contains("MethodName.LoadDdsFromBuffer", StringComparison.Ordinal))
                {
                    loads++;
                    if (!helper || !File.ReadAllText(path).Contains("DdsPixels.FixForGodotReader(bytes)", StringComparison.Ordinal))
                        bare.Add($"{Path.GetRelativePath(game, path)}:{i + 1}");
                }
        }
        Assert.That(loads, Is.GreaterThan(0), "no DDS load found: the scan lost its call");
        Assert.That(bare, Is.Empty);
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }

    [Test]
    [GameData]
    public void EveryModelTextureHeaderIsOneGodotTakes()
    {
        var packs = new PackSet(DataSets.Dir());
        int files = 0, blocks = 0, unflagged = 0;
        var refused = new List<string>();
        foreach (var archive in Archives)
            foreach (var name in packs.List(archive).Where(n => n.EndsWith(".dds", StringComparison.OrdinalIgnoreCase)))
            {
                var d = packs.Read(archive, name);
                files++;
                if (!DdsPixels.IsBlockCompressed(d)) continue;
                blocks++;
                if (DdsPixels.HasUnflaggedLinearSize(d)) unflagged++;
                if (!GodotTakes(DdsPixels.ForGodotReader(d))) refused.Add(archive + "/" + name);
            }
        TestContext.WriteLine($"{files} dds files, {blocks} block-compressed, {unflagged} with an unflagged linear size, {refused.Count} refused");
        Assert.That(refused, Is.Empty, string.Join(", ", refused.Take(20)));
        Assert.That(blocks, Is.GreaterThan(1000));
    }
}
