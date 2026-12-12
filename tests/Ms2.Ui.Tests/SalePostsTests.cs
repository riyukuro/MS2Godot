using System.Collections.Generic;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A field's sale posts by plot (ff8, FUN_1410cf160 / FUN_1410bbf20, cubemapinformationservice_3.cpp:4026-4032, 3189-3192)
/// and where a plot owner change plays the sale effect (FUN_1410c4240 :2544-2550, FUN_1410c44b0 :2578-2584).
/// </summary>
public class SalePostsTests
{
    static readonly FlatModel Post = new() { Name = "ugc_fi_prop_forsaleA_01_", Mixins = { "MS2SalePost", "MS2CubeProp" } };
    static readonly FlatModel Prop = new() { Name = "MS2CubeProp" };

    static FieldEntity Entity(FlatModel flat, string name, string group)
    {
        var raw = new XEntity { Id = name, ModelName = flat.Name, Name = name };
        if (group != null) raw.Props["CubeSalableGroup"] = group;
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    [Test]
    public void OnlySalePostsAreKeptByTheirGroupAndALaterOneTakesThePlace()
    {
        var a = Entity(Post, "A", "3");
        var b = Entity(Post, "B", "3");
        var c = Entity(Post, "C", null);
        var posts = new SalePosts(new List<FieldEntity> { Entity(Prop, "Cube", "4"), a, b, c });
        Assert.That(posts.Count, Is.EqualTo(2));
        Assert.That(posts.Of(3), Is.SameAs(b), "FUN_1410bbf20 assigns ff8[group]");
        Assert.That(posts.Of(0), Is.SameAs(c), "no CubeSalableGroup reads as 0");
        Assert.That(posts.Of(4), Is.Null, "not a sale post");
    }

    [Test]
    public void TheEffectPlaysOnlyWhenTheOwnerChangedAndThePlotHasAPostWithAModel()
    {
        var a = Entity(Post, "A", "3");
        a.Raw.Props["NifAsset"] = "urn:gamebryo-scenegraph:ugc_fi_prop_forsaleA_01";
        var bare = Entity(Post, "B", "4");
        var posts = new SalePosts(new List<FieldEntity> { a, bare });
        Assert.That(posts.EffectAt(3, true), Is.SameAs(a));
        Assert.That(posts.EffectAt(3, false), Is.Null, "an owned pair returns before the effect, and so does a release without an owner");
        Assert.That(posts.EffectAt(5, true), Is.Null, "no post (ff8.find fails)");
        // AttachToOwnerNode (nifeffectparam.cpp:1044-1069) takes no transform without the post's scene root: the client's
        // effect goes to the world origin, not to the plot
        Assert.That(posts.Of(4), Is.SameAs(bare));
        Assert.That(posts.EffectAt(4, true), Is.Null, "a post with an empty NifAsset has no scene root");
    }
}

/// <summary>The sale effect (<see cref="SalePosts.EffectKey"/>): the common resource row the client's m_strSaleEffect loads.</summary>
[DataFixture]
public class SalePostEffectDataTests
{
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheSaleEffectIsInTheCommonResource(string env)
    {
        string fx = GameTables.Shared(TestData.Packs(DataSets.Dir()), "en").CommonResource(SalePosts.EffectKey);
        TestContext.Out.WriteLine($"{env}: {SalePosts.EffectKey} = {fx}");
        Assert.That(fx, Is.Not.Empty);
    }
}
