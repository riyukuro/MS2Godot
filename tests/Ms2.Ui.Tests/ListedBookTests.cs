using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public class ListedBookTests
{
    static SkillBook Book(params (int Id, int Level)[] skills) =>
        new() { Skills = skills.Select(s => new BookSkill(s.Id, s.Level, false, s.Level > 0, false)).ToList() };

    [Test]
    public void ABookIsMadeReadyOnceForAFieldABodyAndAWeapon()
    {
        object field = new(), body = new();
        var listed = new ListedBook();
        Assert.That(listed.Same(Book((1, 1), (2, 0), (3, 2)), field, body, "1H_"), Is.False, "the first");
        Assert.That(listed.Same(Book((1, 1), (2, 0), (3, 2)), field, body, "1H_"), Is.True, "the same again");
        Assert.That(listed.Same(Book((1, 1), (3, 2), (4, 0)), field, body, "1H_"), Is.True, "another skill can be learned now, none is");
        Assert.That(listed.Same(Book((1, 1), (3, 3)), field, body, "1H_"), Is.False, "a skill a level up");
        Assert.That(listed.Same(Book((1, 1), (3, 3), (4, 1)), field, body, "1H_"), Is.False, "a skill learned");
        Assert.That(listed.Same(Book((1, 1), (3, 3)), field, body, "1H_"), Is.False, "a skill reset");
        Assert.That(listed.Same(Book((1, 1), (3, 3)), field, new object(), "1H_"), Is.False, "another body");
        Assert.That(listed.Same(Book((1, 1), (3, 3)), new object(), body, "1H_"), Is.False, "another field");
        Assert.That(listed.Same(null, field, body, "1H_"), Is.False, "no book yet");
        Assert.That(listed.Same(null, field, body, "2H_"), Is.False, "another weapon");
        Assert.That(listed.Same(null, field, body, "2H_"), Is.True);
        listed.Forget();
        Assert.That(listed.Same(null, field, body, "2H_"), Is.False, "forgotten");
        Assert.That(listed.Same(null, null), Is.False, "without a field nothing is ready");
        Assert.That(listed.Same(null, null), Is.False);
    }

    [Test]
    public void ALevelUpsBookAllocatesNothing()
    {
        object field = new();
        var listed = new ListedBook();
        SkillBook a = Book([.. Enumerable.Range(1, 55).Select(i => (i, i % 3))]), b = Book([.. Enumerable.Range(1, 55).Select(i => (i, i % 3))]);
        listed.Same(a, field);
        Assert.That(Alloc.Least(() => listed.Same(b, field)), Is.Zero);
    }
}
