using System.Net;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The question about a server's data with a server that has some (docs/server-data.md, "The question").</summary>
[TestFixture]
public class ServerDataFormTests
{
    static readonly string A = new('a', 64), B = new('b', 64);

    string root;
    PackFolder folder;
    PackFileServer server;
    ServerPackStore store;
    string hash;
    long size;

    // what a form does, in order
    List<string> done;
    long now;
    bool metered, saves;
    RestartAnswer restart;
    long free;
    KeptPack kept;
    ServerDataWord word;
    Func<ServerPack, string> fits;

    [SetUp]
    public void Make()
    {
        store = new(root = Path.Combine(Path.GetTempPath(), "ms2-form-" + Guid.NewGuid().ToString("N")));
        folder = new PackFolder();
        for (int i = 0; i < 4; i++) folder.Add("Xml", $"table/{i}.xml", $"<table n=\"{i}\"/>");
        var pack = folder.Open();
        (hash, size) = (pack.Hash, pack.Size);
        server = new(folder.Dir);
        (done, now, metered, saves, restart, free, kept, word, fits) = ([], 0, false, true, RestartAnswer.Goes, long.MaxValue, null, null, null);
    }

    [TearDown]
    public void Remove()
    {
        server.Dispose();
        folder.Dispose();
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    ServerDataOffer Offer(bool needed = true, long? told = null, string list = null) => new(list ?? hash, needed, told ?? size, "Garden", server.Url);

    ServerDataForm Form(ServerDataOffer offer, ServerDataRule rule = null, bool asked = false)
    {
        var f = new ServerDataForm(offer, kept, rule ?? new())
        {
            Text = k => k is LaunchText.PackNeeded or LaunchText.PackOffered or LaunchText.PackChanged or LaunchText.PackSize or LaunchText.PackMobile or LaunchText.PackNoSpace ? k + " {0}"
                : k == LaunchText.PhoneProgress ? "{0} of {1}" : k,
            Server = "My server", Asked = asked, Metered = () => metered, Clock = () => now += 1000, NifXml = null, Fits = p => fits?.Invoke(p),
            Download = o => new PackDownload(store, o, ServerDataPlace.Of(o.Address, "127.0.0.1", IPAddress.Loopback)) { Pause = TimeSpan.FromMilliseconds(5), Silence = TimeSpan.FromSeconds(1), Free = _ => free },
            Keep = k => { if (saves) { kept = k; done.Add($"keep {k.List?[..4]}/{k.Loading?[..4]}/{k.Refused?[..4]}"); } return saves; },
            Restart = p => { done.Add("restart " + (p?[..4] ?? "plain")); return restart; },
            EndFor = p => { done.Add("end for " + (p?[..4] ?? "plain")); return true; },
            Again = _ => Task.FromResult(word),
        };
        f.Ended = (how, passed) => done.Add($"{how}{(passed ? " passed" : "")}");
        return f;
    }

    string H => hash[..4];

    // ---- whether it is asked at all

    [Test]
    public void OnlyWhatThePlayerHasToDecideIsAsked()
    {
        ServerDataOffer needed = Offer(list: A), may = Offer(false, list: A);
        bool Opens(ServerDataOffer o, ServerDataRule rule = null, KeptPack kept = null, bool asked = false, string passed = null) => new ServerDataState(rule ?? new(), kept, asked, passed).Opens(o);
        Assert.Multiple(() =>
        {
            Assert.That((Opens(needed), Opens(may), Opens(null)), Is.EqualTo((true, true, false)));
            Assert.That((Opens(needed, new(A)), Opens(may, new(A)), Opens(null, new(A))), Is.EqualTo((false, false, true)), "it is laid; the server has none any more");
            Assert.That(Opens(null, new(A), asked: true), Is.False, "no start by itself after one");
            Assert.That((Opens(may, kept: new(Refused: A)), Opens(may, passed: A), Opens(needed, kept: new(Refused: A))), Is.EqualTo((false, false, true)));
            Assert.That((Opens(may, kept: new(Refused: B)), Opens(may, new(B), new(Refused: A))), Is.EqualTo((true, true)), "another one; an old state of it is laid");
            Assert.That((Opens(needed, new(B, true)), Opens(may, new(B, true)), Opens(null, new(B, true))), Is.EqualTo((false, false, false)), "a pack from a folder");
            Assert.That((new ServerDataState(new(B, true), null).GoesOn(may), new ServerDataState(new(), new(Refused: A)).GoesOn(may), new ServerDataState(new(), new(A)).GoesOn(may)), Is.EqualTo((true, true, false)));
        });
    }

    // ---- yes

    [Test]
    public async Task YesLoadsItAndStartsAgainWithIt()
    {
        var f = Form(Offer());
        var steps = new List<ServerDataStep>();
        f.Changed = () => { if (steps.Count == 0 || steps[^1] != f.Step) steps.Add(f.Step); };
        await f.StartAsync();
        Assert.That((f.Step, f.PackName, f.Line, f.SizeText, f.YesText, f.NoText), Is.EqualTo((ServerDataStep.Ask, "Garden", LaunchText.PackNeeded + " My server", LaunchText.PackSize + " " + ByteText.Of(size), LaunchText.PackLoad, LaunchText.Cancel)));
        Assert.That((server.Asked.Count, Directory.Exists(root)), Is.EqualTo((0, false)), "nothing before the yes");
        await f.YesAsync();
        Assert.That(steps, Is.EqualTo(new[] { ServerDataStep.Ask, ServerDataStep.Looking, ServerDataStep.Loading, ServerDataStep.Restarting }));
        Assert.That(done, Is.EqualTo(new[] { $"keep /{H}/", $"keep {H}//", "restart " + H, "Restart" }));
        Assert.That((kept, store.WasChecked(hash)), Is.EqualTo((new KeptPack(hash, "Garden", size), true)));
        await f.YesAsync();
        f.No();
        f.Back();
        Assert.That(done, Has.Count.EqualTo(4), "it is over");
    }

    [Test]
    public async Task ASecondPressOfADoubleTapIsForNothing()
    {
        long at = 5000;
        metered = true;
        var f = Form(Offer(false));
        f.Clock = () => at;
        await f.StartAsync();
        await f.YesAsync();
        f.No();
        f.Back();
        Assert.That((f.Step, done.Count), Is.EqualTo((ServerDataStep.Ask, 0)));
        at += ServerDataForm.PressMs;
        await f.YesAsync();
        await f.YesAsync();
        f.No();
        Assert.That((f.Step, server.Asked.Count), Is.EqualTo((ServerDataStep.Mobile, 0)), "one question at a time");
    }

    [Test]
    public async Task MobileDataIsASecondQuestion()
    {
        metered = true;
        var f = Form(Offer());
        await f.StartAsync();
        await f.YesAsync();
        Assert.That((f.Step, f.Line, f.YesText, f.NoText), Is.EqualTo((ServerDataStep.Mobile, LaunchText.PackMobile + " " + ByteText.Of(size), LaunchText.PackLoad, LaunchText.Cancel)));
        f.Back();
        Assert.That((f.Step, done.Count), Is.EqualTo((ServerDataStep.Ask, 0)));
        await f.YesAsync();
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
    }

    // ---- a pack the player knows

    [Test]
    public async Task ALineThatBecomesMobileDataDuringTheLoadIsAskedAbout()
    {
        var held = new TaskCompletionSource();
        int files = 0;
        server.Answer = async (path, _) => { if (path.StartsWith("files") && Interlocked.Increment(ref files) == 3) await held.Task; return false; };
        var f = Form(Offer());
        await f.StartAsync();
        var run = f.YesAsync();
        for (int i = 0; i < 500 && f.Part < 0.4; i++) { await Task.Delay(10); f.Look(); }
        Assert.That(f.Step, Is.EqualTo(ServerDataStep.Loading));
        metered = true;
        for (int i = 0; i < 100 && !run.IsCompleted; i++) { await Task.Delay(10); f.Look(); }
        held.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That((f.Step, f.Works, done[^1]), Is.EqualTo((ServerDataStep.Mobile, false, $"keep /{H}/")));
        Assert.That(f.Line, Does.StartWith(LaunchText.PackMobile).And.Not.EndsWith(" " + ByteText.Of(0)));
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"), "the player has said yes to it: not asked a second time");
    }

    [Test]
    public async Task ASmallChangeLoadsByItself()
    {
        kept = new KeptPack(A, "Garden", 5);
        var f = Form(Offer(), new(A));
        await f.StartAsync();
        Assert.That(done, Is.EqualTo(new[] { $"keep aaaa/{H}/", $"keep {H}//", "restart " + H, "Restart" }));
    }

    [Test]
    public async Task ALargeChangeIsAskedWithItsSize()
    {
        kept = new KeptPack(A, "Garden", 5);
        var f = Form(Offer(told: 9L << 30), new(A));
        f.Quiet = size - 1;
        await f.StartAsync();
        Assert.That((f.Step, f.Line, f.SizeText), Is.EqualTo((ServerDataStep.Ask, LaunchText.PackChanged + " My server", LaunchText.PackSize + " " + ByteText.Of(size))), "not the size of all of it");
        Assert.That((done.Count, server.Asked.Count), Is.EqualTo((0, 1)), "the list only");
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
    }

    [Test]
    public async Task ASmallChangeOnMobileDataIsAsked()
    {
        (kept, metered) = (new KeptPack(A, "Garden", 5), true);
        var f = Form(Offer(), new(A));
        await f.StartAsync();
        Assert.That((f.Step, done.Count), Is.EqualTo((ServerDataStep.Mobile, 0)));
        f.No();
        Assert.That((f.Step, f.Line), Is.EqualTo((ServerDataStep.Ask, LaunchText.PackChanged + " My server")));
    }

    [Test]
    public async Task WhatIsThereAlreadyStartsWithoutAQuestion()
    {
        await Form(Offer()).StartAsync();
        using (var load = Form(Offer()).Download(Offer())) await load.LoadAsync(null, null, default);
        (kept, metered) = (new KeptPack(hash, "Garden", size), true);
        done.Clear();
        await Form(Offer()).StartAsync();
        Assert.That(done[^2..], Is.EqualTo(new[] { "restart " + H, "Restart" }));

        // but never twice by itself: a server with another pack at every look
        done.Clear();
        var f = Form(Offer(), asked: true);
        await f.StartAsync();
        Assert.That((f.Step, done.Count), Is.EqualTo((ServerDataStep.Ask, 0)));
    }

    // ---- no

    [Test]
    public async Task NoToANeededPackIsBackAndNothingIsKept()
    {
        foreach (bool key in new[] { false, true })
        {
            done.Clear();
            var f = Form(Offer());
            await f.StartAsync();
            if (key) f.Back(); else f.No();
            Assert.That((string.Join(",", done), kept), Is.EqualTo(("Back", (KeptPack)null)));
        }
    }

    [Test]
    public async Task NoToAnOptionalPackGoesOnWithoutIt()
    {
        var f = Form(Offer(false));
        await f.StartAsync();
        Assert.That((f.Line, f.NoText), Is.EqualTo((LaunchText.PackOffered + " My server", LaunchText.PackWithout)));
        f.No();
        Assert.That(done, Is.EqualTo(new[] { $"keep //{H}", "Without" }));
        Assert.That(new ServerDataState(new(), kept).Opens(Offer(false)), Is.False);

        done.Clear();
        kept = null;
        f = Form(Offer(false));
        await f.StartAsync();
        f.Back();
        Assert.That(done, Is.EqualTo(new[] { "Back" }), "Escape decides nothing");

        // with an old state of it in this run the game starts again without
        (kept, metered) = (new KeptPack(A, "Garden", 5), true);
        done.Clear();
        f = Form(Offer(false), new(A));
        await f.StartAsync();
        f.No();
        f.No();
        Assert.That(done, Is.EqualTo(new[] { $"keep //{H}", "restart plain", "Restart" }));

        // a no that cannot be written down is still a no
        (kept, saves, metered) = (null, false, false);
        done.Clear();
        f = Form(Offer(false));
        await f.StartAsync();
        f.No();
        Assert.That(done, Is.EqualTo(new[] { "Without passed" }));
    }

    [Test]
    public async Task AServerThatHasNoneAnyMoreGetsThePlainGame()
    {
        kept = new KeptPack(A, "Garden", 5);
        var f = Form(null, new(A));
        await f.StartAsync();
        Assert.That(done, Is.EqualTo(new[] { "keep /aaaa/", "restart plain", "Restart" }));
        Assert.That((kept.Name, kept.Size), Is.EqualTo(("Garden", 5L)), "its files stay for when it has it again");

        (kept, saves) = (new KeptPack(A, "Garden", 5), false);
        done.Clear();
        f = Form(null, new(A));
        await f.StartAsync();
        Assert.That((f.Step, f.PackName, f.Line, f.YesText), Is.EqualTo((ServerDataStep.Failed, "", LaunchText.PackDisk, LaunchText.PackTry)));
        saves = true;
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
    }

    // ---- a load that ends early

    [Test]
    public async Task AStoppedLoadIsBackAtTheQuestionAndGoesOnLater()
    {
        var held = new TaskCompletionSource();
        int files = 0;
        server.Answer = async (path, _) => { if (path.StartsWith("files") && Interlocked.Increment(ref files) == 3) await held.Task; return false; };
        var f = Form(Offer(false));
        await f.StartAsync();
        var run = f.YesAsync();
        for (int i = 0; i < 500 && f.Part < 0.4; i++) { await Task.Delay(10); f.Look(); }
        Assert.That((f.Step, f.HasBar, f.Works, f.NoText, f.YesText), Is.EqualTo((ServerDataStep.Loading, true, true, LaunchText.Cancel, "")));
        Assert.That(f.Progress, Is.EqualTo($"1 KB of {ByteText.Of(size)}"));
        f.Back();
        f.Back();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        held.SetResult();
        Assert.That((f.Step, f.Note, string.Join(",", done)), Is.EqualTo((ServerDataStep.Ask, LaunchText.PackStays, $"keep /{H}/")));
        int before = server.Asked.Count;
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
        Assert.That(server.Asked.Count - before, Is.LessThanOrEqualTo(3), "what was there is not fetched again");
    }

    [Test]
    public async Task AWindowThatGoesEndsTheLoadAndTellsNothing()
    {
        var held = new TaskCompletionSource();
        server.Answer = async (path, _) => { if (path.StartsWith("files")) await held.Task; return false; };
        var f = Form(Offer());
        await f.StartAsync();
        var run = f.YesAsync();
        for (int i = 0; i < 500 && f.Step != ServerDataStep.Loading; i++) await Task.Delay(10);
        f.Close();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
        held.SetResult();
        Assert.That(done, Is.EqualTo(new[] { $"keep /{H}/" }));
        Assert.That(store.Clean(() => new HashSet<string>()), Is.True, "the store is free");
    }

    [Test]
    public async Task AFailureSaysWhatItIsAndWhatCanBeDone()
    {
        async Task<ServerDataForm> Fails(ServerDataOffer offer)
        {
            done.Clear();
            var f = Form(offer);
            await f.StartAsync();
            await f.YesAsync();
            Assert.That(f.Step, Is.EqualTo(ServerDataStep.Failed));
            return f;
        }
        var f = await Fails(Offer() with { Address = "http://10.1.2.3/pack" });
        Assert.That((f.Line, f.YesText, f.NoText), Is.EqualTo((LaunchText.PackBadAddress, "", LaunchText.Cancel)));
        f.No();
        Assert.That(done, Is.EqualTo(new[] { "Back" }));

        free = 1000;
        f = await Fails(Offer(false));
        Assert.That((f.Line.Split(' ')[0], f.YesText, f.NoText), Is.EqualTo((LaunchText.PackNoSpace, LaunchText.PackTry, LaunchText.PackWithout)));
        f.No();
        Assert.That(done[^1], Is.EqualTo("Without passed"), "not to be had is no refusal");
        Assert.That(kept.Refused, Is.Null);

        free = long.MaxValue;
        fits = _ => "not for this game";
        f = await Fails(Offer());
        Assert.That((f.Line, f.YesText), Is.EqualTo((LaunchText.PackBroken, "")));
        Assert.That(kept.List, Is.Null, "a pack that is not good is not used");

        (fits, saves) = (null, false);
        f = await Fails(Offer());
        Assert.That(f.Line, Is.EqualTo(LaunchText.PackDisk));
        saves = true;
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
    }

    [Test]
    public async Task ADeadServerCanBeTriedAgain()
    {
        bool dead = true;
        server.Answer = async (_, s) => { if (dead) await s.WriteAsync("HTTP/1.1 503 No\r\nContent-Length: 0\r\n\r\n"u8.ToArray()); return dead; };
        var f = Form(Offer());
        await f.StartAsync();
        await f.YesAsync();
        Assert.That((f.Line, f.YesText), Is.EqualTo((LaunchText.PackUnreachable, LaunchText.PackTry)));
        dead = false;
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));
    }

    [Test]
    public async Task FilesThatAreNotThoseOfTheOfferAskTheServerAgain()
    {
        var f = Form(Offer(list: A));
        await f.StartAsync();
        await f.YesAsync();
        Assert.That((f.Line, f.YesText), Is.EqualTo((LaunchText.PackMoved, LaunchText.PackTry)));
        await f.YesAsync();
        Assert.That(f.Line, Is.EqualTo(LaunchText.PackUnreachable), "no answer");
        word = new(Offer(), "127.0.0.1", IPAddress.Loopback);
        await f.YesAsync();
        Assert.That((f.Step, done.Count), Is.EqualTo((ServerDataStep.Ask, 0)), "another pack is another question");
        await f.YesAsync();
        Assert.That(done[^1], Is.EqualTo("Restart"));

        // the server has none any more by then
        done.Clear();
        kept = null;
        f = Form(Offer(list: A));
        await f.StartAsync();
        await f.YesAsync();
        word = new(null, "127.0.0.1", IPAddress.Loopback);
        await f.YesAsync();
        Assert.That(done, Is.EqualTo(new[] { "Without" }));
    }

    // ---- the start

    [Test]
    public async Task WhereTheGameCannotStartItselfItOffersToClose()
    {
        restart = RestartAnswer.Cannot;
        var f = Form(Offer());
        await f.StartAsync();
        await f.YesAsync();
        Assert.That((f.Step, f.Line, f.YesText, f.NoText), Is.EqualTo((ServerDataStep.Close, LaunchText.AskClose, LaunchText.Ok, LaunchText.Cancel)));
        await f.YesAsync();
        Assert.That(done[^2..], Is.EqualTo(new[] { "end for " + H, "Restart" }));
    }

    [Test]
    public async Task AStartThatFailsLoadsNothingAgain()
    {
        restart = RestartAnswer.Failed;
        var f = Form(Offer(false));
        await f.StartAsync();
        await f.YesAsync();
        Assert.That((f.Line, f.YesText), Is.EqualTo((LaunchText.NotStarted, LaunchText.PackTry)));
        int asked = server.Asked.Count;
        restart = RestartAnswer.Goes;
        await f.YesAsync();
        Assert.That((done[^1], server.Asked.Count), Is.EqualTo(("Restart", asked)));
    }
}
