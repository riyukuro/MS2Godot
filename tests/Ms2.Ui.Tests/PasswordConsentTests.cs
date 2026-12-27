using Ms2.Net;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The question before a password goes to a server in a game packet that took it over https before.</summary>
[NonParallelizable] // WebLoginMemory is process wide
public class PasswordConsentTests
{
    [SetUp] public void SetUp() => WebLoginMemory.Reset();
    [TearDown] public void TearDown() => WebLoginMemory.Reset();

    /// <summary>A server without the web login: a connection that holds the password ends with that.</summary>
    static (PasswordConsent Consent, List<bool> Sent, Func<bool, Task<int>> Send, Func<int> Asked) Server(bool yes)
    {
        int asked = 0;
        var sent = new List<bool>();
        return (new PasswordConsent(() => { asked++; return Task.FromResult(yes); }), sent,
            hold => { sent.Add(hold); return hold ? Task.FromException<int>(new PasswordHeldException()) : Task.FromResult(7); }, () => asked);
    }

    [Test]
    public async Task AYesCountsForThisLoginOnly()
    {
        var s = Server(true);
        Assert.That(await s.Consent.Run(true, s.Send), Is.EqualTo(7));
        Assert.That(await s.Consent.Run(true, s.Send), Is.EqualTo(7), "the login's second connection");
        Assert.That((s.Asked(), string.Join(",", s.Sent)), Is.EqualTo((1, "True,False,False")));
        var next = Server(true);
        await next.Consent.Run(true, next.Send);
        Assert.That(next.Asked(), Is.EqualTo(1), "the next login asks again");
    }

    [Test]
    public void ANoSendsNothingAndIsAskedAgain()
    {
        var s = Server(false);
        for (int i = 0; i < 2; i++) Assert.ThrowsAsync<PasswordHeldException>(() => s.Consent.Run(true, s.Send));
        Assert.That((s.Asked(), s.Sent.Contains(false)), Is.EqualTo((2, false)));
    }

    [Test]
    public async Task AServerThatNeverHadItIsNoQuestion()
    {
        var s = Server(false);
        Assert.That(await s.Consent.Run(false, s.Send), Is.EqualTo(7));
        Assert.That(s.Asked(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Consent.Run<int>(true, _ => throw new InvalidOperationException()), "another failure is the caller's");
        Assert.That(s.Asked(), Is.Zero);
    }

    [Test]
    public void TheListOnTheDiskIsAskedAndLearns()
    {
        var kept = new List<string>();
        WebLoginMemory.Kept = (host, port) => kept.Contains(host + port);
        WebLoginMemory.Keep = (host, port) => kept.Add(host + port);
        Assert.That(WebLoginMemory.Has("a", 1), Is.False);
        WebLoginMemory.Learn("a", 1);
        WebLoginMemory.Learn("a", 1);
        WebLoginMemory.Learn("b", 1, keep: false);
        Assert.That((kept.Count, WebLoginMemory.Has("A", 1), WebLoginMemory.Has("b", 1), WebLoginMemory.Has("a", 2)), Is.EqualTo((1, true, true, false)));
        kept.Clear();
        Assert.That(WebLoginMemory.Has("a", 1), Is.True, "the run knows it too");
        WebLoginMemory.Forget("A", 1);
        Assert.That(WebLoginMemory.Has("a", 1), Is.False);
    }
}
