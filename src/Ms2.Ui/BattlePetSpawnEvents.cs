using Ms2.Net.Packets;
using Ms2.Ui.Skills;

namespace Ms2.Ui;

/// <summary>
/// CGameEventValueBattlePetSpawn (commonfiles/gameeventvalue.cpp:948-1149) driven by GameEventManagerCli
/// (gameeventmanagercli.cpp:77-245) and GameEventBattlePetSpawn::OnStart / vfunc_6 (@0x1403cc840 / @0x1403cc900,
/// commonfiles/gameevent.cpp:4730-4747). Mode 0 events register battle pet spawn fields (AddSpawn / RemoveSpawn) read by
/// TabContentsPetCollect's tooltip (GetFields @0x140426bc0); mode 1 events register improve probabilities (AddImprove /
/// RemoveImprove) and do not add event capture fields.
/// </summary>
public sealed class BattlePetSpawnEvents
{
    sealed record SpawnEntry(int EventId, uint Probability, uint Count, uint[] PetIds);

    readonly Dictionary<int, BattlePetSpawnEvent> events = new();
    readonly Dictionary<uint, SpawnEntry> spawns = new();
    readonly Dictionary<uint, List<uint>> petFields = new();
    readonly Dictionary<uint, (uint EventId, uint Probability)> improves = new();

    /// <summary>GameEventManagerCli::Dispatch (:77-95) for one GameEvent message.</summary>
    public void Apply(GameEventMessage m)
    {
        switch (m.Kind)
        {
            case 0:
            case 1:
                // Packet0 / Packet1 -> Add (@0x140ceb730, :212-221): an id already held is not added again; else OnStart
                foreach (var e in m.EventContexts.OfType<BattlePetSpawnEvent>())
                {
                    if (events.ContainsKey(e.Id)) continue;
                    events[e.Id] = e;
                    Start(e);
                }
                break;
            case 2:
                // Packet2 -> Find, Remove (@0x140ceb880, :174-187, :225-235): vfunc_6 takes the event's spawns off
                foreach (int id in m.RemovedIds)
                {
                    if (!events.Remove(id, out var prev)) continue;
                    Stop(prev);
                }
                break;
            case 3:
                // Packet3 -> Update (@0x140ceba50, :238-244), GameEvent::vfunc_7 (@0x1402e2220, gameeventbase.cpp:203-208):
                // runs prev->vfunc_6 when held, replaces the entry, then runs OnStart
                foreach (var e in m.EventContexts.OfType<BattlePetSpawnEvent>())
                {
                    if (events.TryGetValue(e.Id, out var prev)) Stop(prev);
                    events[e.Id] = e;
                    Start(e);
                }
                break;
        }
    }

    /// <summary>GameEventManagerCli::Clear (@0x140ceac00, :98-107), run when leaving the game scene (scenestategame.cpp:1314).</summary>
    public void Clear()
    {
        events.Clear();
        spawns.Clear();
        petFields.Clear();
        improves.Clear();
    }

    /// <summary>CGameEventValueBattlePetSpawn::GetFields (@0x140426bc0, gameeventvalue.cpp:1139-1149): every active event
    /// field for <paramref name="petId"/> in CRBMultiMap insertion order (no deduplication).</summary>
    public IReadOnlyList<uint> GetFields(uint petId) =>
        petFields.TryGetValue(petId, out var list) ? list : Array.Empty<uint>();

    /// <summary>CGameEventValueBattlePetSpawn::GetImproveProbability (@0x140426a50, gameeventvalue.cpp:1113-1125): the field's
    /// active improve probability, falling back to field 0, else 0.</summary>
    public uint GetImproveProbability(uint fieldId)
    {
        if (improves.TryGetValue(fieldId, out var imp)) return imp.Probability;
        if (improves.TryGetValue(0, out imp)) return imp.Probability;
        return 0;
    }

    // GameEventBattlePetSpawn::OnStart (@0x1403cc840, commonfiles/gameevent.cpp:4730-4736)
    void Start(BattlePetSpawnEvent e)
    {
        if (e.Mode == 0) AddSpawn(e.Id, e.Values);
        else if (e.Mode == 1) AddImprove((uint)e.Id, e.Values);
    }

    // GameEventBattlePetSpawn::vfunc_6 (@0x1403cc900, commonfiles/gameevent.cpp:4740-4746)
    void Stop(BattlePetSpawnEvent e)
    {
        if (e.Mode == 0) RemoveSpawn(e.Id, e.Values);
        else if (e.Mode == 1) RemoveImprove(e.Id, e.Values);
    }

    // CGameEventValueBattlePetSpawn::AddSpawn (@0x1404255b0, gameeventvalue.cpp:950-1002)
    void AddSpawn(int eventId, string strValues)
    {
        var xml = AdditionalLevelData.ParseValues(strValues);
        if (xml == null) return;
        if (!TryParseList(xml, "targetFieldIDs", out var fields)) return;
        if (!TryParseList(xml, "spawnProbabilities", out var probabilities) || fields.Length != probabilities.Length) return;
        if (!TryParseList(xml, "spawnCounts", out var counts) || fields.Length != counts.Length) return;
        if (!TryParseList(xml, "spawnPetIDs", out var pets)) return;
        for (int i = 0; i < fields.Length; i++)
        {
            uint fieldId = fields[i];
            for (int j = 0; j < pets.Length; j++)
            {
                if (!petFields.TryGetValue(pets[j], out var list))
                    petFields[pets[j]] = list = new List<uint>();
                list.Add(fieldId);
            }
            spawns[fieldId] = new SpawnEntry(eventId, probabilities[i], counts[i], pets);
        }
    }

    // CGameEventValueBattlePetSpawn::RemoveSpawn (@0x140425f40, gameeventvalue.cpp:1005-1042)
    void RemoveSpawn(int eventId, string strValues)
    {
        var xml = AdditionalLevelData.ParseValues(strValues);
        if (xml == null) return;
        if (!TryParseList(xml, "targetFieldIDs", out var fields)) return;
        for (int i = 0; i < fields.Length; i++)
        {
            uint fieldId = fields[i];
            if (!spawns.TryGetValue(fieldId, out var spawn) || spawn.EventId != eventId) continue;
            for (int j = 0; j < spawn.PetIds.Length; j++)
            {
                uint petId = spawn.PetIds[j];
                if (!petFields.TryGetValue(petId, out var list)) continue;
                list.RemoveAll(f => f == fieldId);
                if (list.Count == 0) petFields.Remove(petId);
            }
            spawns.Remove(fieldId);
        }
    }

    // CGameEventValueBattlePetSpawn::AddImprove (@0x140426380, gameeventvalue.cpp:1045-1068)
    void AddImprove(uint eventId, string strValues)
    {
        var xml = AdditionalLevelData.ParseValues(strValues);
        if (xml == null) return;
        if (!TryParseList(xml, "targetFieldIDs", out var fields)) return;
        var probabilities = xml.TryGetValue("improveProbabilities", out var s) ? ParseUInts(s) : Array.Empty<uint>();
        if (fields.Length != probabilities.Length) return;
        for (int i = 0; i < fields.Length; i++)
            improves[fields[i]] = (eventId, probabilities[i]);
    }

    // CGameEventValueBattlePetSpawn::RemoveImprove (@0x1404266f0, gameeventvalue.cpp:1071-1092)
    void RemoveImprove(int eventId, string strValues)
    {
        var xml = AdditionalLevelData.ParseValues(strValues);
        if (xml == null) return;
        if (!TryParseList(xml, "targetFieldIDs", out var fields)) return;
        for (int i = 0; i < fields.Length; i++)
            if (improves.TryGetValue(fields[i], out var imp) && imp.EventId == (uint)eventId)
                improves.Remove(fields[i]);
    }

    static bool TryParseList(Dictionary<string, string> xml, string key, out uint[] values)
    {
        values = Array.Empty<uint>();
        if (!xml.TryGetValue(key, out var text) || string.IsNullOrEmpty(text)) return false;
        values = ParseUInts(text);
        return values.Length > 0;
    }

    // FUN_140274fc0 (@0x140274fc0, commonstruct_wc.cpp:189-197): CStringW::Tokenize(L",", pos) with _wtoi cast to unsigned.
    static uint[] ParseUInts(string text)
    {
        var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return Array.Empty<uint>();
        var a = new uint[parts.Length];
        for (int i = 0; i < parts.Length; i++) a[i] = unchecked((uint)Wtoi(parts[i]));
        return a;
    }

    // _wtoi (FUN_140274f40, commonstruct_wc.cpp:185): leading whitespace, optional sign, decimal digits.
    static int Wtoi(string s)
    {
        int i = 0, n = s.Length;
        while (i < n && (s[i] == ' ' || (s[i] >= '\t' && s[i] <= '\r'))) i++;
        bool neg = false;
        if (i < n && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
        long v = 0;
        for (; i < n && s[i] >= '0' && s[i] <= '9'; i++) v = unchecked(v * 10 + (s[i] - '0'));
        return unchecked((int)(neg ? -v : v));
    }
}
