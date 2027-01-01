using Ms2.Audio;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

public class OddGroundEffectTests
{
    /// <summary>A share that is no number counts as 0, as in the original; a server's data pack can hold any text there.</summary>
    [TestCase("x"), TestCase(""), TestCase("99999999999999")]
    public void A_ground_with_an_odd_share(string odd)
    {
        var table = new GroundEffectTable(_ => $"<ms2><action type='walk'><effects><effect filePath='a.xml' percent='{odd}'/><effect filePath='b.xml' percent='100'/></effects></action></ms2>");
        Assert.That(() => table.PickFiles("grass", "walk", new Random(1)), Throws.Nothing);
    }
}
