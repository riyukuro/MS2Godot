using System;
using System.IO;
using System.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Which timeShowEnabled effect models show by day or by night only under the day and night cycle (<see cref="TimeShow"/>).</summary>
[DataFixture]
public class TimeShowTests
{
    [Test]
    public void KindsByName()
    {
        foreach (var n in new[] { "eff_firefly_01_", "eff_co_firfly_01_", "eff_co_firefly_01_blue_", "eff_el_milkyway_02_" })
            Assert.That(TimeShow.Kind(n), Is.EqualTo(TimeShowKind.Night), n);
        foreach (var n in new[] { "eff_chs_he_sunlight_01_", "eff_co_sunline_01_", "eff_he_rainbow_02_", "eff_he_butterfly_A01_", "ks_npc_butterfly_b01_", "eff_ca_shimmer_01_" })
            Assert.That(TimeShow.Kind(n), Is.EqualTo(TimeShowKind.Day), n);
        foreach (var n in new[] { "eff_co_torchlight_01_", "eff_co_smoke_steam_01_", "eff_he_fountain_01_", "eff_shadow_ghost_01_", "", null })
            Assert.That(TimeShow.Kind(n), Is.EqualTo(TimeShowKind.Always), n ?? "null");
    }

    [Test]
    public void OnlyTheFlagMakesAKind()
    {
        var flat = new FlatModel { Name = "eff_el_milkyway_01_" };
        var e = new FieldEntity { Raw = new XEntity { Id = "m", ModelName = flat.Name }, Flat = flat };
        Assert.That(TimeShow.Kind(e), Is.EqualTo(TimeShowKind.Always), "no timeShowEnabled");
        flat.Props[EnvironmentSounds.TimeShow] = "True";
        Assert.That(TimeShow.Kind(e), Is.EqualTo(TimeShowKind.Night));
    }

    [Test]
    public void NightKindsShowFromTheThresholdAndDayKindsBelowIt()
    {
        float below = TimeShow.Threshold - 0.01f;
        Assert.That(TimeShow.Shown(TimeShowKind.Night, TimeShow.Threshold), Is.True);
        Assert.That(TimeShow.Shown(TimeShowKind.Night, below), Is.False);
        Assert.That(TimeShow.Shown(TimeShowKind.Day, TimeShow.Threshold), Is.False);
        Assert.That(TimeShow.Shown(TimeShowKind.Day, below), Is.True);
        Assert.That(TimeShow.Shown(TimeShowKind.Always, 0f) && TimeShow.Shown(TimeShowKind.Always, 1f), Is.True);
        // the cycle's own hours: noon shows the day kinds, midnight the night kinds, never both
        Assert.That(TimeShow.Shown(TimeShowKind.Day, DayNight.At(0.5).Night) && !TimeShow.Shown(TimeShowKind.Night, DayNight.At(0.5).Night), Is.True);
        Assert.That(TimeShow.Shown(TimeShowKind.Night, DayNight.At(0).Night) && !TimeShow.Shown(TimeShowKind.Day, DayNight.At(0).Night), Is.True);
    }

    /// <summary>Every flat that sets timeShowEnabled, through the rule: the fireflies and the milky way are night kinds, the
    /// one flat with a night timing is one, none carries a day or night ambience or another timing, and the counts per kind
    /// are logged for the report.</summary>
    [Test]
    [GameData]
    public void EveryTimeShowFlat()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        var kinds = packs.List(XBlock.Archive)
            .Where(x => x.StartsWith("flat/", StringComparison.OrdinalIgnoreCase) && x.EndsWith(".flat", StringComparison.OrdinalIgnoreCase))
            .Select(x => flats.Get(Path.GetFileNameWithoutExtension(x)))
            .Where(f => f != null && f.Props.TryGetValue(EnvironmentSounds.TimeShow, out var v) && v.Equals("True", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => f, f => TimeShow.Kind(f.Name));
        string Of(TimeShowKind k) => $"{kinds.Count(x => x.Value == k)} ({string.Join(", ", kinds.Where(x => x.Value == k).Select(x => x.Key.Name).OrderBy(n => n))})";
        TestContext.Progress.WriteLine($"{DataSets.Var}: {kinds.Count} timeShowEnabled flats; night {Of(TimeShowKind.Night)}; day {Of(TimeShowKind.Day)}; always {kinds.Count(x => x.Value == TimeShowKind.Always)}");
        Assert.That(kinds.Count, Is.GreaterThan(40));
        Assert.That(kinds.Keys.All(f => f.Mixins.Contains("EffectMesh")), Is.True, "every one is an effect model");
        Assert.That(kinds.Where(x => x.Key.Name.Contains("milkyway", StringComparison.OrdinalIgnoreCase) || x.Key.Name.Contains("firefly", StringComparison.OrdinalIgnoreCase))
            .All(x => x.Value == TimeShowKind.Night), Is.True);
        foreach (var (f, k) in kinds)
            if (f.Props.TryGetValue("nightVisibleTiming", out var t) && double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var night) && night > 0)
                Assert.That(k, Is.EqualTo(TimeShowKind.Night), f.Name);
        // the MS2TimeAmbSetting values hold nothing to take over: no flat of these sets dayAmb or nightAmb (those are the sound
        // flats' ambience slots, empty there too), and every day or night timing is 0 but one firefly flat's night timing
        foreach (var f in kinds.Keys)
            Assert.That(f.Props.ContainsKey("dayAmb") || f.Props.ContainsKey("nightAmb"), Is.False, f.Name);
        bool Timed(FlatModel f, string k) => f.Props.TryGetValue(k, out var v) && double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var d) && d != 0;
        Assert.That(kinds.Keys.Count(f => Timed(f, "dayVisibleTiming") || Timed(f, "nightVisibleTiming")), Is.LessThanOrEqualTo(1));
        Assert.That(kinds.Count(x => x.Value == TimeShowKind.Night), Is.GreaterThanOrEqualTo(5));
        Assert.That(kinds.Count(x => x.Value == TimeShowKind.Day), Is.GreaterThanOrEqualTo(5));
    }
}
