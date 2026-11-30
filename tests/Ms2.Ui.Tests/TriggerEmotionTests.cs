using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Ui.Guide;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>StateTriggerEmotion (stateemotionidle.cpp:384-460): the list mode plays each name once, the timed mode replays
/// the first until the duration has passed, and the flag lasts until the state is left.</summary>
[DataFixture]
public class TriggerEmotionTests
{
    [Test]
    public void ListModePlaysEachNameOnceThenIdle()
    {
        var s = new TriggerEmotion();
        Assert.That(s.Enter(new TriggerEmotionData(new[] { "A", "B", "C" }, 0, 0, 0, false), 1000), Is.EqualTo("A"));
        Assert.That(s.EndOfSequence(1500), Is.EqualTo("B"));
        Assert.That(s.EndOfSequence(99999), Is.EqualTo("C"));
        Assert.That(s.EndOfSequence(99999), Is.Null);
    }

    [Test]
    public void TimedModeReplaysTheFirstUntilTheDuration()
    {
        var s = new TriggerEmotion();
        Assert.That(s.Enter(new TriggerEmotionData(new[] { "A" }, 1, 1, 3000, true), 1000), Is.EqualTo("A"));
        Assert.That(s.Flag, Is.EqualTo(1));
        Assert.That(s.EndOfSequence(2000), Is.EqualTo("A"));
        Assert.That(s.EndOfSequence(3999), Is.EqualTo("A"));
        Assert.That(s.EndOfSequence(4000), Is.Null);
        s.Leave();
        Assert.That(s.Flag, Is.EqualTo(0));
    }

    [Test]
    public void EnteringAgainStartsTheNewListFromItsFirst()
    {
        var s = new TriggerEmotion();
        s.Enter(new TriggerEmotionData(new[] { "A", "B" }, 0, 0, 0, false), 0);
        s.EndOfSequence(10);
        Assert.That(s.Enter(new TriggerEmotionData(new[] { "C", "D" }, 0, 0, 0, false), 20), Is.EqualTo("C"));
        Assert.That(s.EndOfSequence(30), Is.EqualTo("D"));
        Assert.That(s.Enter(new TriggerEmotionData(System.Array.Empty<string>(), 0, 0, 0, false), 40), Is.Null);
    }
    /// <summary>The sequence names the trigger xmls (Xml.m2d trigger/) give the own pc's emotion state: arg1 of
    /// SetPcEmotionSequence (a list, the Ui trigger's sub 7) and SetPcEmotionLoop (sub 8), the action name in any case;
    /// each with the first file that names it.</summary>
    static SortedDictionary<string, string> PcEmotionNames(PackSet packs)
    {
        var names = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("trigger/", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e, StringComparer.Ordinal))
        {
            var bytes = packs.Read("Xml", entry);
            if (bytes.AsSpan().IndexOf("motion"u8) < 0) continue;
            System.Xml.Linq.XDocument doc;
            try { doc = PackXml.Parse(bytes); } catch (System.Xml.XmlException) { continue; }
            foreach (var a in doc.Descendants("action"))
            {
                var action = (string)a.Attribute("name") ?? "";
                if (!action.Equals("SetPcEmotionSequence", StringComparison.OrdinalIgnoreCase)
                    && !action.Equals("SetPcEmotionLoop", StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var n in ((string)a.Attribute("arg1") ?? "").Split(','))
                    if (n.Trim().Length != 0) names.TryAdd(n.Trim(), entry);
            }
        }
        return names;
    }

    /// <summary>The names neither body has, as "body/name (file)", and the number of names.</summary>
    static (List<string> Missing, int Names) Unresolved(string variable)
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = PcEmotionNames(packs);
        var missing = new List<string>();
        foreach (var body in new[] { "male", "female" })
            foreach (var (name, file) in names)
                if (!BodySequences.Exists(packs, body, name)) missing.Add($"{body}/{name} ({file})");
        TestContext.WriteLine($"{variable}: {names.Count} names; not on a body: {(missing.Count == 0 ? "none" : string.Join(", ", missing))}");
        return (missing, names.Count);
    }

    /// <summary>Two names the trigger data gives that no body has (the bodies have emotion_hello_a and
    /// emotion_halloween_surprise_a): the client finds no sequence for them either.</summary>
    static readonly string[] DataLacks =
    {
        "male/Emotion_Surprise_A (trigger/52000133_qd/main.xml)", "male/Hello_A (trigger/52000132_qd/main.xml)",
        "female/Emotion_Surprise_A (trigger/52000133_qd/main.xml)", "female/Hello_A (trigger/52000132_qd/main.xml)",
    };

    /// <summary>
    /// The trigger emotion names (0x35) on every mount kfm: riding, PCBase::vfunc_59 (pcbase.cpp:1107-1110) hands 0x35 to
    /// the ridee, which registers StateTriggerEmotion (ridee.cpp:373) and plays the names on its own model
    /// (stateemotionidle.cpp:410-414, PCBase::PlayAnimation with m_pOwner the ridee). A kfm without the name plays nothing,
    /// EndOfSequence never comes and the mount holds the state (Player.PlayMountTriggerEmotion). The name is found as
    /// Mount.SequenceKey finds it: the kfm's sequence of that name (any case) whose kf is in the kfm's folder. Returns the
    /// names, the kfms and the "kfm:name" pairs found.
    /// </summary>
    static (int Names, int Kfms, List<string> Found) OnMountKfms(PackSet packs)
    {
        var names = PcEmotionNames(packs);
        var kfms = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();
        var ids = packs.List("Xml").Where(e => e.StartsWith("riding/") && e.Count(c => c == '/') == 1 && e.EndsWith(".xml"))
            .Select(e => int.TryParse(e[7..^4], out var id) ? id : -1).Where(id => id > 0).OrderBy(id => id);
        foreach (var id in ids)
        {
            if (PackXml.Parse(packs.Read("Xml", $"riding/{id:D8}.xml")).Root?.Element("riding")?.Element("basic") == null) continue;
            var d = Ms2Godot.Movement.RideData.Load(packs, id);
            if (string.IsNullOrEmpty(d.Kfm)) continue;      // an object mount: no kfm, nothing plays
            foreach (var g in d.Kfm2 is { Length: > 0 } ? new[] { 0, 1 } : new[] { 1 })
            {
                string file = d.KfmFor(g).ToLowerInvariant() + ".kfm";
                string archive = null, entry = null;
                foreach (var a in MountArchives)
                    if (packs.FindByFileName(a, file) is { } e) { archive = a; entry = e; break; }
                if (entry == null || !kfms.Add(entry)) continue;
                var kfm = KfmFile.Load(packs.Read(archive, entry));
                string folder = entry[..entry.LastIndexOf('/')];
                foreach (var name in names.Keys)
                    if (kfm.ByName(name) is { } q && packs.Exists(archive, $"{folder}/{Path.GetFileName(q.KfPath.Replace('\\', '/')).ToLowerInvariant()}"))
                        found.Add($"{entry}:{name}");
            }
        }
        return (names.Count, kfms.Count, found);
    }

    /// <summary>Mount.ModelArchives: the archives a mount's kfm is found in by name, in the port's order.</summary>
    static readonly string[] MountArchives = { "Resource/Model/Npc", "Resource/Model/Map", "Resource/Model/Item", "Resource/Model/Effect" };

    /// <summary>The trigger emotion names mount kfms have: the npc action names the npc-model mounts carry (Idle_A on nearly
    /// every mount). Every other name (the pc emotions: Emotion_*, Dance_* ...) is on no mount, so a ridden mount holds the
    /// state for it. Down_Idle_B is on one KMS kfm only.</summary>
    static readonly string[] NpcActionNames =
        { "Attack_Idle_A", "Bore_A", "Dead_A", "Down_B", "Down_Idle_A", "Down_Idle_B", "Idle_A", "Stun_A", "Talk_A", "Talk_B" };

    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    [GameData]
    public void OnlyTheNpcActionNamesOfTheTriggerEmotionsAreOnMountKfms(string env)
    {
        using var packs = new PackSet(DataSets.DirOf(env));
        var (names, kfms, found) = OnMountKfms(packs);
        var byName = found.GroupBy(f => f[(f.LastIndexOf(':') + 1)..], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        TestContext.WriteLine($"{env}: {names} names x {kfms} mount kfms = {names * kfms} pairs; {found.Count} on a mount kfm: "
            + string.Join(", ", byName.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => $"{k.Key} {k.Value}")) + $"; {names - byName.Count} names on none");
        Assert.That(names, Is.GreaterThan(50));
        Assert.That(kfms, Is.GreaterThan(300));
        Assert.That(byName.Keys, Is.SubsetOf(NpcActionNames), "a trigger emotion name a mount kfm has plays on the mount");
        Assert.That(byName.Keys, Is.SupersetOf(new[] { "Attack_Idle_A", "Bore_A", "Dead_A", "Idle_A", "Stun_A", "Talk_A" }));
        Assert.That(byName["Idle_A"], Is.GreaterThan(kfms * 9 / 10), "the idle is on nearly every mount kfm");
    }

    [Test]
    [GameData]
    public void EveryTriggerPcEmotionResolvesOnTheBodiesButTheTwoTheDataLacks()
    {
        var (missing, names) = Unresolved("MS2_DATA");
        Assert.That(names, Is.GreaterThan(50));
        Assert.That(missing, Is.EquivalentTo(DataLacks), "a name not listed here is one the port fails to find");
    }

    [Test]
    [GameData("gms2")]
    public void EveryGms2TriggerPcEmotionResolvesOnTheBodiesButTheTwoTheDataLacks()
    {
        var (missing, names) = Unresolved("MS2_GMS2_DATA");
        Assert.That(names, Is.GreaterThan(50));
        Assert.That(missing, Is.EquivalentTo(DataLacks), "a name not listed here is one the port fails to find");
    }
}
