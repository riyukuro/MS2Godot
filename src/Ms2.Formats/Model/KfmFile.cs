using System.Text;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;

namespace Ms2.Formats.Model;

/// <summary>
/// Gamebryo KFM 30.2.0.3b (binary): the nif, the root node, and the sequences with their ids. A sequence id (the KFM event code) is what the
/// server sends as an animation id; each sequence plays one kf file under a name (Idle_A, Walk_A, ...). The transition between
/// two sequences is read as NiKFMTool::ReadBinary does: a row of type DEFAULT_SYNC / DEFAULT_NONSYNC uses the file's default of
/// that kind, any other row carries its own duration, blend pairs and chain.
/// </summary>
public sealed class KfmFile
{
    public sealed record Sequence(int Id, string KfPath, string Name);

    /// <summary>NiKFMTool::TransitionType.</summary>
    public enum TransitionType { Blend = 0, Morph = 1, CrossFade = 2, Chain = 3, DefaultSync = 4, DefaultNonSync = 5 }

    /// <summary>A transition: its type and duration in seconds, and whether it has blend pairs or a chain. A chain's
    /// sequences (<see cref="Chain"/>) play in order before the destination (NiActorManager::Update, NiActorManager.cpp:
    /// 626-664).</summary>
    public sealed record Transition(TransitionType Type, float Duration, int BlendPairs = 0, int ChainLength = 0)
    {
        /// <summary>A chain transition's sequences in play order, each with its duration in seconds:
        /// <see cref="UntilEnd"/> (NiKFMTool::MAX_DURATION) plays it to its "end" text key (NiActorManager.cpp:536-547). Empty for
        /// every other type.</summary>
        public IReadOnlyList<(int Id, float Duration)> Chain { get; init; } = Array.Empty<(int, float)>();
    }

    /// <summary>NiKFMTool::MAX_DURATION (NiKFMTool.cpp:28): a chain sequence's duration that plays it to its "end" text key.</summary>
    public const float UntilEnd = -1f;

    public string Nif, Root;
    public List<Sequence> Sequences = new();
    public Transition DefaultSync, DefaultNonSync;

    // the rows that do not use a default (by source and destination id); every other row is DEFAULT_NONSYNC
    readonly Dictionary<(int, int), Transition> transitions = new();

    /// <summary>NiKFMTool::GetTransition(src, dest): the row's own transition, or the default it names.</summary>
    public Transition GetTransition(int src, int dest) => transitions.TryGetValue((src, dest), out var t) ? t : DefaultNonSync;

    public Sequence ById(int id)
    {
        foreach (var s in Sequences) if (s.Id == id) return s;
        return null;
    }
    public Sequence ByName(string name)
    {
        foreach (var s in Sequences)        // a loop, not FirstOrDefault: a cast's play asks each time, and the lambda caught name
            if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
        return null;
    }

    /// <summary>
    /// The KFM <paramref name="kfmEntry"/> of <paramref name="archive"/> with its unnamed rows named from the kfs beside it
    /// (<see cref="NameUnnamed"/>): what the actor plays under an id is the kf's sequence, so its name is the one a by-name
    /// lookup (Idle_A, Walk_A) and the actor manager's GetSequenceData(id)->GetName() see (NiActorManager::AddSequenceData,
    /// NiActorManager.cpp:293-329).
    /// </summary>
    public static KfmFile Load(PackSet packs, string archive, string kfmEntry)
    {
        var k = Load(packs.Read(archive, kfmEntry));
        string folder = kfmEntry[..(kfmEntry.LastIndexOf('/') + 1)];
        k.NameUnnamed(kf =>
        {
            string e = folder + Path.GetFileName(kf.Replace('\\', '/')).ToLowerInvariant();
            return packs.Exists(archive, e) ? packs.Read(archive, e) : null;
        });
        return k;
    }

    /// <summary>
    /// Names each row that has no name with its kf's sequence: a row's name picks the kf's NiSequenceData of that name (every
    /// named row's name is one of its kf's sequences), and a row without one loads the kf's top object 0
    /// (NiActorManager::AddSequenceData, NiActorManager.cpp:293-329; <see cref="NifFile.RootSequenceName"/>). The kf's sequence name is
    /// often not its file name (a mount's 11001880_WholeRide_Poclain01_Idle_A.kf holds Idle_A). <paramref name="readKf"/>
    /// gives a row's kf (its KFM path) or null; a row whose kf is missing stays unnamed. Returns how many were named.
    /// </summary>
    public int NameUnnamed(Func<string, byte[]> readKf)
    {
        int named = 0;
        for (int i = 0; i < Sequences.Count; i++)
        {
            var s = Sequences[i];
            if (s.Name.Length > 0 || readKf(s.KfPath) is not { } kf || NifFile.RootSequenceName(kf) is not { Length: > 0 } name) continue;
            Sequences[i] = s with { Name = name };
            named++;
        }
        return named;
    }

    public static KfmFile Load(byte[] d)
    {
        const string magic = ";Gamebryo KFM File Version 30.2.0.3b\n";
        if (!Encoding.Latin1.GetString(d, 0, Math.Min(d.Length, magic.Length)).Equals(magic)) throw new InvalidDataException("not a 30.2.0.3b KFM");
        int o = magic.Length;
        uint U() { o += 4; return BitConverter.ToUInt32(d, o - 4); }
        float F() { o += 4; return BitConverter.ToSingle(d, o - 4); }
        string S() { int n = (int)U(); o += n; return Encoding.Latin1.GetString(d, o - n, n); }
        var k = new KfmFile();
        o++;                         // endian byte
        k.Nif = S(); k.Root = S();
        // the default sync and non-sync transitions: both types, then both durations
        var syncType = (TransitionType)U(); var nonSyncType = (TransitionType)U();
        float syncDur = F(), nonSyncDur = F();
        k.DefaultSync = new Transition(syncType, syncDur);
        k.DefaultNonSync = new Transition(nonSyncType, nonSyncDur);
        uint count = U();
        for (uint i = 0; i < count; i++)
        {
            int id = (int)U(); string kf = S(), name = S();
            uint nt = U();
            for (uint t = 0; t < nt; t++)
            {
                int dest = (int)U();
                var type = (TransitionType)U();
                if (type == TransitionType.DefaultNonSync) continue;
                if (type == TransitionType.DefaultSync) { k.transitions[(id, dest)] = k.DefaultSync; continue; }
                float dur = F();
                int pairs = (int)U();
                for (int c = 0; c < pairs; c++) { S(); S(); }      // start key, target key
                int chain = (int)U();
                var links = chain == 0 ? Array.Empty<(int, float)>() : new (int, float)[chain];
                for (int c = 0; c < chain; c++) links[c] = ((int)U(), F());   // sequence id, duration
                k.transitions[(id, dest)] = new Transition(type, dur, pairs, chain) { Chain = links };
            }
            k.Sequences.Add(new Sequence(id, kf, name));
        }
        return k;
    }
}
