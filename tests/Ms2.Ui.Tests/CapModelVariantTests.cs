using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The model variants a worn cap picks (<see cref="CapModelVariant"/>; CEquipment FUN_1411eb3c0 / FUN_1411eb550 for the hair,
/// FUN_1411eacf0 for the ears and the face): the name rules alone, then every hair under one cap of each variant letter and
/// every cap's ear fold on the KMS data (MS2_DATA) and the GMS2 data (MS2_GMS2_DATA).
/// </summary>
[DataFixture]
public class CapModelVariantTests
{
    [TestCase("Data/Resource/Model/Item/1/13/11300018_C_ProbationMage_C.nif", "C", 55)]
    [TestCase("Data/Resource/Model/Item/1/13/11300004_C_SilverCrown_F.nif", "F", 53)]
    [TestCase("urn:00200007_F_JujuWave_P_A", "A", 26)]
    [TestCase("Data/Resource/Model/Item/0/05/00500001_F_BodyEar.nif", "A", 0)]   // no '_' in the last two: "A", index 0
    [TestCase("..x_D.nif", "D", 2)]                                                // Tokenize skips the leading dots
    [TestCase(".nif", "A", 0)]
    [TestCase("", "", 0)]
    [TestCase("_", "", 0)]                                                         // Mid(-1) clamps to 0: "_" trimmed is ""
    public void VariantIsTheLetterAfterAnUnderscoreInTheLastTwoCharactersOfTheFirstToken(string name, string letter, int index)
    {
        Assert.That(CapModelVariant.Variant(name, out int at), Is.EqualTo(letter));
        Assert.That(at, Is.EqualTo(index));
    }

    [Test]
    public void SwapPutsTheSuffixAtTheVariantIndexThroughTheCapHairMap()
    {
        Assert.That(CapModelVariant.Swap("urn:00200007_F_JujuWave_P_A", "C"), Is.EqualTo("urn:00200007_F_JujuWave_P_C"));
        Assert.That(CapModelVariant.Swap("urn:00200007_F_JujuWave_P_A", "C", CapModelVariant.CapHair("X,Y")), Is.EqualTo("urn:00200007_F_JujuWave_P_Y"));
        Assert.That(CapModelVariant.Swap("urn:00200007_F_JujuWave_P_A", "CD"), Is.EqualTo(""), "a suffix longer than one character");
        Assert.That(CapModelVariant.Swap("", "C"), Is.EqualTo(""));
        // a name with no variant: index 0, the first character is replaced (as FUN_141421ab0 does)
        Assert.That(CapModelVariant.Swap("hair", "C"), Is.EqualTo("Cair"));
        Assert.That(CapModelVariant.CapHair("X,,Y"), Is.EqualTo(new Dictionary<string, string> { ["B"] = "X", ["C"] = "Y" }));
        Assert.That(CapModelVariant.CapHair(null), Is.Empty);
    }

    [Test]
    public void TheHairTakesTheCapsLetterOnlyWhenThatModelIsPacked()
    {
        const string hair = "urn:00200007_F_JujuWave_P_A";
        var packed = new HashSet<string> { "urn:00200007_F_JujuWave_P_C" };
        Assert.That(CapModelVariant.Hair(hair, "a/11300018_C_ProbationMage_C.nif", null, packed.Contains), Is.EqualTo("urn:00200007_F_JujuWave_P_C"));
        Assert.That(CapModelVariant.Hair(hair, "a/11300004_C_SilverCrown_F.nif", null, packed.Contains), Is.EqualTo(hair), "no _F model");
        Assert.That(CapModelVariant.Hair(hair, null, null, packed.Contains), Is.EqualTo(hair), "no cap: A, its own");
        Assert.That(CapModelVariant.Hair(hair, "a/cap.nif", null, packed.Contains), Is.EqualTo(hair), "a cap with no letter: A");
        Assert.That(CapModelVariant.Hair("urn:x_C", null, null, _ => true), Is.EqualTo("urn:x_A"), "a _C hair without a cap wears its _A model");
    }

    [Test]
    public void TheFoldedModelIsTheNameWithD()
    {
        Assert.That(CapModelVariant.Folded("Data/Resource/Model/Item/0/05/00500001_F_BodyEar.nif", true),
            Is.EqualTo("Data/Resource/Model/Item/0/05/00500001_F_BodyEar_D.nif"));
        Assert.That(CapModelVariant.Folded("a.b/ear.nif", false), Is.EqualTo("a.b/ear.nif"));
        Assert.That(CapModelVariant.CapFoldsEars(new[] { "a/cap_D.nif" }, false), Is.True);
        Assert.That(CapModelVariant.CapFoldsEars(new[] { "a/cap_d.nif" }, false), Is.False, "the client's strstr is case-sensitive");
        Assert.That(CapModelVariant.CapFoldsEars(new[] { "a/cap_C.nif", null }, true), Is.True, "an earfold model");
        Assert.That(CapModelVariant.FoldedOn("a/ear.nif", true, _ => false), Is.EqualTo("a/ear.nif"), "no _D file: kept");
        Assert.That(CapModelVariant.FoldedOn("a/ear.nif", false, _ => true), Is.EqualTo("a/ear.nif"));
        Assert.That(CapModelVariant.FoldedOn("a/ear.nif", true, _ => true), Is.EqualTo("a/ear_D.nif"));
    }

    static bool ForGender(XElement a, int gender) =>
        (string)a.Attribute("gender") is not { } g || ItemData.Atoi(g) is var v && (v == 2 || v == gender);

    /// <summary>
    /// Every hair item model, for both genders, under no cap and under one cap of each variant letter the caps have: the model it
    /// wears is packed, carries the cap's letter when it is not the hair's own, and the probation mage hat (a _C cap) gives the
    /// short _c hair to some hairs. The counts per letter are printed for the report.
    /// </summary>
    [Test]
    [GameData]
    public void EveryHairUnderEveryCapLetterWearsAPackedModel()
    {
        var packs = new PackSet(DataSets.Dir());
        var files = new ItemFiles(packs);
        var caps = files.Models(113).ToList();
        var hairs = files.Models(102).ToList();
        Assert.That(caps, Is.Not.Empty);
        Assert.That(hairs, Is.Not.Empty);
        var byLetter = new SortedDictionary<string, XElement>(StringComparer.Ordinal);
        var capLetters = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var cap in caps)
        {
            string first = CapModelVariant.WornAssets(cap, a => ForGender(a, 1)).Select(a => (string)a.Attribute("name")).FirstOrDefault()
                ?? CapModelVariant.WornAssets(cap, a => ForGender(a, 0)).Select(a => (string)a.Attribute("name")).FirstOrDefault();
            if (first == null) continue;
            string letter = CapModelVariant.Variant(first, out _);
            capLetters[letter] = capLetters.GetValueOrDefault(letter) + 1;
            byLetter.TryAdd(letter, cap);
        }
        var exists = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Exists(string n) => exists.TryGetValue(n, out bool e) ? e : exists[n] = CapModelVariant.Exists(packs, n);
        var swapped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var bad = new List<string>();
        int worn = 0;
        foreach (var hair in hairs)
            for (int gender = 0; gender < 2; gender++)
            {
                int g = gender;
                Func<XElement, bool> forGender = a => ForGender(a, g);
                string own = CapModelVariant.WornAssets(hair, forGender).Select(a => (string)a.Attribute("name")).FirstOrDefault();
                if (own == null) continue;
                foreach (var (letter, cap) in byLetter.Prepend(new KeyValuePair<string, XElement>("-", null)))
                {
                    string name = CapModelVariant.HairOn(hair, cap, forGender, Exists);
                    worn++;
                    if (name != own)
                    {
                        string want = cap == null ? "A" : letter;
                        if (!Exists(name) || CapModelVariant.Variant(name, out _) != want) bad.Add($"{hair.Attribute("id")} g{g} {letter}: {name}");
                        swapped[letter] = swapped.GetValueOrDefault(letter) + 1;
                    }
                }
            }
        TestContext.Progress.WriteLine($"{DataSets.Name}: {caps.Count} caps by letter {string.Join(" ", capLetters.Select(p => $"{p.Key}:{p.Value}"))}; "
            + $"{hairs.Count} hairs, {worn} hair x cap x gender looks, swapped {string.Join(" ", swapped.Select(p => $"{p.Key}:{p.Value}"))}");
        Assert.That(bad, Is.Empty);
        Assert.That(capLetters.Keys, Does.Contain("C").And.Contain("D"));
        Assert.That(swapped.GetValueOrDefault("C"), Is.GreaterThan(0), "a _C cap gives some hair its _c model");
        Assert.That(swapped.GetValueOrDefault("D"), Is.GreaterThan(0), "a _D cap gives some hair its _d model");
        // the probation mage hat: a _C cap
        var mage = files.Model(11300018);
        if (mage != null)
            Assert.That(CapModelVariant.Variant(CapModelVariant.WornAssets(mage, a => ForGender(a, 1)).Select(a => (string)a.Attribute("name")).First(), out _),
                Is.EqualTo("C"));
    }

    /// <summary>
    /// Every cap's ear fold with the ear item 10500001 worn (FUN_1411eacf0): a folding cap gives the ear its packed _D model for
    /// both genders; the faces have no _D model, so a fold keeps every face's own. The counts are printed for the report.
    /// </summary>
    [Test]
    [GameData]
    public void EveryFoldingCapGivesTheEarItsDModel()
    {
        var packs = new PackSet(DataSets.Dir());
        var files = new ItemFiles(packs);
        var ear = files.Model(10500001);
        Assert.That(ear, Is.Not.Null);
        int folding = 0, caps = 0;
        var bad = new List<string>();
        foreach (var cap in files.Models(113))
        {
            caps++;
            bool any = false;
            for (int g = 0; g < 2; g++)
            {
                int gender = g;
                Func<XElement, bool> forGender = a => ForGender(a, gender);
                if (!CapModelVariant.EarsFold(null, cap, true, forGender)) continue;
                any = true;
                string own = CapModelVariant.WornAssets(ear, forGender).Select(a => (string)a.Attribute("name")).First();
                string name = CapModelVariant.FoldedOn(own, true, n => CapModelVariant.Exists(packs, n));
                if (name == own || !CapModelVariant.Exists(packs, name)) bad.Add($"{cap.Attribute("id")} g{g}: {name}");
            }
            if (any) folding++;
        }
        int facesFolded = 0, faces = 0;
        foreach (var face in files.Models(103))
            foreach (var a in CapModelVariant.WornAssets(face, a => ForGender(a, 1)).Take(1))
            {
                faces++;
                string own = (string)a.Attribute("name");
                if (CapModelVariant.FoldedOn(own, true, n => CapModelVariant.Exists(packs, n)) != own) facesFolded++;
            }
        TestContext.Progress.WriteLine($"{DataSets.Name}: {folding} of {caps} caps fold the ears; {facesFolded} of {faces} faces have a _D model");
        Assert.That(bad, Is.Empty);
        Assert.That(folding, Is.GreaterThan(0));
        // a face with a _D model is rebuilt by Reapply under an ear-folding cap while its face item stays the same, so
        // PlayerLook.Dress / RemoteLayer.Redress make no new face and the new FA mesh draws its own default texture until
        // the next frame change; a data set with such a face needs the face layer shown again after that FA rebuild
        Assert.That(facesFolded, Is.Zero, "a face has a _D model: show the face layer again after the folded FA rebuild");
    }
}
