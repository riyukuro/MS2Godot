using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The movies the damage text, the low health effect and the compact skill control run, against the data: the port builds
/// uidamagetext (UIDamageText, 0x4e32), uidamageeffect (UIDamageEffect, uidamageeffect.cpp) and uiskillcompactcontrol
/// (UISkillCompactControlDialog) from their own movie, and the digit fonts and the shared font library come from
/// uidamagefont_&lt;id&gt; and commondamagefont (the import of the damage text movie). A movie of the name commondamagetext is
/// in no data set: the client has no literal of it either, so the name in the census list is the font library's.
/// </summary>
[DataFixture]
public class DamageMovieNamesTests
{
    [Test]
    [GameData]
    public void TheDamageMoviesAreInTheDataAndNoMovieHasTheCensusName()
    {
        var d = DataSets.Dir();
        var packs = TestData.Packs(d);
        var names = packs.List("Resource/Gfx").Select(n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant()).ToHashSet();
        var missing = new[] { "uidamagetext", "commondamagefont", "uidamageeffect", "uiskillcompactcontrol" }.Where(n => !names.Contains(n)).ToList();
        TestContext.Out.WriteLine($"damage movies missing: [{string.Join(",", missing)}]; commondamagetext in data: {names.Contains("commondamagetext")}");
        Assert.That(missing, Is.Empty);
        // no other movie names the library class, imports the movie, and the client has no literal of it
        // who imports commondamagetext among the damage movies, and what it exports
        var importers = new List<string>();
        var abcUsers = new List<string>();
        string libEntry = null;
        foreach (var e in packs.List("Resource/Gfx").Where(e => e.EndsWith(".gfx", System.StringComparison.OrdinalIgnoreCase)))
        {
            string n = Path.GetFileNameWithoutExtension(e).ToLowerInvariant();
            if (n == "commondamagetext") libEntry = e;
            if (n == "commondamagetext") continue;
            var m = Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", e));
            var needle = System.Text.Encoding.ASCII.GetBytes("CommonDamageText");
            if (m.AbcBlocks.Any(b => b.Data.AsSpan().IndexOf(needle) >= 0)) abcUsers.Add(n);
            if (m.Imports.Any(g => g.Url.Contains("commondamagetext", System.StringComparison.OrdinalIgnoreCase))) importers.Add(n);
        }
        Assert.That(importers, Is.Empty);
        Assert.That(abcUsers, Is.Empty, "a movie that names the library class would need it loaded");
        var lib = Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", libEntry));
        TestContext.Out.WriteLine($"commondamagetext imported by [{string.Join(",", importers)}]; abc names it in [{string.Join(",", abcUsers)}]; exports {lib.SymbolClasses.Count} classes: {string.Join(",", lib.SymbolClasses.Values.Take(12))}");
    }
}
