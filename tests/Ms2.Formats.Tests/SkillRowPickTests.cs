using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>Which level row a cast takes (<see cref="SkillTable.Motion"/>): the highest level at or below the cast's, the first of two
/// of one level, the first row below the lowest level, and the first row with a motion where the picked one has none. The pick runs
/// for every motion of every cast of a player who comes into view: it allocates nothing.</summary>
public class SkillRowPickTests
{
    static SkillLevelRow Row(int level, int motions)
    {
        var r = new SkillLevelRow { Level = level };
        for (int i = 0; i < motions; i++) r.Motions.Add(new SkillMotion());
        return r;
    }

    static SkillTable Table(params SkillLevelRow[] rows)
    {
        var t = new SkillTable();
        t.Put(7, rows);
        return t;
    }

    [Test]
    public void The_highest_level_at_or_below_the_casts_is_taken()
    {
        SkillLevelRow one = Row(1, 1), five = Row(5, 1), again = Row(5, 2), three = Row(3, 1);
        var t = Table(one, five, again, three);
        Assert.That(t.Motion(7, 1, 0), Is.SameAs(one.Motions[0]));
        Assert.That(t.Motion(7, 4, 0), Is.SameAs(three.Motions[0]), "the rows need not be in order");
        Assert.That(t.Motion(7, 9, 0), Is.SameAs(five.Motions[0]), "the first of two rows of one level");
        Assert.That(t.Motion(7, 0, 0), Is.SameAs(one.Motions[0]), "below every level: the first row");
        Assert.That(t.Motion(7, 3, 5), Is.SameAs(three.Motions[0]), "a motion past the last is the last");
    }

    [Test]
    public void A_row_without_motions_gives_way_to_the_first_with_one()
    {
        SkillLevelRow empty = Row(4, 0), two = Row(2, 2), three = Row(3, 1);
        var t = Table(empty, two, three);
        Assert.That(t.Motion(7, 4, 1), Is.SameAs(two.Motions[1]));
        Assert.That(t.MotionCount(7, 4), Is.EqualTo(2));
        Assert.That(Table(Row(1, 0)).Motion(7, 1, 0), Is.Null);
        Assert.That(Table().MotionCount(7, 1), Is.Zero);
    }

    [Test]
    public void The_pick_allocates_nothing()
    {
        var t = Table(Row(1, 2), Row(2, 2), Row(3, 2));
        t.Motion(7, 2, 1);
        long from = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { t.MotionCount(7, 2); t.Motion(7, 2, 1); }
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - from, Is.LessThan(1000));
    }
}
