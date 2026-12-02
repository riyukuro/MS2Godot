using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// Every place in game/ that makes an effect scene instance (<c>new EffectInstance(</c>) is in the reviewed table below. A
/// site that plays an effect xml's nif part sets the part's onGround on the instance (SetOnGround or PlaceOnGround), as
/// CNifEffect::vfunc_3 sets it on every part's root whatever its attach type (nifeffectparam.cpp:715) and
/// EffectNode::UpdateWorldData snaps it each frame (effectservice.cpp:941-988). A site that plays no effect xml part (a
/// field entity's own effect, the sky, a guide mark) has no onGround to read. A new site fails here until it is reviewed
/// and added. The scene checks under game/tests/ are not scanned.
/// </summary>
public class EffectOnGroundSiteTests
{
    /// <summary>A reviewed file: how many instances it makes, and whether they play effect xml parts (then the file sets
    /// their onGround).</summary>
    sealed record Site(string File, int Count, bool XmlPart, string Why);

    static readonly Site[] Reviewed =
    {
        new("net/CombatLayer.cs", 1, true, "an effect xml's nif parts on an actor, a node of it or a place (TryScene)"),
        new("scripts/world/RegionSkills.cs", 1, true, "a region skill's or a field effect xml's nif parts, on an actor, its node or a place"),
        new("scripts/world/GroundEffects.cs", 1, true, "a ground action's effect xml (a step's, a land's) at the character's feet"),
        new("scripts/world/TaxiStations.cs", 1, true, "the taxi station's reveal and default effect xmls at the station"),
        new("scripts/world/FieldWeather.cs", 1, false, "the field's sky nif, no effect xml"),
        new("scripts/world/CubeGuideMark.cs", 1, false, "the cube guide mark nif, no effect xml"),
        new("scripts/world/FieldEffects.cs", 2, false, "a field entity's own effect nif (its EffectSpace), no effect xml"),
        new("scripts/world/QuestGuide.cs", 1, false, "the quest guide beam nif, no effect xml"),
    };

    [Test]
    public void EveryEffectInstanceSiteIsReviewedAndItsXmlPartsSnapToTheGround()
    {
        var game = GameDir();
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith("tests/", StringComparison.Ordinal) || rel.StartsWith(".godot/", StringComparison.Ordinal) || rel.Contains("/obj/") || rel.StartsWith("obj/", StringComparison.Ordinal)) continue;
            var text = File.ReadAllText(path);
            int n = 0;
            for (int i = text.IndexOf("new EffectInstance(", StringComparison.Ordinal); i >= 0; i = text.IndexOf("new EffectInstance(", i + 1, StringComparison.Ordinal)) n++;
            if (n > 0) found[rel] = n;
        }
        var bad = new List<string>();
        foreach (var (file, n) in found)
            if (Reviewed.FirstOrDefault(s => s.File == file) is not { } site) bad.Add($"{file}: {n} new sites, not reviewed");
            else if (site.Count != n) bad.Add($"{file}: {n} sites, the table has {site.Count}");
        foreach (var site in Reviewed)
        {
            if (!found.ContainsKey(site.File)) { bad.Add($"{site.File}: in the table, no site"); continue; }
            if (!site.XmlPart) continue;
            var text = File.ReadAllText(Path.Combine(game, site.File));
            if (!text.Contains("part.OnGround", StringComparison.Ordinal)
                || !(text.Contains(".SetOnGround(true", StringComparison.Ordinal) || text.Contains(".PlaceOnGround(", StringComparison.Ordinal)))
                bad.Add($"{site.File}: plays effect xml parts and does not set their onGround on the instance");
        }
        TestContext.WriteLine($"effect instance sites: {found.Values.Sum()} in {found.Count} files, {Reviewed.Count(s => s.XmlPart)} files play xml parts; failing {bad.Count}");
        foreach (var b in bad) TestContext.WriteLine("  BAD " + b);
        Assert.That(bad, Is.Empty);
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        throw new DirectoryNotFoundException("game/");
    }
}
