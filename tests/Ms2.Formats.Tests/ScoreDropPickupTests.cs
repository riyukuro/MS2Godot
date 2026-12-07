using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public sealed class ScoreDropPickupTests
{
    [Test]
    public void GuideCountsEnforcesMusicScoreValidityChecks()
    {
        // Empty custom score with 0 remainUses and valid state 0 passes (item.cpp:1726)
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: true, hasMusic: true, emptyCustomScore: true, remainUses: 0, musicState: 0), Is.True);

        // Non-empty score with 0 remainUses fails (item.cpp:1726)
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: true, hasMusic: true, emptyCustomScore: false, remainUses: 0, musicState: 0), Is.False);
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: false, hasMusic: false, emptyCustomScore: false, remainUses: 0, musicState: 0), Is.False);

        // Custom score missing music block or with state > 1 fails (item.cpp:1731-1734)
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: true, hasMusic: false, emptyCustomScore: false, remainUses: 5, musicState: 0), Is.False);
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: true, hasMusic: true, emptyCustomScore: false, remainUses: 5, musicState: 2), Is.False);

        // Valid written custom score with uses and state 1 passes
        Assert.That(DropPickup.GuideCounts(0, 1000, false, false, isScoreItem: true, customNote: true, hasMusic: true, emptyCustomScore: false, remainUses: 3, musicState: 1), Is.True);
    }
}
