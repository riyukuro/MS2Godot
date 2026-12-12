using Ms2.Formats.World;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The tail and glide effects' parts that the request's kind decides. The client asks for a tail link and its end effect
/// (CTailEffectObject FUN_140acee90 / FUN_140acf570, taileffectobject.cpp:165-185, :230-256) and for StateGlide's idle and
/// run effects (stateglide.cpp:144-149, :237-258) with the effect target's kind written to 0 (taileffectobject.cpp:179, :254;
/// stateglide.cpp:146, :240, :255) over the 9 NoticeMessage's constructor sets (unit_140a52ef0_noticemessageaccessors.cpp:21-25), so for these files CEffectParam::vfunc_7
/// (effectservice.cpp:245-259) skips every onlyCasterMyPC part, a soundMusic part passes the kind &lt;= 1 gate, and
/// EffectSkipMgr::IsOutOfView (effectskipmgr.cpp:133-151) culls nothing. Lists the parts per data set that change against
/// the own PC's kind 1 and another PC's kind 3.
/// </summary>
[DataFixture]
public class TailGlideEffectCensusTests
{
    [Test]
    [GameData]
    public void TheTailAndGlideEffectPartsTheKindDecides()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var effects = EffectTable.For(packs);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in TailEffectTable.Load(packs).All)
        {
            if (!string.IsNullOrEmpty(row.EffectPath)) files.TryAdd(row.EffectPath, $"tail {row.Id} link");
            if (!string.IsNullOrEmpty(row.EndEffectPath)) files.TryAdd(row.EndEffectPath, $"tail {row.Id} end");
        }
        foreach (var row in GlideDataTable.Load(packs).Rows)
        {
            if (!string.IsNullOrEmpty(row.EffectIdle)) files.TryAdd(row.EffectIdle, $"glide {row.Id} idle");
            if (!string.IsNullOrEmpty(row.EffectRun)) files.TryAdd(row.EffectRun, $"glide {row.Id} run");
        }

        int read = 0, parts = 0, onlyCaster = 0, onlyTarget = 0, genderJob = 0, music = 0, camera = 0, vibrate = 0, sound = 0, soundByJob = 0, offSkip = 0;
        var callerOnly = new List<string>();
        var lines = new List<string>();
        foreach (var (file, use) in files)
        {
            if (effects.Get(file) is not { } list) { lines.Add($"missing {file} ({use})"); continue; }
            read++;
            foreach (var p in list)
            {
                parts++;
                var flags = new List<string>();
                if (p.OnlyCasterMyPC) { onlyCaster++; flags.Add("onlyCasterMyPC"); callerOnly.Add($"{file} onlyCasterMyPC"); }
                if (p.OnlyTargetMyPC) { onlyTarget++; flags.Add("onlyTargetMyPC"); callerOnly.Add($"{file} onlyTargetMyPC"); }
                if (p.Gender != 2 || p.JobCode != 0) { genderJob++; flags.Add($"gender {p.Gender} job {p.JobCode}"); }
                if (p.TypeId == 3) { music++; flags.Add("soundMusic"); }
                if (p.TypeId == EffectSkipTable.TypeCameraMove) { camera++; flags.Add("cameraMove"); }
                if (p.TypeId == EffectSkipTable.TypeVibrate) { vibrate++; flags.Add("vibrate"); }
                if (p.TypeId == EffectSkipTable.TypeSoundEvent)
                {
                    sound++;
                    // byJob (CSoundEventEffectParam::vfunc_1, soundeventmgr.cpp:283-307; a soundEvent part has no byGender):
                    // the event follows the owner's job code (GetOwnerJobCode, CSoundEventEffect::vfunc_3, :476)
                    if (p.JobEvents != null) { soundByJob++; flags.Add($"soundEvent byJob ({p.JobEvents.Count} jobs)"); }
                }
                if (p.OffSkip) offSkip++;
                if (flags.Count > 0) lines.Add($"{file} ({use}) {p.Type}: {string.Join(", ", flags)}");
            }
        }
        TestContext.Out.WriteLine($"tail + glide effect files {files.Count}, read {read}, parts {parts}: onlyCasterMyPC {onlyCaster}, "
            + $"onlyTargetMyPC {onlyTarget}, gender/job {genderJob}, soundMusic {music}, cameraMove {camera}, vibrate {vibrate}, "
            + $"soundEvent {sound} (byJob {soundByJob}), offSkip {offSkip}");
        foreach (var l in lines) TestContext.Out.WriteLine(l);
        string option = System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/effectoption.xml"));
        for (int q = 0; q < 5; q++)
        {
            var skip = EffectSkipTable.Parse(option, q);
            TestContext.Out.WriteLine($"effectOption quality {q}: nif myPC {skip.ViewDistance(EffectSkipTable.RowNif, 1)} PC {skip.ViewDistance(EffectSkipTable.RowNif, 3)}, "
                + $"sound myPC {skip.ViewDistance(EffectSkipTable.RowSound, 1)} PC {skip.ViewDistance(EffectSkipTable.RowSound, 3)}");
        }
        Assert.That(read, Is.GreaterThan(0), "no tail or glide effect file read");
        // kind 0 plays what kind 1 / 3 played only while no part is limited to the own PC as caster or target: kind 0 skips
        // every onlyCasterMyPC part (CEffectParam::vfunc_7, effectservice.cpp:245-259) that the own PC's kind 1 played
        Assert.That(onlyCaster + onlyTarget, Is.Zero, "tail / glide parts limited to the own PC: " + string.Join("; ", callerOnly));
    }
}
