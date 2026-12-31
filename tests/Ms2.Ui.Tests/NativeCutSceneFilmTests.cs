using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The pane of a cut scene film drawn by the engine: which frame shows when, the prompt, the way out and what is sent
/// (<see cref="NativeCutSceneFilm"/>), beside the movie's pane and against what was measured on it.
/// </summary>
[DataFixture]
[NonParallelizable]     // the sound of the prompt
public class NativeCutSceneFilmTests
{
    const double Frame = 1 / 60.0;

    sealed class Rig
    {
        public readonly CutSceneMovieController C;
        public readonly CutSceneMovie State;
        public readonly List<IOutPacket> Sent = new();
        public int Hidden;
        public double Now = 100_000;
        public NativeCutSceneFilm Part => C.Native;
        public Player Player { get; private set; }

        public Rig(double w = 1280, double h = 720)
        {
            State = new CutSceneMovie(Sent.Add);
            C = new CutSceneMovieController(State) { TickMs = () => (uint)Now, SwfFrameRate = 60 };
            C.HideComplete += () => Hidden++;
            Load(w, h);
        }

        public void Load(double w = 1280, double h = 720)
        {
            var p = Player = NativeCutSceneFilm.NewHost(C).Player;
            (p.StageW, p.StageH) = (w, h);
            Assert.That(new UiHost(p, C, HudTests.Model()).Load(), Is.True);
            C.Layout(w, h);
        }

        public Rig Play(string path = "ProphecyofFall.swf", int frames = 700, int id = 9)
        {
            State.Start(path, id);
            C.Play(path);
            if (frames > 0) Part.FilmReady(frames);
            return this;
        }

        public void Step(int frames = 1, double sound = -1)
        {
            for (; frames > 0; frames--)
            {
                Now += NoticeClock.FrameMs;
                C.StepSwf(Frame, sound);
            }
        }
    }

    /// <summary>Measured on the movie's pane: over the stage's width where its height is enough for that, else at its own size; in the middle.</summary>
    [GameData]
    [TestCase(1282, 722, 0, .4375, 1.0015625)]
    [TestCase(1922, 1082, 0, .4375, 1.5015625)]
    [TestCase(1869, 1402, 0, 175.34375, 1.46015625)]
    [TestCase(1833, 1375, 0, 171.96875, 1.43203125)]
    [TestCase(2402, 1082, 561, 181, 1)]
    [TestCase(962, 434, -159, -143, 1)]
    public void TheFilmStandsWhereTheMovieHasIt(double w, double h, double x, double y, double scale)
    {
        var at = new Rig(w, h).Part.Place;
        Assert.Multiple(() =>
        {
            Assert.That(at.X, Is.EqualTo(x).Within(.01));
            Assert.That(at.Y, Is.EqualTo(y).Within(.01));
            Assert.That(at.Scale, Is.EqualTo(scale).Within(.0001));
        });
    }

    [Test, GameData]
    public void TheFilmRunsToItsLastFrameAndTheServerIsAskedOnce()
    {
        var r = new Rig().Play(frames: 0);
        r.Step(50);
        Assert.That((r.C.SwfContentUp, r.C.SwfClock, r.Part.FilmFrames), Is.EqualTo((false, 0.0, 0)), "black until its pictures are read: no sound, no clock");
        r.Part.FilmReady(700);
        r.Step();
        Assert.That((r.C.SwfContentUp, r.Part.Frame), Is.EqualTo((true, 0)));
        for (int i = 1; i < 699; i++)
        {
            r.Step();
            Assert.That(r.Part.Frame, Is.EqualTo(i));
        }
        Assert.That(r.C.SwfStops, Is.Zero);
        r.Step();
        Assert.That((r.Part.Frame, r.C.SwfStops), Is.EqualTo((699, 0)), "the last frame is seen first");
        r.Step();
        Assert.That((r.Part.Frame, r.C.SwfStops, r.Sent.Count), Is.EqualTo((699, 1, 1)));
        Assert.That(r.Sent[0], Is.InstanceOf<CutSceneExitTrigger>());
        r.Step(500);
        Assert.That((r.Part.Frame, r.C.SwfStops, r.Sent.Count, r.Hidden), Is.EqualTo((699, 1, 1, 0)), "the last frame stands until the server's stop");
        r.State.Stop();
        r.C.Stop();
        Assert.That((r.Part.FilmLight, r.Part.PaneLight), Is.EqualTo((1.0, 1.0)));
        r.Step(30);
        Assert.That((r.Part.FilmLight, r.Part.PaneLight), Is.EqualTo((.5, 1 - 30 / 180.0)));
        r.Step(30);
        Assert.That((r.Part.FilmLight, r.Hidden), Is.EqualTo((0.0, 0)));
        r.Step();
        Assert.That((r.Hidden, r.C.Hiding, r.C.Playing), Is.EqualTo((1, false, (string)null)));
    }

    [Test, GameData]
    public void ALeadingSoundPullsThePictureAndALateOneDoesNot()
    {
        var r = new Rig().Play();
        r.Step(61);
        Assert.That(r.Part.Frame, Is.EqualTo(60));
        r.Step(1, 1.5);
        Assert.That(r.Part.Frame, Is.EqualTo(90));
        r.Step(10, 1.0);
        Assert.That(r.Part.Frame, Is.EqualTo(100));
        r.Step(1, r.C.SwfClock + .05);
        Assert.That(r.Part.Frame, Is.EqualTo(101));
    }

    [Test, GameData]
    public void ThePromptAsksAndLeaves()
    {
        var r = new Rig().Play();
        int asked = 0;
        r.Part.Skip = () => asked++;
        var played = new List<string>();
        var was = UiSound.Player;
        UiSound.Player = (name, _) => { played.Add(name); return true; };
        try
        {
            Assert.That((r.Part.PromptOn, r.Part.Key, r.Part.Label), Is.EqualTo((true, "$s_cutscene_skip_key", "$s_cutscene_skip")));
            r.Part.PromptBox = new RectD(1000, 600, 200, 60);
            var player = r.Player;
            void Down(double x, double y) { player.MouseMove(x, y); player.MouseButton(true); }
            void Up(double x, double y) { player.MouseMove(x, y); player.MouseButton(false); }
            Down(500, 500);
            Up(500, 500);
            Assert.That((asked, played.Count), Is.EqualTo((0, 0)), "the ground takes the click and does nothing with it");
            Assert.That(r.Part.At(500, 500), Is.Not.Null);
            Down(500, 500);
            Up(1100, 630);
            Assert.That((asked, played.Count), Is.EqualTo((0, 0)), "the prompt was not what was pressed");
            Down(1100, 630);
            Assert.That(asked, Is.Zero);
            Assert.That(played, Is.EqualTo(new[] { UiSound.ButtonClick }), "a button is heard when it goes down");
            Up(500, 500);
            Assert.That(asked, Is.Zero, "let go beside it");
            Down(1100, 630);
            Up(1100, 630);
            Assert.That((asked, played.Count), Is.EqualTo((1, 2)));
            r.Step(100);
            Assert.That(r.Part.PromptFrame, Is.EqualTo(19));
            r.State.Exit();
            r.Part.HidePrompt();
            Assert.That(r.Sent, Has.Count.EqualTo(1));
            Down(1100, 630);
            Up(1100, 630);
            Assert.That((asked, played.Count), Is.EqualTo((2, 3)), "a prompt that leaves is still a button");
            int frame = r.Part.Frame;
            r.Step(100);
            Down(1100, 630);
            Up(1100, 630);
            Assert.That((asked, played.Count), Is.EqualTo((3, 4)), "and so is the place of one that has left");
            Assert.That((r.Part.PromptFrame, r.Part.Frame), Is.EqualTo((37, frame + 100)), "the film goes on until the server stops it");
        }
        finally { UiSound.Player = was; }
    }

    [Test, GameData]
    public void AFilmThatChangesItsFormGoesOnWhereItWas()
    {
        var r = new Rig().Play();
        r.Step(301);
        Assert.That(r.Part.Frame, Is.EqualTo(300));
        var old = r.Part;
        r.Load();
        Assert.That(r.Part, Is.Not.SameAs(old));
        r.Step(5);
        Assert.That(r.C.SwfStops, Is.Zero);
        r.Part.FilmReady(700);
        r.Step(2);
        Assert.That(r.Part.Frame, Is.EqualTo(301));
        r.Step(399);
        Assert.That((r.Part.Frame, r.C.SwfStops), Is.EqualTo((699, 1)));
        r.Load();
        r.Part.FilmReady(700);
        r.Step(10);
        Assert.That((r.Part.Frame, r.C.SwfStops, r.Sent.Count), Is.EqualTo((699, 1, 1)), "a film that is over does not ask again");
    }

    /// <summary>At rest nothing is drawn anew: a frame of the film that does not come marks nothing.</summary>
    [Test, GameData]
    public void AStandingFilmMarksNothing()
    {
        var r = new Rig().Play();
        r.Step(800);
        r.Part.Drawn();
        r.Step(200);
        Assert.That(r.Part.Dirty, Is.False);
    }

    /// <summary>On a phone's wide screen the film is as high as the screen; without one it has the movie's place again.</summary>
    [Test, GameData]
    public void OnAPhoneTheFilmIsAsHighAsTheScreen()
    {
        var part = new Rig(3122, 1442).Part;
        Assert.That(part.Place.Scale, Is.EqualTo(1));
        part.SetPhone(new RectD(145, 0, 2830, 1440), 2);
        Assert.That((part.Place.Y, part.Place.Scale), Is.EqualTo((0.0, 1442 / 720.0)));
        Assert.That(part.Place.X, Is.EqualTo((3122 - 1280 * 1442 / 720.0) / 2).Within(1e-9));
        part.SetPhone(null, 1);
        Assert.That(part.Place.Scale, Is.EqualTo(1));
    }

    /// <summary>The pane changes its form while the film plays: its first frames are not seen again.</summary>
    [Test, GameData]
    public void AFilmGoesOnWhereItWasInTheOtherForm()
    {
        var r = new Rig().Play();
        r.Step(100);
        int was = r.Part.Frame;
        Assert.That(was, Is.InRange(98, 100));
        r.Load();
        r.Step(5);
        r.Part.FilmReady(700);
        r.Step();
        Assert.That(r.Part.Frame, Is.InRange(was, was + 1), "drawn by the engine");
        r.Step(10);
        Assert.That(r.Part.Frame, Is.InRange(was + 9, was + 11));

        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, _, p, _) = CutSceneMovieSwfTests.Pane(src, packs);
        state.Start("ProphecyofFall.swf", 9);
        c.Play("ProphecyofFall.swf");
        c.SwfFrameRate = 60;
        void Up() { for (int i = 0; i < 100 && !c.SwfContentUp; i++) { p.Tick(); c.StepSwf(Frame); } }
        int At() => ((AsMovieClip)((AsLoader)c.Host.Get(c.Host.Entity, "m_swfLoader")).content).Frame;
        Up();
        for (int i = 0; i < 100; i++) { p.Tick(); c.StepSwf(Frame); }
        was = At();
        Assert.That(was, Is.InRange(98, 101));
        c.OnLoadComplete();
        Up();
        Assert.That(At(), Is.InRange(was - 1, was + 1), "the movie");
    }

    /// <summary>The movie's pane and this one at the same steps: the same frame each time, the same stop, the same way out.</summary>
    [Test, GameData]
    public void TheMovieShowsTheSameFramesAndEndsAtTheSame()
    {
        const string Path = "ProphecyofFall.swf";
        var (packs, src) = CutSceneMovieSwfTests.Open();
        var (c, state, rt, p, sent) = CutSceneMovieSwfTests.Pane(src, packs);
        state.Start(Path, 9);
        c.Play(Path);
        c.SwfFrameRate = 60;
        int hidden = 0;
        c.HideComplete += () => hidden++;
        AsMovieClip content = null;
        for (int i = 0; i < 100 && !c.SwfContentUp; i++) { p.Tick(); c.StepSwf(Frame); }
        content = (c.Host.Get(c.Host.Entity, "m_swfLoader") as AsLoader)?.content as AsMovieClip;
        Assert.That(content, Is.Not.Null);
        var r = new Rig().Play(Path, content.totalFrames);
        r.Step();
        for (int i = 0; i < content.totalFrames + 50; i++)
        {
            p.Tick(); c.StepSwf(Frame);
            r.Step();
            // until its clock drives it the movie goes on by itself, a frame ahead of the clock
            if (i < 2) Assert.That(content.Frame - r.Part.Frame, Is.InRange(0, 1), $"step {i}");
            else Assert.That((r.Part.Frame, r.C.SwfStops), Is.EqualTo((content.Frame, c.SwfStops)), $"step {i}");
        }
        Assert.That((c.SwfStops, sent.Count, r.Sent.Count), Is.EqualTo((1, 1, 1)));
        c.Stop();
        r.C.Stop();
        int movie = 0, ours = 0;
        for (; movie < 200 && hidden == 0; movie++) { p.Tick(); c.StepSwf(Frame); }
        for (; ours < 200 && r.Hidden == 0; ours++) r.Step();
        Assert.That(ours, Is.EqualTo(movie).Within(1), "frames until the pane is gone");
        Assert.That(rt.Errors, Is.Empty);
    }
}
