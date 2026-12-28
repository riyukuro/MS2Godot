using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The scan codes of the client's key ids (<see cref="KeyboardKeys.ScanCode"/>), against the PC keyboard's own (dinput.h's DIK_ codes, an
/// extended key's with 0xe0 before it) of the keys whose id is not their code, and of a few whose is.</summary>
public class ScanCodeTests
{
    [TestCase(0x01, 0x01), TestCase(0x0f, 0x0f), TestCase(0x1d, 0x1d), TestCase(0x38, 0x38), TestCase(0x39, 0x39), TestCase(0x53, 0x53)]
    [TestCase(0x55, 0x57), TestCase(0x56, 0x58)]                                                        // F11, F12
    [TestCase(0x6a, 0xe01c), TestCase(0x6b, 0xe01d), TestCase(0x74, 0xe035), TestCase(0x75, 0xe037), TestCase(0x76, 0xe038)]    // Num Enter, RCtrl, Num /, Print, RAlt
    [TestCase(0x78, 0xe047), TestCase(0x79, 0xe048), TestCase(0x7a, 0xe049), TestCase(0x7b, 0xe04b), TestCase(0x7c, 0xe04d)]    // Home, Up, PgUp, Left, Right
    [TestCase(0x7d, 0xe04f), TestCase(0x7e, 0xe050), TestCase(0x7f, 0xe051), TestCase(0x80, 0xe052), TestCase(0x81, 0xe053)]    // End, Down, PgDn, Ins, Del
    [TestCase(0x82, 0xe05b), TestCase(0x83, 0xe05c)]                                                    // the Windows keys
    [TestCase(0, 0), TestCase(0x45, 0), TestCase(0x77, 0), TestCase(0xca, 0)]                           // no key, Num Lock, Pause, a mouse button
    public void ScanCodeOfAKeyId(int id, int code) => Assert.That(KeyboardKeys.ScanCode(id), Is.EqualTo(code));

    [Test]
    public void EveryNamedKeyHasACodeOfItsOwn()
    {
        var ids = Enumerable.Range(1, KeyboardKeys.Count - 1).Where(id => KeyboardKeys.PhysicalKeyName(id) is { } n && n != "Pause").ToArray();
        Assert.That(ids.Where(id => KeyboardKeys.ScanCode(id) == 0), Is.Empty);
        Assert.That(ids.Select(KeyboardKeys.ScanCode), Is.Unique);
    }

    [TestCase(0x52, 0x60), TestCase(0x47, 0x67), TestCase(0x51, 0x63), TestCase(0x53, 0x6e), TestCase(0x37, 0), TestCase(0x79, 0), TestCase(0x6a, 0)]
    public void NumpadKeyWithNumLock(int id, int key) => Assert.That(KeyboardKeys.WindowsNumpadKey(id), Is.EqualTo(key));
}
