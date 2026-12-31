using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The id of a key with Ctrl, Shift or Alt held.</summary>
public sealed class KeyComboTests
{
    [Test]
    public void EveryKeyboardKeyWithEveryModifierHasItsOwnIdPastTheSingleKeys()
    {
        var seen = new HashSet<int>();
        for (int bits = 1; bits < 8; bits++)
            for (int key = 1; key < 0x91; key++)
            {
                int id = KeyCombo.Of((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, key);
                if (WheelKeys.IsModifierKey(key)) { Assert.That(id, Is.Zero); continue; }
                Assert.That(id, Is.InRange(0x101, 0x7ff));
                Assert.That(seen.Add(id), Is.True);
                Assert.That((KeyCombo.IsCombo(id), KeyCombo.KeyOf(id)), Is.EqualTo((true, key)));
            }
        for (int id = -1; id < 0x1000; id++) Assert.That(KeyCombo.IsCombo(id), Is.EqualTo(seen.Contains(id)), id.ToString());
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(0x91)]   // the first pad key
    [TestCase(0x1d)]   // Ctrl itself
    public void NotAKeyThatCanBeCombined(int key) => Assert.That(KeyCombo.Of(true, false, false, key), Is.Zero);

    [Test]
    public void WithoutAModifierThereIsNoCombination() => Assert.That(KeyCombo.Of(false, false, false, 0x2c), Is.Zero);

    [TestCase(true, false, false, "Ctrl+Z")]
    [TestCase(true, true, false, "Ctrl+Shift+Z")]
    [TestCase(false, true, true, "Shift+Alt+Z")]
    public void TheNameSaysTheModifiersFirst(bool ctrl, bool shift, bool alt, string name) =>
        Assert.That(KeyCombo.Name(KeyCombo.Of(ctrl, shift, alt, 0x2c), "Z"), Is.EqualTo(name));

    /// <summary>The German key names call the place of Z "Y"; Ctrl+Z is still the key that keyboard prints Z on.</summary>
    [TestCase(0x2c, "Y", "Ctrl+Z")]
    [TestCase(0x15, "Z", "Ctrl+Y")]
    [TestCase(0x10, "A", "Ctrl+Q")]
    [TestCase(0x26, "l", "Ctrl+L")]
    [TestCase(0x32, ",", "Ctrl+M")]
    [TestCase(0x1a, "Ü", "Ctrl+Ü")]        // no letter by its place: the key's own name
    [TestCase(0x3b, "F1", "Ctrl+F1")]
    public void ALetterIsNamedAsItIsPressedWhateverTheKeyIsCalled(int key, string keyName, string name) =>
        Assert.That(KeyCombo.Name(KeyCombo.Of(true, false, false, key), keyName), Is.EqualTo(name));
}
