using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>EntityTint: SetEntityTint skips the exact 180/255 grey, a missing MaterialColor and a model without
/// MS2MapProperties; any other colour tints.</summary>
[DataFixture]
public class EntityTintTests
{
    static FieldEntity Entity(string colour, bool mapProperties = true)
    {
        var raw = new XEntity { ModelName = "m" };
        if (colour != null) raw.Props["MaterialColor"] = colour;
        var flat = new FlatModel { Name = "m" };
        if (mapProperties) flat.Mixins.Add("MS2MapProperties");
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    [TestCase(null)]
    [TestCase("0.7058824,0.7058824,0.7058824")]
    [TestCase("0.70588237,0.70588237,0.70588237")]
    public void GreyOrMissingKeepsTheMaterial(string colour) => Assert.That(EntityTint.Of(Entity(colour)), Is.Null);

    /// <summary>SetEntityTint only tints a model that contains MS2MapProperties (0x2ea80520).</summary>
    [Test]
    public void NoMapPropertiesKeepsTheMaterial() => Assert.That(EntityTint.Of(Entity("1,0.5,0.25", mapProperties: false)), Is.Null);

    [TestCase("0.705882,0.705882,0.705882", 0.705882f, 0.705882f, 0.705882f)]
    [TestCase("1,0.5,0.25", 1f, 0.5f, 0.25f)]
    [TestCase("0.7058824,0.7058824,0.5", 0.7058824f, 0.7058824f, 0.5f)]
    public void OtherColoursTint(string colour, float r, float g, float b) =>
        Assert.That(EntityTint.Of(Entity(colour)), Is.EqualTo(((float, float, float)?)(r, g, b)));
}
