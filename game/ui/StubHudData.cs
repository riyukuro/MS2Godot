using Ms2.Net.Packets;

namespace Ms2Godot.Ui;

/// <summary>HUD numbers until the field packets feed them: the player is a Ms2.Net <see cref="UserBlock"/> (the same block FieldAddUser carries).</summary>
public sealed class StubHudData
{
    /// <summary>The one HUD data set: the HUD scenes read it and live mode writes the server's numbers into it.</summary>
    public static StubHudData Instance { get; } = new();
    public UserBlock Player = new() { CharacterId = 1001, Name = "Player", Level = 21, Job = 1, JobCode = 1, HpMax = 981, HpCurrent = 981, Channel = 1, GearScore = 0 };
    public int SpMax = 100, SpCurrent = 100;
    public int EpMax = 120, EpCurrent = 120;
    public double ExpPercent = 3.87, AdventureExpPercent = 0;
    public long Mesos = 0, Merets = 0;
    /// <summary>The ServerEnter wallet longs (<see cref="ServerEnter.Wallet"/>), null before a live entry.</summary>
    public long[] Wallet;
    /// <summary>The data's region (LobbyFeatures.LocaleOf): KR on the KMS data, NA on GMS2.</summary>
    public string Locale => Ms2.Ui.LobbyFeatures.LocaleOf(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir));
    /// <summary>The fields whose taxi station the player has found (the login packet's list, OnTaxi adds to it). The
    /// reference run had found Tria's: its minimap shows the station enabled. Offline only: a live entry replaces the list
    /// with the ServerEnter one, or an empty one when the packet is missing (LiveSession).</summary>
    public HashSet<int> FoundTaxis = new() { 2000001 };
    /// <summary>DAT_143ab3058, the fields the player has been to: the login packet's first int list (OnServerEnter,
    /// scenestategame.cpp:2108-2114), then each field loaded whose world map tile is public, and its parent field
    /// (WorldService::FUN_141bd7bf0 / FUN_141bd7c60, worldservice_1.cpp:8161-8194). Offline it starts empty.</summary>
    public HashSet<int> VisitedFields = new();
    /// <summary>The fields loaded since the world map's tiles were last read: FUN_141bd7bf0's candidates (the parent, then the
    /// field), kept until the tile table is there to test them.</summary>
    public List<int> LoadedFields = new();
    /// <summary>The field's interact objects' state from the server (1 = reactable). The reference run's extract station
    /// shows on its minimap, which only state 1 allows.</summary>
    public int InteractState = 1;
    /// <summary>
    /// The features the run's client has on and off from table/feature.xml (CFeatureManager::IsFeatureEnabledByName,
    /// featuremanager.cpp:832; there is no server list). Keyed by Settings.DataDir so switching data folders or reading
    /// before Settings.DataDir is set never keeps a stale or empty set.
    /// </summary>
    static readonly object featuresGate = new();
    static readonly HashSet<string> emptyFeatures = new(StringComparer.Ordinal);
    static string featuresDir;
    static HashSet<string> featuresOn;
    static HashSet<string> featuresOff;
    static (HashSet<string> On, HashSet<string> Off) Features()
    {
        string dir = Settings.DataDir;
        lock (featuresGate)
        {
            if (string.IsNullOrEmpty(dir))
            {
                featuresOn = featuresOff = null;
                featuresDir = null;
                return (emptyFeatures, emptyFeatures);
            }
            if (featuresOn != null && string.Equals(featuresDir, dir, StringComparison.Ordinal))
                return (featuresOn, featuresOff);
            try
            {
                var packs = Ms2.Formats.Pack.PackSet.Shared(dir);
                featuresOn = Ms2.Ui.LobbyFeatures.Enabled(packs);
                featuresOff = Ms2.Ui.LobbyFeatures.Disabled(packs);
                featuresDir = dir;
                return (featuresOn, featuresOff);
            }
            catch (Exception e)
            {
                Godot.GD.PushWarning("features: " + e.Message);
                featuresOn = featuresOff = null;
                featuresDir = null;
                return (emptyFeatures, emptyFeatures);
            }
        }
    }
    public HashSet<string> FeaturesOn => Features().On;
    public HashSet<string> FeaturesOff => Features().Off;
    /// <summary>The offline player's object id (its buffs' owner and caster).</summary>
    public int ObjectId = 1;
    /// <summary>The own buffs, as the own FieldAddUser's list would add them. The reference run shows Snipe (10500111 level 1,
    /// keep condition 99, enabled, no span) above Q.</summary>
    public List<BuffPacket> Buffs = new() { new(BuffPacket.Add, 1, 1, 1, 0, new BuffState(0, 0, 10500111, 1, 1, 1), 0) };

    public double HpRatio => Player.HpMax == 0 ? 0 : (double)Player.HpCurrent / Player.HpMax;
    public double SpRatio => SpMax == 0 ? 0 : (double)SpCurrent / SpMax;
}
