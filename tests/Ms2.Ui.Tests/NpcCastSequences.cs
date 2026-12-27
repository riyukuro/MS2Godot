using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Replay;
using NUnit.Framework;
using Ms2.Tests;

namespace Ms2.Ui.Tests;

/// <summary>
/// An npc body's cast sequences as NpcLayer loads them for the npc sweeps: the kfm by its name, the sequence's kf, and its
/// text keys joined with the kfm's companion xml's (most loop keys are there) in time order, with the kf's duration. Each
/// file is read once.
/// </summary>
sealed class NpcCastSequences
{
    const string Npc = "Resource/Model/Npc";
    readonly PackSet packs;
    readonly NifSpec spec;
    readonly Dictionary<string, string> kfms = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, KfmFile> kfmCache = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, KfAnimation> kfCache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Dictionary<string, List<(double time, string text)>>> xmlCache = new(StringComparer.OrdinalIgnoreCase);

    public NpcCastSequences(PackSet packs)
    {
        this.packs = packs;
        spec = new NifSpec(NifXml());
        foreach (var e in packs.List(Npc))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfms.TryAdd(Path.GetFileNameWithoutExtension(e), e);
    }

    public enum Found { Keys, NoBody, NoSequence }

    /// <summary>The sequence <paramref name="sequence"/> of the body <paramref name="kfmName"/>: its joined keys in time
    /// order, its kf, its end key (the "end" key, else the kf's duration) and its loop keys' times (below 0: none), the
    /// last three read from the joined keys before the sort as NpcLayer reads them.</summary>
    public Found Get(string kfmName, string sequence, out List<(double time, string text)> keys, out KfAnimation kf, out double endKey,
        out float loopStart, out float loopEnd)
    {
        keys = null; kf = null; endKey = 0; loopStart = loopEnd = -1f;
        if (!kfms.TryGetValue(kfmName, out var kfmEntry)) return Found.NoBody;
        if (!kfmCache.TryGetValue(kfmEntry, out var kfm))
        {
            try { kfm = KfmFile.Load(packs.Read(Npc, kfmEntry)); } catch (InvalidDataException) { kfm = null; }
            kfmCache[kfmEntry] = kfm;
        }
        var seq = kfm?.ByName(sequence);
        string kfEntry = seq == null ? null : $"{kfmEntry[..kfmEntry.LastIndexOf('/')]}/{Path.GetFileName(seq.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
        if (kfEntry == null || !packs.Exists(Npc, kfEntry)) return Found.NoSequence;
        if (!kfCache.TryGetValue(kfEntry, out kf)) kfCache[kfEntry] = kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, kfEntry)));
        if (!xmlCache.TryGetValue(kfmEntry, out var xml))
        {
            string x = KfCompanionKeys.XmlEntry(kfmEntry);
            xmlCache[kfmEntry] = xml = packs.Exists(Npc, x) ? KfCompanionKeys.Parse(PackXml.Parse(packs.Read(Npc, x))) : null;
        }
        keys = KfCompanionKeys.Join(kf.TextKeys, seq.KfPath, xml);
        endKey = SequenceEndClock.EndKey(keys);
        if (endKey < 0 || endKey > kf.Duration + 1e-4) endKey = kf.Duration;
        // in time order, then the loop keys from the sorted keys, as NpcLayer loads them
        keys = CastAttackKeys.SortByTime(keys);
        loopStart = Ms2.Ui.Skills.NpcCastLoop.KeyTime(keys, Ms2.Ui.Skills.NpcCastLoop.LoopStartKey);
        loopEnd = Ms2.Ui.Skills.NpcCastLoop.KeyTime(keys, Ms2.Ui.Skills.NpcCastLoop.LoopEndKey);
        return Found.Keys;
    }

    /// <summary>MS2_NIFXML, else the tree's external/nifxml.</summary>
    static string NifXml()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx))
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) { nx = Path.Combine(d.FullName, "external", "nifxml", "nif.xml"); break; }
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        return nx;
    }
}
