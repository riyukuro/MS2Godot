using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The Mushking skin window avatar's state after a row pick (AvatarPC's tail, ShowRidee and glide order).</summary>
public class AvatarSkinPreviewTests
{
    [Test]
    public void ANonRideItemOrTheSameMountChangesNothingAndANewMountEndsTheGlide()
    {
        var p = new AvatarSkinPreview();
        Assert.That(p.Ride(50000001, false, 7), Is.False, "not a ride item");
        Assert.That(p.Ride(0, true, 7), Is.False);
        Assert.That(p.Riding, Is.False);
        Assert.That(p.Glide(new GlideData { Id = 3 }), Is.True);
        Assert.That(p.Ride(50000001, true, 7), Is.True);
        Assert.That((p.RideItem, p.RideId, p.Gliding), Is.EqualTo((50000001, 7, (GlideData)null)));
        Assert.That(p.Ride(50000001, true, 7), Is.False, "the same mount item again");
        Assert.That(p.Ride(50000002, true, 8), Is.True, "another mount item re-points the mount");
        Assert.That((p.RideItem, p.RideId), Is.EqualTo((50000002, 8)));
    }

    [Test]
    public void WhileRidingTheMountTakesTheGlideAndTheIdle()
    {
        var p = new AvatarSkinPreview();
        p.Ride(50000001, true, 7);
        Assert.That(p.Glide(new GlideData { Id = 3 }), Is.False);
        Assert.That(p.Gliding, Is.Null);
        p.Tail();
        Assert.That(p.Riding, Is.True, "nothing takes the avatar off the mount");
    }

    [Test]
    public void ATailPickEndsAGlideOnFoot()
    {
        var p = new AvatarSkinPreview();
        var row = new GlideData { Id = 3 };
        Assert.That(p.Glide(row), Is.True);
        Assert.That(p.Gliding, Is.SameAs(row));
        p.Tail();
        Assert.That(p.Gliding, Is.Null);
        Assert.That(p.Glide(null), Is.True, "no glide row: the idle");
        Assert.That(p.Gliding, Is.Null);
    }
}
