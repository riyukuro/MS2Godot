using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>A colour set by the beauty shop's picker (CItemExtraData::SetSlotRgbComponent) has alpha 0, index -1 and palette 0; it is a dye.</summary>
public class EquipColorIsDyedTests
{
    static readonly Rgba None = new(0, 0, 0, 0);

    [Test]
    public void AnAllZeroRecordIsNoDye() => Assert.That(new EquipColor(None, None, None, -1, 0).IsDyed, Is.False);

    [Test]
    public void APaletteRowWithAlphaIsADye() =>
        Assert.That(new EquipColor(new Rgba(1, 2, 3, 255), None, None, 5, 7).IsDyed, Is.True);

    [Test]
    public void APickerColourWithoutAlphaIsADye() =>
        Assert.That(new EquipColor(new Rgba(0x10, 0x20, 0x30, 0), None, None, -1, 0).IsDyed, Is.True);

    [Test]
    public void ARowWithoutAlphaKeepsTheOldGate() =>
        Assert.That(new EquipColor(new Rgba(0x10, 0x20, 0x30, 0), None, None, 5, 7).IsDyed, Is.False);
}
