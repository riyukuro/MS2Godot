using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Only a connection to an extended server gives the guild list its order by the last time in the game.</summary>
public class GuildLastSeenOrderTests
{
    static ExtendedFeatures Server(bool? extended) => new() { Connected = () => extended, LoggedIn = () => extended == true, Data = _ => true };

    [TestCase(true, true)]
    [TestCase(false, false)]
    [TestCase(null, false)]
    public void TheControllerOffersItOnlyOnAnExtendedServer(bool? extended, bool offered)
    {
        var book = GuildWindowTests.Guild(true);
        var c = GuildWindowTests.ControllerOf(book, new());
        Assert.That(c.Features.HasFlag(GuildFeatures.Seen), Is.False, "nothing attached");
        GuildLastSeenOrder.Attach(c, Server(extended));
        Assert.That(c.Features.HasFlag(GuildFeatures.Seen), Is.EqualTo(offered));
    }

    [Test]
    public void ItFollowsTheConnectionWhenItChanges()
    {
        bool? now = true;
        var c = GuildWindowTests.ControllerOf(GuildWindowTests.Guild(true), new());
        GuildLastSeenOrder.Attach(c, new() { Connected = () => now, Data = _ => true });
        Assert.That(c.Features.HasFlag(GuildFeatures.Seen), Is.True);
        now = false;
        Assert.That(c.Features.HasFlag(GuildFeatures.Seen), Is.False);
    }
}
