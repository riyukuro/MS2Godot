using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The sounds the item drops and picks play (<see cref="ItemDropTable.SoundIds"/>), the short list the field's sound reader
/// decodes ahead: every style's drop and pick sound, each once.
/// </summary>
[DataFixture]
public class ItemDropSoundTests
{
    [Test, GameData]
    public void TheSoundIdsAreEveryStylesDropAndPickOnce()
    {
        using var packs = new PackSet(DataSets.Dir());
        var table = new ItemDropTable(packs);
        var ids = table.SoundIds();
        // the GMS2 layout's dropitem rows name no sound (LoadGms2): its drops and picks play none and the list is empty
        bool anySound = table.Styles.Any(s => !string.IsNullOrEmpty(s.DropSoundId) || !string.IsNullOrEmpty(s.GetSoundId));
        Assert.That(ids, anySound ? Is.Not.Empty : Is.Empty);
        Assert.That(ids, Is.Unique);
        Assert.That(ids, Has.Count.LessThanOrEqualTo(64), "a short list");
        foreach (var s in table.Styles)
        {
            if (!string.IsNullOrEmpty(s.DropSoundId)) Assert.That(ids, Does.Contain(s.DropSoundId), $"style {s.TypeId} drop");
            if (!string.IsNullOrEmpty(s.GetSoundId)) Assert.That(ids, Does.Contain(s.GetSoundId), $"style {s.TypeId} pick");
        }
        TestContext.Out.WriteLine($"{ids.Count} sound ids: {string.Join(" ", ids)}");
    }
}
