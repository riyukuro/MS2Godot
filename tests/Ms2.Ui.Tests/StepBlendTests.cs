using System.Numerics;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class StepBlendTests
{
    static readonly Quaternion Quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);

    [Test]
    public void Drawn_moves_evenly_between_two_steps()
    {
        var b = new StepBlend(10, Vector3.Zero, Quaternion.Identity);
        Assert.That(b.Moving, Is.False);
        Assert.That(b.Read(11, new Vector3(16, 0, 8), Quarter), Is.EqualTo(1));
        Assert.That(b.Moving, Is.True);
        float last = -4f;
        for (int k = 0; k <= 4; k++)
        {
            Assert.That(k == 0 ? 0 : b.Read(11, new Vector3(16, 0, 8), Quarter), Is.EqualTo(0));
            var p = b.Position(k / 4.0);
            Assert.That(p.X - last, Is.EqualTo(4f).Within(1e-3f));
            Assert.That(p.Z, Is.EqualTo(p.X / 2).Within(1e-3f));
            last = p.X;
        }
        var half = Vector3.Transform(Vector3.UnitX, b.Turn(0.5));
        Assert.That(half.Y, Is.EqualTo(half.X).Within(1e-3f));
    }

    [Test]
    public void Drawn_ends_where_the_body_is()
    {
        var b = new StepBlend(0, Vector3.Zero, Quaternion.Identity);
        b.Read(1, new Vector3(5, 6, 7), Quarter);
        b.Read(2, new Vector3(5, 6, 7), Quarter);
        Assert.That(b.Moving, Is.False);
        Assert.That(b.Position(0.3), Is.EqualTo(new Vector3(5, 6, 7)));
        Assert.That(b.Turn(0.3), Is.EqualTo(Quarter));
    }

    [Test]
    public void Several_steps_in_a_frame_draw_only_the_last_one()
    {
        var b = new StepBlend(0, Vector3.Zero, Quaternion.Identity);
        Assert.That(b.Read(4, new Vector3(40, 0, 0), Quaternion.Identity), Is.EqualTo(4));
        Assert.That(b.Position(0).X, Is.EqualTo(30f).Within(1e-3f));
        Assert.That(b.Position(0.5).X, Is.EqualTo(35f).Within(1e-3f));
        Assert.That(b.Position(1).X, Is.EqualTo(40f).Within(1e-3f));
        Assert.That(b.Position(1.5).X, Is.EqualTo(40f).Within(1e-3f));     // never past the body
    }
}
