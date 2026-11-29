using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class GraphicOptionMultisampleTests
{
    /// <summary>GetMultisampleValue: index 0/1/2 = off, FBMODE_MULTISAMPLES_2, FBMODE_MULTISAMPLES_4; anything else off.</summary>
    [Test]
    public void IndexGivesFramebufferMode()
    {
        Assert.That(GraphicOptionTable.GetMultisampleValue(0), Is.EqualTo(0));
        Assert.That(GraphicOptionTable.GetMultisampleValue(1), Is.EqualTo(0x10000));
        Assert.That(GraphicOptionTable.GetMultisampleValue(2), Is.EqualTo(0x30000));
        Assert.That(GraphicOptionTable.GetMultisampleValue(3), Is.EqualTo(0));
        Assert.That(GraphicOptionTable.GetMultisampleValue(-1), Is.EqualTo(0));
    }

    /// <summary>The framebuffer mode's samples per pixel: off 1, 0x10000 2, 0x30000 4, the quality bits ignored.</summary>
    [Test]
    public void FramebufferModeGivesSampleCount()
    {
        Assert.That(GraphicOptionTable.MultisampleCount(0), Is.EqualTo(1));
        Assert.That(GraphicOptionTable.MultisampleCount(0x10000), Is.EqualTo(2));
        Assert.That(GraphicOptionTable.MultisampleCount(0x30000), Is.EqualTo(4));
        Assert.That(GraphicOptionTable.MultisampleCount(0x30001), Is.EqualTo(4));
        Assert.That(GraphicOptionTable.MultisampleCount(unchecked((int)0x80010000)), Is.EqualTo(2));
    }
}
