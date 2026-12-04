using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every gem damage font movie of the data (uidamagefont_&lt;id&gt;, DamageTextCommon.loadDamageFont) against the class names
/// <see cref="DamageLook"/> makes: the MonsterNormal&lt;id&gt; and MonsterCritical&lt;id&gt; digits (Nor0_&lt;id&gt; .. Nor9_&lt;id&gt;,
/// Cri0_&lt;id&gt; .. Cri9_&lt;id&gt;) are in the font movie. Miss_&lt;id&gt;, Block_&lt;id&gt; and dmg_mc_monstercri_&lt;id&gt; are found by
/// name like every class (getnerateMovieClipFromString's getDefinitionByName) and sit in commondamagefont, the font library
/// DamageTextFactory loads beside uidamagetext (loadSwf("CommonDamageFont.swf")), for the ids that have them; one in no movie
/// gives null (createDamageMovie adds nothing, getCriticalTxt falls back to dmg_mc_monstercri, also in commondamagefont).
/// No class may be in two of the movies, so the lookup order cannot change what a name gives.
/// </summary>
[DataFixture]
public class DamageFontMovieTests
{
    static HashSet<string> Classes(Ms2.Formats.Pack.PackSet packs, string movie) =>
        Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", packs.FindByFileName("Resource/Gfx", movie + ".gfx")))
            .SymbolClasses.Values.ToHashSet(StringComparer.Ordinal);

    [Test]
    [GameData]
    public void EveryFontHoldsItsDigitsAndFindsItsSharedClassesInCommonDamageFont()
    {
        var d = DataSets.Dir();
        var packs = TestData.Packs(d);
        var ids = packs.List("Resource/Gfx").Select(n => Path.GetFileNameWithoutExtension(n).ToLowerInvariant())
            .Where(k => k.StartsWith("uidamagefont_", StringComparison.Ordinal) && int.TryParse(k["uidamagefont_".Length..], out _))
            .Select(k => k["uidamagefont_".Length..]).Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        Assert.That(ids, Is.Not.Empty);
        var own = Classes(packs, "uidamagetext");
        var common = Classes(packs, "commondamagefont");
        Assert.That(common, Does.Contain("dmg_mc_monstercri"), "commondamagefont holds the plain critical text");
        var wrong = new List<string>();
        foreach (var c in own.Where(common.Contains)) wrong.Add("uidamagetext and commondamagefont: " + c);
        int fontCrit = 0, missBlock = 0, absent = 0;
        foreach (var id in ids)
        {
            var classes = Classes(packs, "uidamagefont_" + id);
            foreach (var c in classes.Where(c => own.Contains(c) || common.Contains(c))) wrong.Add($"uidamagefont_{id} and a shared movie: {c}");
            var nor = DamageLook.For("1", "Monster", "Normal", "", id, myDamage: true, gemLoaded: true);
            var cri = DamageLook.For("1", "Monster", "Critical", "", id, myDamage: true, gemLoaded: true);
            for (int k = 0; k < 10; k++)
                foreach (var c in new[] { nor.Glyph(k), cri.Glyph(k) })
                    if (c == null || !classes.Contains(c)) wrong.Add($"uidamagefont_{id}: {c ?? "(null)"}");
            if (cri.FontCritText != null && (classes.Contains(cri.FontCritText) || common.Contains(cri.FontCritText))) fontCrit++;
            else if (cri.CritText == null || !common.Contains(cri.CritText)) wrong.Add($"uidamagefont_{id}: critical text {cri.CritText ?? "(null)"}");
            else absent++;
            foreach (var c in new[] { nor.Glyph(DamageLook.MissKey), nor.Glyph(DamageLook.BlockKey) })
                if (classes.Contains(c) || common.Contains(c)) missBlock++;
                else absent++;
        }
        TestContext.Out.WriteLine($"{ids.Count} font movies, {fontCrit} with their own critical text, {missBlock} Miss / Block classes, {absent} gem classes in no movie");
        Assert.That(fontCrit, Is.GreaterThan(0), "the gem critical texts resolve (commondamagefont)");
        Assert.That(wrong, Is.Empty);
    }
}
