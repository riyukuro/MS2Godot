using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// Every music cue of MS2Sound.fev walked the way the client plays it: the segment that starts sets parameter 5
/// (MusicIntermission) to 0 or 10 in turn (CSoundEventMgr::OnMusicCallback @0x14177caf0, soundeventmgr.cpp:1369-1386) and the
/// segment's first matching end link picks the next one. A cue made of a main and a bridge segment (cue 80: 166 -> 168 when
/// the parameter is 10, 168 -> 166 when it is 0) therefore alternates between the two for as long as it plays; that is the
/// cue's authored loop, not a repeated cue request. The sweep checks that every cue's link targets exist and that every
/// cue plays and then either keeps looping for its first segment starts or ends where a segment has no matching link (an
/// authored end, counted), that cue 80 walks 166, 168, 166, ..., and that every field's BGM trigger sound object
/// (MS2TriggerSound with SoundType BGM) names a cue the project holds.
/// </summary>
[NonParallelizable]
[DataFixture]
public class MusicCueGraphSweepTests
{
    const int Steps = 12;

    static SoundLibrary Library()
    {
        var dir = Path.Combine(DataSets.Dir(), "Sound");
        if (!File.Exists(Path.Combine(dir, "MS2Sound.fev"))) Assert.Ignore("no Sound/MS2Sound.fev under the data");
        return SoundLibrary.Shared(dir);
    }

    /// <summary>The segment ids a cue visits in <see cref="Steps"/> segment starts, or the id of the segment that ended it.</summary>
    static (List<int> Path, bool Ended) Walk(FevProject fev, int cueId)
    {
        var mc = new MusicController(fev);
        mc.PlayMusic(cueId, 0f, MusicController.DefaultPriority, false);
        var path = new List<int>();
        for (int i = 0; i < Steps && mc.CurrentSegment != null; i++)
        {
            path.Add(mc.CurrentSegment.Id);
            mc.OnSegmentStarted();
            if (mc.AdvanceSegment() == null) return (path, true);
        }
        return (path, false);
    }

    [Test] [GameData("kms")] public void KmsEveryCueLoopsOrEndsCleanly() => Cues();
    [Test] [GameData("gms2")] public void Gms2EveryCueLoopsOrEndsCleanly() => Cues();

    static void Cues()
    {
        var fev = Library().Fev;
        int cues = 0, loops = 0, alternating = 0, selfLoops = 0, ends = 0;
        var bad = new List<string>();
        foreach (int id in fev.CueIds.OrderBy(i => i))
        {
            var cue = fev.GetMusicCue(id);
            cues++;
            if (cue.Segments.Count == 0) { bad.Add($"cue {id}: no segments"); continue; }
            var own = cue.Segments.Select(s => s.Id).ToHashSet();
            foreach (var s in cue.Segments)
                foreach (var l in s.OutgoingLinks)
                    if (fev.GetMusicSegment(l.TargetSegmentId) == null) bad.Add($"cue {id}: segment {s.Id} links to {l.TargetSegmentId}, which does not exist");
            var (path, ended) = Walk(fev, id);
            if (path.Count == 0) { bad.Add($"cue {id}: nothing plays"); continue; }
            if (ended) { ends++; continue; }
            loops++;
            var distinct = path.Distinct().Count();
            if (distinct == 1) selfLoops++;
            else if (distinct == 2) alternating++;
        }
        TestContext.Progress.WriteLine($"{cues} music cues: {loops} loop ({selfLoops} on one segment, {alternating} alternating between two), {ends} end within {Steps} segments, {bad.Count} broken");
        Assert.That(bad, Is.Empty, string.Join("\n", bad));
        Assert.That(loops + ends, Is.EqualTo(cues));
    }

    [Test] [GameData("kms")] public void KmsCue80AlternatesMainAndBridge() => MainAndBridge();
    [Test] [GameData("gms2")] public void Gms2Cue80AlternatesMainAndBridge() => MainAndBridge();

    /// <summary>Cue 80 starts on its main segment 166, the toggle to 10 links it to the bridge 168, the toggle back to 0
    /// links the bridge to 166 again, for every segment start of the walk.</summary>
    static void MainAndBridge()
    {
        var (path, ended) = Walk(Library().Fev, 80);
        TestContext.Progress.WriteLine($"cue 80: {string.Join(" ", path)}");
        Assert.That(ended, Is.False, "cue 80 ended");
        Assert.That(path, Is.EqualTo(Enumerable.Range(0, Steps).Select(i => i % 2 == 0 ? 166 : 168)));
    }

    [Test] [GameData("kms")] public void KmsEveryFieldBgmTriggerObjectNamesACue() => TriggerObjects();
    [Test] [GameData("gms2")] public void Gms2EveryFieldBgmTriggerObjectNamesACue() => TriggerObjects();

    static void TriggerObjects()
    {
        var fev = Library().Fev;
        var packs = AudioData.Packs(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int fields = 0, objects = 0, withCue = 0;
        var bad = new List<string>();
        var cuesUsed = new SortedSet<int>();
        foreach (var x in packs.List(XBlock.Archive))
        {
            if (!x.StartsWith("xblock/", StringComparison.OrdinalIgnoreCase) || !x.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase)) continue;
            string map = Path.GetFileNameWithoutExtension(x);
            var field = FieldMap.Load(packs, flats, map);
            fields++;
            foreach (var e in field.Entities)
            {
                if (!e.HasMixin("MS2TriggerSound") || !e.HasMixin("MS2TriggerObject") || e.Get("SoundType") != "BGM") continue;
                objects++;
                string raw = e.Get("soundEventID") ?? "";
                int cue = int.TryParse(raw, out var n) ? n : 0;
                if (cue <= 0) continue;   // plays nothing (TriggerObjectSound::vfunc_2 :562)
                withCue++;
                cuesUsed.Add(cue);
                if (fev.GetMusicCue(cue) == null) bad.Add($"{map} object {(int)e.Number("TriggerObjectID")}: cue {cue} is not in the project");
            }
        }
        TestContext.Progress.WriteLine($"{fields} fields, {objects} BGM trigger sound objects, {withCue} with a cue, {cuesUsed.Count} cues: {string.Join(",", cuesUsed)}");
        Assert.That(bad, Is.Empty, string.Join("\n", bad));
    }

    /// <summary>
    /// The trigger scripts that turn BGM sound objects on and off in a state loop (the dance rooms: one object off, the next
    /// on, round after round over cues 111, 112 and 113) as TriggerObjectSound::vfunc_2 drives them (triggeractioncli.cpp:
    /// 562-581): an object on plays its cue, an object off with a handle plays cue 0, back to the previous music. Thirty rounds
    /// keep landing on the object's cue and the field's own cue, and a repeated request for the cue already playing is
    /// ignored (PlayMusic, soundeventmgr.cpp:1151-1203), so the segment in play and its parameter are not restarted.
    /// </summary>
    [Test] [GameData("kms")] public void KmsADanceRoomLoopKeepsLandingOnItsCues() => DanceLoop();
    [Test] [GameData("gms2")] public void Gms2ADanceRoomLoopKeepsLandingOnItsCues() => DanceLoop();

    static void DanceLoop()
    {
        var fev = Library().Fev;
        var mc = new MusicController(fev);
        const int field = 80;
        Assert.That(mc.PlayMusic(field, 0f, MusicController.DefaultPriority, false), Is.True);
        var handles = new Dictionary<int, int>();
        void On(int obj, int cue)
        {
            mc.PlayMusic(cue, 0f, MusicController.DefaultPriority, false);
            handles[obj] = cue;
            Assert.That(mc.CurrentCueId, Is.EqualTo(cue), $"object {obj} on");
        }
        void Off(int obj, int expect)
        {
            if (!handles.TryGetValue(obj, out int h) || h == 0) return;
            mc.PlayMusic(0, 0f, MusicController.DefaultPriority, false);
            handles[obj] = 0;
            Assert.That(mc.CurrentCueId, Is.EqualTo(expect), $"object {obj} off");
        }
        for (int round = 0; round < 30; round++)
        {
            Off(40000, field); On(30000, 113);
            Off(30000, field); On(20000, 112);
            Off(20000, field); On(30000, 113);
            Off(30000, field); On(40000, 111);
        }
        Off(40000, field);
        var segment = mc.CurrentSegment;
        Assert.That(mc.PlayMusic(field, 0f, MusicController.DefaultPriority, false), Is.False, "the cue already playing: ignored");
        Assert.That(mc.CurrentSegment, Is.SameAs(segment));
    }
}
