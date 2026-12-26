using System.Text;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>Chat balloons and profile pictures that are drawn without their movies come, stand and go as the movies' clips do, and take a
/// change of the way they are drawn while they are up.</summary>
[DataFixture]
public class HeadPopupTests
{
    static UiHost Load(UiController c)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var (_, player) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        player.StageW = 1280;
        player.StageH = 720;
        var host = new UiHost(player, c, new UiModel(GameTables.Shared(packs, "en")));
        host.Load();
        for (int i = 0; i < 5; i++) player.Tick();
        return host;
    }

    static int Frame(UiHost host, object clip) => (int)Rt.ToNumber(host.Get(clip, "currentFrame")) - 1;
    static bool Seen(UiHost host, object clip) => Rt.ToBoolean(host.Get(clip, "visible"));

    // what is called, and the frames that pass after it
    static readonly (string Call, int Then)[] Calls =
    {
        ("close", 3), ("open", 6), ("open", 30), ("open", 4), ("close", 5), ("close", 4), ("open", 20), ("close", 5), ("open", 30),
        ("close", 40), ("close", 3), ("open", 1), ("close", 2), ("open", 12), ("close", 60),
    };

    static void Compare(UiHost host, object clip, PopupSteps own, Action open)
    {
        var wrong = new StringBuilder();
        void Look(string at)
        {
            string theirs = Seen(host, clip) ? "frame " + Frame(host, clip) : "hidden", ours = own.Visible ? "frame " + own.Frame : "hidden";
            if (theirs != ours) wrong.AppendLine($"{at}: the movie {theirs}, ours {ours}");
        }
        int n = 0;
        foreach (var (call, then) in Calls)
        {
            n++;
            if (call == "open") { open(); own.Open(); }
            else { host.Invoke(clip, "close"); own.Close(); }
            for (int i = 0; i <= then; i++)
            {
                if (i > 0) { host.Player.Tick(); own.Step(); }
                if (i > 0) Look($"call {n} ({call}), {i} frames later");
            }
        }
        if (wrong.Length > 0) Assert.Fail(wrong.ToString(0, Math.Min(wrong.Length, 4000)));
    }

    [Test, GameData]
    public void ABalloonGoesThroughTheMoviesFrames()
    {
        var c = new ChatBalloonController { ProgressiveLoading = false };
        var host = Load(c);
        object clip = c.NpcBalloon(new ChatBalloonController.Actor { ObjectId = 1, IsNpc = true }).Clip;
        Compare(host, clip, PopupSteps.Balloon(),
            () => host.Invoke(clip, "open", host.Obj(("text", "Hi"), ("imgPath", ""), ("bNpc", true), ("skin", ""))));
    }

    [Test, GameData]
    public void AProfilePictureGoesThroughTheMoviesFrames()
    {
        var c = new PopupProfileImageController();
        var host = Load(c);
        object clip = c.ProfileOf(new PopupProfileImageController.Actor { ObjectId = 1, CharacterId = 1 }).Clip;
        Compare(host, clip, PopupSteps.Profile(), () => host.Invoke(clip, "open", host.Obj(("imgPath", ""), ("dead", 0))));
    }

    class Sign : IBalloonSign, IProfileSign
    {
        public readonly List<string> Did = new();
        public void SetVisible(bool on) => Did.Add(on ? "show" : "hide");
        public void SetUpper(bool upper) => Did.Add(upper ? "upper" : "lower");
        public void Close() => Did.Add("close");
        public void Place(float x, float y) => Did.Add($"at {x} {y}");
        public void Free() => Did.Add("free");
        public void Open(string text, string image, string skin) => Did.Add($"open {text}|{image}|{skin}");
        public void Open(string image, bool dead, double scale) => Did.Add($"open {image}|{dead}|{scale}");
    }

    [Test]
    public void ABalloonsSignIsToldWhatTheClipWouldBe()
    {
        var made = new List<Sign>();
        long now = 0;
        var c = new ChatBalloonController { ProgressiveLoading = false, TickMs = () => now, Duration = 1000 };
        c.Make = () => { var s = new Sign(); made.Add(s); return s; };
        var e = c.NpcBalloon(new ChatBalloonController.Actor { ObjectId = 1, IsNpc = true, Portrait = "a.png" });
        ChatBalloonController.SetText(e, "Hello");
        ChatBalloonController.SetSkin(e, "70200085");
        c.Start(e);
        c.Process(_ => (10, 20));
        Assert.That(made, Has.Count.EqualTo(1));
        Assert.That(made[0].Did.Where(d => d.StartsWith("open")), Is.EqualTo(new[] { "open Hello|a.png|70200085" }));
        Assert.That(made[0].Did[^1], Is.EqualTo("at -100 -70"));
        int calls = made[0].Did.Count;
        c.Process(_ => (10, 20));
        Assert.That(made[0].Did, Has.Count.EqualTo(calls), "nothing changed, so nothing is told");
        now = 1500;
        c.Process(_ => (10, 20));
        Assert.That(made[0].Did.Skip(calls), Has.Member("close"));
    }

    [Test]
    public void ABalloonThatIsUpComesAgainInTheOtherForm()
    {
        var made = new List<Sign>();
        var c = new ChatBalloonController { ProgressiveLoading = false, TickMs = () => 0 };
        c.Make = () => { var s = new Sign(); made.Add(s); return s; };
        var up = c.NpcBalloon(new ChatBalloonController.Actor { ObjectId = 1, IsNpc = true });
        ChatBalloonController.SetText(up, "Up");
        c.Start(up);
        c.NpcBalloon(new ChatBalloonController.Actor { ObjectId = 2, IsNpc = true });
        c.Process(_ => (1, 2));
        c.Redraw();
        Assert.That(made, Has.Count.EqualTo(4));
        Assert.That(made.Take(2).Select(s => s.Did[^1]), Is.All.EqualTo("free"));
        c.Process(_ => (1, 2));
        Assert.That(made.Skip(2).SelectMany(s => s.Did).Count(d => d.StartsWith("open Up")), Is.EqualTo(1));
        Assert.That(made.Skip(2).SelectMany(s => s.Did).Count(d => d.StartsWith("open")), Is.EqualTo(1), "one that is not up stays away");
        Assert.That(made.Skip(2).SelectMany(s => s.Did), Has.Member("at -109 -88"));
        c.Make = null;
        c.Redraw();
        Assert.That(made.Select(s => s.Did[^1]), Is.All.EqualTo("free"));
        Assert.DoesNotThrow(() => c.Process(_ => (1, 2)), "no movie yet: nothing to draw in");
    }

    [Test]
    public void AProfilePictureThatIsUpComesAgainInTheOtherForm()
    {
        var made = new List<Sign>();
        var c = new PopupProfileImageController { TickMs = () => 0, Size = 32 };
        c.Make = () => { var s = new Sign(); made.Add(s); return s; };
        c.ProfileOf(new PopupProfileImageController.Actor { ObjectId = 1, CharacterId = 1, ImagePath = "b.png", Dead = true });
        c.Process(_ => (1, 2, 0));
        Assert.That(made[0].Did, Has.Member("open b.png|True|0.5"));
        c.Redraw();
        c.Process(_ => (1, 2, 0));
        Assert.That(made, Has.Count.EqualTo(2));
        Assert.That(made[0].Did[^1], Is.EqualTo("free"));
        Assert.That(made[1].Did, Has.Member("open b.png|True|0.5"));
    }

    [Test, GameData]
    public void ABoxGoesThroughTheMoviesFrames()
    {
        var host = Load(new BootyPopupController(new BootyPopup { ItemId = 1 }));
        var own = PopupSteps.Booty();
        host.Invoke(host.Entity, "setText", "Name", "Text");
        var wrong = new StringBuilder();
        foreach (var (show, then) in new[] { (true, 40), (false, 60), (true, 6), (false, 5), (true, 30), (false, 60) })
        {
            host.Invoke(host.Entity, "setShow", show);
            if (show) { host.SetVisible(host.Entity, true); own.Open(); }   // the movie hid itself at the end of its close
            else own.Close();
            for (int i = 1; i <= then; i++)
            {
                host.Player.Tick();
                own.Step();
                if (own.Visible && Frame(host, host.Entity) != own.Frame) wrong.AppendLine($"{show}, {i} frames later: the movie {Frame(host, host.Entity)}, ours {own.Frame}");
            }
        }
        Assert.That(wrong.ToString(), Is.Empty);
    }
}
