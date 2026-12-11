using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The fall states' name rule (StateFall::vfunc_4 @0x1417c6ef0, statefall.cpp:93-130; StateFallDamage::vfunc_4
/// @0x1417c7c90, statefalldamage.cpp:51-70; CAnimationManager::PlayAnimation, animationmanager.cpp:238-293): the set name +
/// the action's name is asked first, then the actor's prefix goes on it.</summary>
public class FallSetNameTests
{
    static Func<string, bool> Has(params string[] names) => new HashSet<string>(names, StringComparer.Ordinal).Contains;

    // the sequence the body plays: the asked name, then the weapon prefix on it
    static string Played(string name, string weaponPrefix, string setName, Func<string, bool> has) =>
        SequenceResolve.Resolve(SequenceResolve.Asked(name, setName, has), weaponPrefix, has);

    [Test]
    public void TheSetNameAndTheNameComeBeforeTheWeaponPrefix()
    {
        var has = Has("Fall_A", "Sword_Fall_A", "Fancy_Fall_A", "Sword_Fancy_Fall_A");
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", has), Is.EqualTo("Sword_Fancy_Fall_A"), "weapon prefix + set + name");
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", Has("Fall_A", "Sword_Fall_A", "Fancy_Fall_A")), Is.EqualTo("Fancy_Fall_A"),
            "the set's name wins over the weapon prefix's bare name");
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", Has("Fall_A", "Sword_Fall_A")), Is.EqualTo("Sword_Fall_A"), "no set sequence: the weapon prefix");
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", Has("Fall_A")), Is.EqualTo("Fall_A"));
        // the state asks for the set's name once the actor has it; the bare name is the action table's own gate (ActionAnims.Has)
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", Has("Fancy_Fall_A")), Is.EqualTo("Fancy_Fall_A"));
        Assert.That(Played("Fall_A", "Sword_", "Fancy_", Has("Sword_Fall_A")), Is.Null, "the asked name is missing and the bare one too");
    }

    [Test]
    public void WithoutAWeaponTheSetNameIsThePrefixToo()
    {
        // the weapons not held: PC::vfunc_60 returns the set name, so the prefix is the set name and the result is the same
        var has = Has("Fall_A", "Fancy_Fall_A");
        Assert.That(Played("Fall_A", "Fancy_", "Fancy_", has), Is.EqualTo("Fancy_Fall_A"));
        Assert.That(Played("Fall_A", "Fancy_", "Fancy_", Has("Fall_A")), Is.EqualTo("Fall_A"));
    }

    [Test]
    public void NoSetNameAsksTheBareName()
    {
        Assert.That(SequenceResolve.Asked("Fall_A", "", Has("Fall_A", "Fall_A")), Is.EqualTo("Fall_A"));
        Assert.That(SequenceResolve.Asked("Fall_A", null, Has("Fall_A")), Is.EqualTo("Fall_A"));
    }
}

/// <summary>The fall names on the data's sets (needs MS2_DATA / MS2_GMS2_DATA): every set with an animation prefix, on both
/// bodies, plays a sequence for JUMP_FALL and FALL_DAMAGE, and the set's own sequence when the body has it.</summary>
[DataFixture]
public class FallSetNameDataTests
{
    static string ActionName(PackSet packs, string type)
    {
        var x = PackXml.Parse(packs.Read("Xml", "table/pcactiondata.xml"));
        var group = x.Root?.Elements("group").First(g => (string)g.Attribute("groupID") == "0");
        var v = group.Elements("v").First(e => (string)e.Attribute("type") == type);
        return ((string)v.Attribute("names")).Split(',')[0].Trim();
    }

    [Test, GameData]
    public void EverySetPrefixResolvesTheFallSequences()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var sets = GameTables.Shared(packs, "en").SetItems;
        var prefixes = sets.All.SelectMany(s => s.Parts.Values.Select(p => p.AnimationPrefix)).Where(p => p.Length > 0).Distinct().ToList();
        Assert.That(prefixes, Is.Not.Empty);
        var bad = new List<string>();
        int own = 0;
        foreach (var type in new[] { "JUMP_FALL", "FALL_DAMAGE" })
        {
            string name = ActionName(packs, type);
            foreach (var body in new[] { "male", "female" })
            {
                bool Has(string n) => BodySequences.Exists(packs, body, n);
                if (!Has(name)) { bad.Add($"{body}/{name}"); continue; }
                foreach (var prefix in prefixes)
                {
                    string played = SequenceResolve.Resolve(SequenceResolve.Asked(name, prefix, Has), prefix, Has);
                    if (played == null) bad.Add($"{body}/{prefix}{name}");
                    else if (Has(prefix + name) != played.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) bad.Add($"{body}/{prefix}{name} asked wrongly");
                    else if (Has(prefix + name)) own++;
                }
            }
        }
        TestContext.Out.WriteLine($"{prefixes.Count} prefixes, {own} own fall sequences over both bodies and both actions");
        Assert.That(bad, Is.Empty);
    }
}
