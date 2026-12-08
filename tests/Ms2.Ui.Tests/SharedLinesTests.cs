using System.Collections.Generic;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2Godot.Tests;

public class SharedLinesTests
{
    sealed class Line { public int Start; public float Dx; }

    static SharedLines<string, Line> Make() => new(l => new Line { Start = l.Start, Dx = l.Dx });

    [Test]
    public void TakeGivesCopiesSoAFieldMovingItsLinesLeavesTheKeptOnes()
    {
        var s = Make();
        var mine = new List<Line> { new() { Start = 0 }, new() { Start = 5 } };
        s.Keep("a", mine, hung: true);
        mine[0].Start = 99;                       // the keeping field moves its own line
        var t1 = s.Take("a")!.Value;
        Assert.That(t1.Hung, Is.True);
        Assert.That(t1.Lines.ConvertAll(l => l.Start), Is.EqualTo(new[] { 0, 5 }));
        t1.Lines[1].Dx = 3;                       // the taking field aligns its own line
        var t2 = s.Take("a")!.Value;
        Assert.That(t2.Lines[1].Dx, Is.EqualTo(0));
        Assert.That(t2.Lines[0], Is.Not.SameAs(t1.Lines[0]));
        Assert.That(s.Take("b"), Is.Null);
    }

    [Test]
    public void AFullGenerationDropsTheOlderOneAndATakenTextMovesToTheNewer()
    {
        var s = Make();
        var one = new List<Line> { new() };
        for (int i = 0; i < SharedLines<string, Line>.Capacity; i++) s.Keep("t" + i, one, false);
        s.Keep("x", one, false);                  // the first generation is full: it becomes the older one
        Assert.That(s.Take("t0"), Is.Not.Null);             // found in the older one: moves to the newer
        for (int i = 0; i < SharedLines<string, Line>.Capacity; i++) s.Keep("u" + i, one, false);
        Assert.That(s.Take("u5"), Is.Not.Null);
        Assert.That(s.Take("t1"), Is.Null);                // dropped with its generation
        Assert.That(s.Count <= 2 * SharedLines<string, Line>.Capacity, Is.True);
    }
}
