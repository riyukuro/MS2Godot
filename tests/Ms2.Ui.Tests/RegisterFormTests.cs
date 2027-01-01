using System.Net;
using System.Net.Sockets;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window that makes an account, without its drawing, and how the login screen knows that a server takes such a request.</summary>
[NonParallelizable] // RegisterOffers is process wide
public class RegisterFormTests
{
    RegisterForm form;
    List<(string Id, string Password)> sent;
    List<string> made;
    TaskCompletionSource<RegisterAnswer> answer;

    [SetUp]
    public void SetUp()
    {
        (sent, made, answer) = (new(), new(), new());
        form = new RegisterForm { Send = (id, password, _) => { sent.Add((id, password)); return answer.Task; }, Made = made.Add };
        RegisterOffers.Forget();
    }

    [TearDown] public void TearDown() => RegisterOffers.Forget();

    void Fill(string id = "player", string password = "a good one", string again = null)
    {
        form.Type(RegisterField.Id, id);
        form.Type(RegisterField.Password, password);
        form.Type(RegisterField.Again, again ?? password);
    }

    static string T(string key, params object[] with) => string.Format(LaunchText.Of(key), with);

    [Test]
    public async Task AMadeAccountHandsItsIdToTheLogin()
    {
        Fill();
        Assert.That(form.Ready, Is.True);
        var asked = form.SubmitAsync();
        Assert.That((form.Busy, form.Ready, form.Note), Is.EqualTo((true, false, T(RegisterText.Sending))));
        form.Submit();
        form.Type(RegisterField.Id, "other");
        Assert.That(form.Id, Is.EqualTo("player"), "the fields wait");
        answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await asked;
        Assert.That(sent, Is.EqualTo(new[] { ("player", "a good one") }), "once");
        Assert.That(made, Is.EqualTo(new[] { "player" }));
        Assert.That((form.Busy, form.Done, form.Note, form.Password, form.Again), Is.EqualTo((false, true, T(RegisterText.WasMade), "", "")));
        await form.SubmitAsync();
        Assert.That(sent, Has.Count.EqualTo(1));
    }

    [TestCase(RegisterStatus.Taken, RegisterText.Taken, RegisterField.Id)]
    [TestCase(RegisterStatus.Limited, RegisterText.Limited, RegisterField.None)]
    [TestCase(RegisterStatus.Closed, RegisterText.Closed, RegisterField.None)]
    [TestCase(RegisterStatus.Failed, RegisterText.Failed, RegisterField.None)]
    [TestCase(RegisterStatus.NotAllowed, RegisterText.NotAllowed, RegisterField.Id)]
    public async Task ARefusalKeepsTheFieldsAndCanBeSentAgain(RegisterStatus status, string text, RegisterField field)
    {
        Fill();
        answer.SetResult(new RegisterAnswer(status));
        await form.SubmitAsync();
        Assert.That((form.Note, form.Wrong, form.Password, form.Done), Is.EqualTo((T(text), field, "a good one", false)));
        await form.SubmitAsync();
        Assert.That(sent, Has.Count.EqualTo(2));
        Assert.That(made, Is.Empty);
    }

    [Test]
    public async Task TheServersOwnLimitsAreTold()
    {
        Fill();
        answer.SetResult(new RegisterAnswer(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, 12, 30));
        await form.SubmitAsync();
        Assert.That((form.Note, form.Wrong), Is.EqualTo((T(RegisterText.PasswordLength, 12, 16), RegisterField.Password)), "never more than the login's field holds");
    }

    /// <summary>An account whose id or password the login's own fields do not hold is of no use.</summary>
    [Test]
    public async Task WhatTheLoginCannotTakeIsNotMade()
    {
        Assert.That((RegisterForm.IdRoom, RegisterForm.PasswordRoom), Is.EqualTo((20, 16)));
        Assert.That(RegisterForm.IdRoom, Is.LessThanOrEqualTo(LoginView.IdLength));
        Fill(password: "sixteen letters!");
        Assert.That((form.Ready, form.TooLong(RegisterField.Password)), Is.EqualTo((true, false)));
        Fill(password: "seventeen letters");
        Assert.That((form.Ready, form.TooLong(RegisterField.Password), form.Password), Is.EqualTo((false, true, "seventeen letters")), "told, not cut");
        await form.SubmitAsync();
        Assert.That((form.Note, form.Wrong), Is.EqualTo((T(RegisterText.PasswordLength, 8, 16), RegisterField.Password)));
        Fill(id: new string('a', 21));
        Assert.That((form.Ready, form.TooLong(RegisterField.Id), form.TooLong(RegisterField.Again)), Is.EqualTo((false, true, false)));
        await form.SubmitAsync();
        Assert.That((form.Note, form.Wrong, sent.Count), Is.EqualTo((T(RegisterText.IdLength, 3, 20), RegisterField.Id, 0)));
    }

    /// <summary>"Do not send" is no failure: the window is as before, with what was typed.</summary>
    [Test]
    public async Task APasswordThePlayerKeepsIsNoFailure()
    {
        Fill();
        answer.SetException(new Ms2.Net.PasswordHeldException());
        await form.SubmitAsync();
        Assert.That((form.Busy, form.Ready, form.Note, form.Wrong, form.Password), Is.EqualTo((false, true, "", RegisterField.None, "a good one")));
    }

    [TestCase("ab", "a good one", null, RegisterText.IdLength, RegisterField.Id, 3, 20)]
    [TestCase("a b c", "a good one", null, RegisterText.IdLetters, RegisterField.Id, 0, 0)]
    [TestCase("player", "short", null, RegisterText.PasswordLength, RegisterField.Password, 8, 16)]
    [TestCase("player", " a good one", null, RegisterText.PasswordLetters, RegisterField.Password, 0, 0)]
    [TestCase("longplayer", "LongPlayer", null, RegisterText.PasswordIsId, RegisterField.Password, 0, 0)]
    [TestCase("player", "a good one", "a good two", RegisterText.NotTheSame, RegisterField.Again, 0, 0)]
    public async Task WhatTheRulesRefuseIsNotSent(string id, string password, string again, string text, RegisterField field, int min, int max)
    {
        Fill(id, password, again);
        Assert.That(form.Ready, Is.False);
        await form.SubmitAsync().WaitAsync(TimeSpan.FromSeconds(10));   // a request that goes out would wait for its answer
        Assert.That(sent, Is.Empty);
        Assert.That((form.Note, form.Wrong), Is.EqualTo((T(text, min, max), field)));
        form.Type(field, "x");
        Assert.That((form.Note, form.Wrong), Is.EqualTo(("", RegisterField.None)), "the note goes with the next letter");
    }

    [Test]
    public void EachFieldHasItsMark()
    {
        Assert.That(new[] { RegisterField.Id, RegisterField.Password, RegisterField.Again }.Select(form.Good), Is.All.False);
        form.Type(RegisterField.Id, "player");
        Assert.That(form.Good(RegisterField.Id), Is.True);
        form.Type(RegisterField.Password, "a good one");
        Assert.That((form.Good(RegisterField.Password), form.Good(RegisterField.Again)), Is.EqualTo((true, false)));
        form.Type(RegisterField.Again, "a good one");
        Assert.That(form.Good(RegisterField.Again), Is.True);
        Assert.That((form.IdRule, form.PasswordRule), Is.EqualTo((T(RegisterText.IdRule, 3, 20), T(RegisterText.PasswordRule, 8, 16))));
    }

    [Test]
    public async Task AClosedWindowHearsNoAnswer()
    {
        Fill();
        var stopped = new CancellationToken();
        form.Send = (_, _, stop) => { stopped = stop; return answer.Task; };
        var asked = form.SubmitAsync();
        form.Close();
        Assert.That((stopped.IsCancellationRequested, form.Password, form.Again), Is.EqualTo((true, "", "")));
        answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await asked;
        Assert.That((made.Count, form.Done), Is.EqualTo((0, false)));
    }

    [Test]
    public async Task ASendThatThrowsIsAFailure()
    {
        Fill();
        form.Send = (_, _, _) => throw new InvalidOperationException();
        await form.SubmitAsync();
        Assert.That((form.Note, form.Busy), Is.EqualTo((T(RegisterText.Failed), false)));
    }

    [Test]
    public async Task AWindowThatIsDoneTakesNoText()
    {
        Fill();
        answer.SetResult(new RegisterAnswer(RegisterStatus.Made));
        await form.SubmitAsync();
        Fill("other", "another one");
        Assert.That((form.Id, form.Password, form.Again, form.Note), Is.EqualTo(("player", "", "", T(RegisterText.WasMade))));
    }

    // ---- how the login screen knows

    static readonly ServerAnswer Yes = new(true, 5, ServerKind.Korean, true), No = new(true, 5, ServerKind.Global);

    [Test]
    public void OnlyAServerThatSaidSoHasTheButton()
    {
        int told = 0;
        RegisterOffers.Changed += () => told++;
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.False, "nothing known");
        RegisterOffers.Note("example.test", 20001, Yes);
        RegisterOffers.Note("other.test", 20001, No);
        Assert.That((RegisterOffers.Has("Example.Test", 20001), RegisterOffers.Has("example.test", 20002), RegisterOffers.Has("other.test", 20001)), Is.EqualTo((true, false, false)));
        RegisterOffers.Note("example.test", 20001, Yes);
        Assert.That(told, Is.EqualTo(2), "the same word again is no news");
        RegisterOffers.Note("example.test", 20001, default);
        RegisterOffers.Note("example.test", 20001, new ServerAnswer(true, 5));
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.True, "down or silent: it said nothing new");
        RegisterOffers.Note("example.test", 20001, No);
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.False);
    }

    [Test]
    public void AServerWithDataOfItsOwnIsKnownToHaveSome()
    {
        int told = 0;
        RegisterOffers.Changed += () => told++;
        Assert.That(RegisterOffers.HasData("example.test", 20001), Is.Null, "nothing known");
        RegisterOffers.Note("example.test", 20001, new ServerAnswer(true, 5, ServerKind.Korean, Data: true));
        Assert.That((RegisterOffers.HasData("Example.Test", 20001), RegisterOffers.Has("example.test", 20001), told), Is.EqualTo((true, false, 1)));
        RegisterOffers.Note("example.test", 20001, default);
        Assert.That(RegisterOffers.HasData("example.test", 20001), Is.True, "down: it said nothing new");
        RegisterOffers.Note("example.test", 20001, No);
        Assert.That((RegisterOffers.HasData("example.test", 20001), told), Is.EqualTo((false, 2)));
    }

    [Test]
    public async Task AnUnknownServerIsAskedOnce()
    {
        int asked = 0;
        var word = new TaskCompletionSource<ServerAnswer>();
        Task<ServerAnswer> Probe(string host, int port, CancellationToken stop) { asked++; return word.Task; }
        var first = RegisterOffers.Ask("example.test", 20001, Probe);
        _ = RegisterOffers.Ask("example.test", 20001, Probe);
        Assert.That((asked, first.IsCompleted, RegisterOffers.Has("example.test", 20001)), Is.EqualTo((1, false, false)), "nobody waits for it");
        word.SetResult(Yes);
        await first;
        await RegisterOffers.Ask("example.test", 20001, Probe);
        await RegisterOffers.Ask(null, 0, Probe);
        Assert.That((asked, RegisterOffers.Has("example.test", 20001)), Is.EqualTo((1, true)));
    }

    [Test]
    public async Task AServerThatDidNotAnswerCanBeAskedAgain()
    {
        await RegisterOffers.Ask("example.test", 20001, (_, _, _) => Task.FromResult(default(ServerAnswer)));
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.False);
        await RegisterOffers.Ask("example.test", 20001, (_, _, _) => Task.FromResult(Yes));
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.True);
    }

    /// <summary>The request's own connection has the newest word: an offer that was withdrawn goes with the refusal, also when the request is given up.</summary>
    [Test]
    public async Task ARequestRenewsTheWord([Values] bool givenUp)
    {
        int asked = 0;
        Task<RegisterAnswer> Ask(string before, Action<ExtensionSet, string> heard)
        {
            asked++;
            heard(ExtensionSet.Of(ServerExtension.ChannelLoad), "");
            return givenUp ? Task.FromCanceled<RegisterAnswer>(new CancellationToken(true)) : Task.FromResult(new RegisterAnswer(RegisterStatus.Closed));
        }
        RegisterOffers.Note("example.test", 20001, Yes);
        try { Assert.That((await RegisterOffers.Request("example.test", 20001, Ask, Never)).Status, Is.EqualTo(RegisterStatus.Closed)); }
        catch (OperationCanceledException) when (givenUp) { }
        Assert.That(RegisterOffers.Has("example.test", 20001), Is.False);
        Assert.That((await RegisterOffers.Request("example.test", 20001, Ask, Never)).Status, Is.EqualTo(RegisterStatus.Closed));
        Assert.That(asked, Is.EqualTo(1), "a server that does not offer it is not asked");
    }

    static PasswordConsent Never => new(_ => throw new InvalidOperationException("nobody is asked"));

    /// <summary>A server that took passwords over https once gets none in a packet without the player's word, whatever its later hellos say.</summary>
    [Test]
    public async Task TheWebLoginOfAServerIsRemembered([Values] bool byLogin)
    {
        var told = new List<string>();
        Task<RegisterAnswer> Ask(string before, Action<ExtensionSet, string> heard) { told.Add(before); return Task.FromResult(new RegisterAnswer(RegisterStatus.Failed)); }
        RegisterOffers.Note("example.test", 20001, Yes);
        await RegisterOffers.Request("example.test", 20001, Ask, Never);
        if (byLogin) RegisterOffers.Learn("example.test", 20001, ExtensionSet.Of(ServerExtension.Register, ServerExtension.WebLogin), "login.test");
        else RegisterOffers.Note("example.test", 20001, Yes with { WebLogin = true });
        RegisterOffers.Note("example.test", 20001, Yes);
        RegisterOffers.Note("other.test", 20001, Yes);
        await RegisterOffers.Request("Example.Test", 20001, Ask, Never);
        await RegisterOffers.Request("other.test", 20001, Ask, Never);
        Assert.That(told, Is.EqualTo(new[] { null, byLogin ? "login.test" : "", null }));
    }

    /// <summary>The https host that took the password of a request is known from then on.</summary>
    [Test]
    public async Task ARequestTellsTheHttpsHost()
    {
        var both = ExtensionSet.Of(ServerExtension.Register, ServerExtension.WebLogin);
        RegisterOffers.Note("example.test", 20001, Yes with { WebLogin = true });
        await RegisterOffers.Request("example.test", 20001, (_, heard) => { heard(both, ""); heard(both, "login.test"); return Task.FromResult(new RegisterAnswer(RegisterStatus.Taken)); }, Never);
        Assert.That(WebLoginMemory.Of("example.test", 20001), Is.EqualTo("login.test"));
    }

    static byte[] Block(params ServerExtension[] offered)
    {
        var w = new Maple2.PacketLib.Tools.ByteWriter();
        ExtensionBlock.Write(w, ExtensionSet.Of(offered));
        return w.ToArray();
    }

    static byte[] Hello(uint version, byte[] offer)
    {
        var f = new byte[25];
        BitConverter.GetBytes(19 + offer.Length).CopyTo(f, 2);
        BitConverter.GetBytes((ushort)1).CopyTo(f, 6);
        BitConverter.GetBytes(version).CopyTo(f, 8);
        return [.. f, .. offer];
    }

    /// <summary>The probe reads the word from the server's first frame, of both versions, and sends nothing.</summary>
    [Test]
    public async Task TheProbeReadsItFromTheHello([Values] bool gms2, [Values] bool? offers)
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try
        {
            var asked = ServerProbe.Ask("127.0.0.1", ((IPEndPoint)l.LocalEndpoint).Port, CancellationToken.None);
            using var client = await l.AcceptTcpClientAsync();
            await client.GetStream().WriteAsync(Hello(gms2 ? 12u : 2525u, offers switch
            {
                null => Array.Empty<byte>(), true => Block(ServerExtension.WebLogin, ServerExtension.Register), _ => Block(ServerExtension.WebLogin),
            }));
            var got = await asked;
            Assert.That((got.Up, got.Kind, got.Registers, got.WebLogin), Is.EqualTo((true, gms2 ? ServerKind.Global : ServerKind.Korean, offers == true, offers != null)));
            Assert.That(await client.GetStream().ReadAsync(new byte[16]), Is.Zero, "nothing was sent");
        }
        finally { l.Stop(); }
    }
}
