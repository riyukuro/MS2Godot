using NUnit.Framework;
using Ms2.Formats.Options;

namespace Ms2.Formats.Tests;

/// <summary>Which phones start with less (<see cref="PhoneDevice"/>), and with what (<see cref="PhonePreset"/>).</summary>
[TestFixture]
public class PhoneDeviceTests
{
    const long GB = 1L << 30, MB = 1L << 20;

    [TestCase("Adreno (TM) 505", true)]
    [TestCase("Adreno (TM) 540", true)]
    [TestCase("Adreno (TM) 610", true)]
    [TestCase("Adreno (TM) 619", true)]
    [TestCase("Adreno (TM) 619L", true)]
    [TestCase("Adreno (TM) 620", false)]
    [TestCase("Adreno (TM) 660", false)]
    [TestCase("Adreno (TM) 740", false)]
    [TestCase("Mali-T830", true)]
    [TestCase("Mali-G31", true)]
    [TestCase("Mali-G52 MC2", true)]
    [TestCase("Mali-G57", true)]
    [TestCase("Mali-G72", true)]
    [TestCase("Mali-G76", false)]
    [TestCase("Mali-G68 MC4", false)]
    [TestCase("Mali-G310", false)]
    [TestCase("Mali-G710", false)]
    [TestCase("Mali-G715-Immortalis MC11", false)]
    [TestCase("PowerVR Rogue GE8320", false)]
    [TestCase("Samsung Xclipse 920", false)]
    [TestCase("Adreno", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void TheLowestChips(string chip, bool slow) => Assert.That(new PhoneDevice(0, chip).SlowChip, Is.EqualTo(slow));

    [TestCase(0, null)]
    [TestCase(2800 * MB, "reduced")]
    [TestCase(3700 * MB, "reduced")]
    [TestCase(4 * GB, "reduced")]
    [TestCase(5500 * MB, null)]
    [TestCase(12 * GB, null)]
    public void LittleMemoryStartsWithReducedTextures(long memory, string text) =>
        Assert.That(PhonePreset.TextOf(TextureDetailOptions.Key, 1080, new PhoneDevice(memory, "Mali-G52")), Is.EqualTo(text));

    [TestCase(720)]
    [TestCase(1080)]
    public void ASlowChipDrawsAFurtherStepSmaller(int shortSide)
    {
        static float Scale(string text) { float s = FsrScaling.Parse(text, out bool known); Assert.That(known, Is.True); return s; }
        float usual = Scale(PhonePreset.TextOf("fsr", shortSide)), slow = Scale(PhonePreset.TextOf("fsr", shortSide, new PhoneDevice(0, "Adreno (TM) 610")));
        Assert.That(slow, Is.LessThan(usual));
        Assert.That(shortSide * slow, Is.InRange(470, 640));
        Assert.That(PhonePreset.TextOf("fsr", shortSide, new PhoneDevice(3 * GB, "Adreno (TM) 660")), Is.EqualTo(PhonePreset.TextOf("fsr", shortSide)), "memory does not change it");
    }

    /// <summary>Ultra breaks thin lines into dots: only the player chooses it, whatever the screen and the chip.</summary>
    [Test]
    public void NoPhoneStartsWithTheLowestResolution()
    {
        foreach (string chip in new[] { null, "Adreno (TM) 505", "Mali-G52 MC2", "Adreno (TM) 740" })
            for (int side = 480; side <= 2400; side += 40)
                if (PhonePreset.TextOf("fsr", side, new PhoneDevice(2 * GB, chip)) is { } text)
                    Assert.That(FsrScaling.Parse(text, out _), Is.GreaterThanOrEqualTo(FsrScaling.Performance), $"{chip} {side}");
        Assert.That(PhonePreset.TextOf("fsr", 1440, new PhoneDevice(0, "Adreno (TM) 610")), Is.EqualTo("performance"));
    }
}
