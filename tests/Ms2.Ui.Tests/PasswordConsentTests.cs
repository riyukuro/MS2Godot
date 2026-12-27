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
    static (PasswordConsent Consent, List<string> Sent, Func<string, Task<int>> Send, Func<int> Asked) Server(bool yes)
    {
        int asked = 0;
        var sent = new List<string>();
        return (new PasswordConsent(_ => { asked++; return Task.FromResult(yes); }), sent,
            before => { sent.Add(before ?? "any"); return before != null ? Task.FromException<int>(new PasswordHeldException()) : Task.FromResult(7); }, () => asked);
    }

    [Test]
    public async Task AYesCountsForThisLoginOnly()
    {
        var s = Server(true);
        Assert.That(await s.Consent.Run("", s.Send), Is.EqualTo(7));
        Assert.That(await s.Consent.Run("", s.Send), Is.EqualTo(7), "the login's second connection");
        Assert.That((s.Asked(), string.Join(",", s.Sent)), Is.EqualTo((1, ",any,any")));
        var next = Server(true);
        await next.Consent.Run("", next.Send);
        Assert.That(next.Asked(), Is.EqualTo(1), "the next login asks again");
    }

    [Test]
    public void ANoSendsNothingAndIsAskedAgain()
    {
        var s = Server(false);
        for (int i = 0; i < 2; i++) Assert.ThrowsAsync<PasswordHeldException>(() => s.Consent.Run("a.test", s.Send));
        Assert.That((s.Asked(), s.Sent.Contains("any")), Is.EqualTo((2, false)));
    }

    [Test]
    public async Task AServerThatNeverHadItIsNoQuestion()
    {
        var s = Server(false);
        Assert.That(await s.Consent.Run(null, s.Send), Is.EqualTo(7));
        Assert.That(s.Asked(), Is.Zero);
        Assert.ThrowsAsync<InvalidOperationException>(() => s.Consent.Run<int>("", _ => throw new InvalidOperationException()), "another failure is the caller's");
        Assert.That(s.Asked(), Is.Zero);
    }

    [Test]
    public async Task AfterTheLastConnectionOfALoginAnotherTryAsksAgain()
    {
        var s = Server(true);
        var kept = s.Consent;
        await kept.Run("", s.Send);
        await PasswordConsent.Last(ref kept, () => null).Run("", s.Send);
        Assert.That(s.Asked(), Is.EqualTo(1));
        var next = Server(true);
        await PasswordConsent.Last(ref kept, () => next.Consent).Run("", next.Send);
        Assert.That((next.Asked(), kept), Is.EqualTo((1, (PasswordConsent)null)));
    }

    /// <summary>A yes to one other https host is no yes to a third one, nor to a password without protection.</summary>
    [Test]
    public async Task AYesToAnotherHostIsForThatHostOnly()
    {
        var asked = new List<string>();
        var consent = new PasswordConsent(moved => { asked.Add(moved ?? "plain"); return Task.FromResult(true); });
        Func<string, Task<int>> To(string host) => before => before == null || before == host ? Task.FromResult(7) : Task.FromException<int>(new PasswordHeldException(host));
        Assert.That(await consent.Run("a.test", To("b.test")), Is.EqualTo(7));
        Assert.That(await consent.Run("a.test", To("b.test")), Is.EqualTo(7));
        Assert.That(asked, Is.EqualTo(new[] { "b.test" }));
        await consent.Run("a.test", To("c.test"));
        await consent.Run("a.test", To(null));
        Assert.That(asked, Is.EqualTo(new[] { "b.test", "c.test", "plain" }));
    }

    [Test]
    public void TheQuestionNamesTheOtherHost()
    {
        string Asks(string host) => string.Format(LaunchText.Of(RegisterText.MovedAsk), host);
        Assert.That(Asks("b.test"), Does.Contain(" b.test."));
        Assert.That(RegisterText.Question("b.test", false, null), Is.EqualTo(Asks("b.test")));
        Assert.That(RegisterText.Question("b.test", true, null), Is.EqualTo(Asks(Ms2.Formats.Options.StreamerMode.HiddenAddressLabel)));
        string end = new string('a', 26) + ".example.test";
        Assert.That(RegisterText.Question("aaaa.evil" + end, false, null), Is.EqualTo(Asks("\u2026" + end)), "a long one by its end, which says whose it is");
        Assert.That(RegisterText.Question(null, false, null), Is.EqualTo(LaunchText.Of(RegisterText.PlainAsk)));
        string German(string key) => Ms2.Formats.World.OwnTexts.Of("de")[key];
        Assert.That(RegisterText.Question(null, false, German), Is.EqualTo(German(RegisterText.PlainAsk)), "in the language of the game");
        Assert.That(RegisterText.Question("b.test", false, German), Is.EqualTo(string.Format(German(RegisterText.MovedAsk), "b.test")));
    }

    [Test]
    public void AHostThatIsKnownStaysUntilItIsForgotten()
    {
        WebLoginMemory.Learn("a", 1);
        Assert.That(WebLoginMemory.Of("a", 1), Is.EqualTo(""));
        WebLoginMemory.Learn("a", 1, "one.test");
        WebLoginMemory.Learn("a", 1, "two.test");
        WebLoginMemory.Learn("A", 1);
        Assert.That(WebLoginMemory.Of("A", 1), Is.EqualTo("one.test"));
        WebLoginMemory.Forget("a", 1);
        Assert.That(WebLoginMemory.Of("a", 1), Is.Null);
    }

    [Test]
    public void TheListOnTheDiskIsAskedAndLearns()
    {
        var kept = new Dictionary<string, string>();
        int writes = 0;
        WebLoginMemory.Kept = (host, port) => kept.GetValueOrDefault(host + port);
        WebLoginMemory.Keep = (host, port, web) => { writes++; kept[host + port] = web; };
        Assert.That(WebLoginMemory.Of("a", 1), Is.Null);
        WebLoginMemory.Learn("a", 1);
        WebLoginMemory.Learn("a", 1);
        WebLoginMemory.Learn("b", 1, keep: false);
        Assert.That((writes, kept.Count, WebLoginMemory.Of("A", 1), WebLoginMemory.Of("b", 1), WebLoginMemory.Of("a", 2)), Is.EqualTo((1, 1, "", "", (string)null)));
        WebLoginMemory.Learn("a", 1, "one.test");
        WebLoginMemory.Learn("a", 1, "one.test");
        Assert.That((writes, kept["a1"]), Is.EqualTo((2, "one.test")), "the host is written once");
        kept.Clear();
        Assert.That(WebLoginMemory.Of("a", 1), Is.EqualTo("one.test"), "the run knows it too");
        WebLoginMemory.Forget("A", 1);
        Assert.That(WebLoginMemory.Of("a", 1), Is.Null);
    }
}
