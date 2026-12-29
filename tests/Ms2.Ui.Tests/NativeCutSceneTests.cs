using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The cut scene's pane drawn by the engine beside the movie's: the same calls at the same times show the same texts at the same
/// frames, in the same places (<see cref="NativeCutScene"/>).
/// </summary>
[DataFixture]
public class NativeCutSceneTests
{
    static readonly (int Id, string Class, int Frames)[] Grounds =
        { (3, "movieCinematic", 42), (4, "movieFadeInOut", 27), (5, "movieCutH", 60), (6, "movieCutV", 60), (7, "movieOpening", 121), (8, "intro", 643), (9, "movieCinematicLight", 42) };

    sealed class Rig
    {
        public readonly CutSceneCinematicController C;
        public readonly CutSceneCinematic State = new() { PlayerName = () => "me" };
        public readonly UiHost H;
        public double Now = 100_000;
        NativeCutScene Part => C.Native;

        public Rig(bool native, int w = 1920, int h = 1200)
        {
            C = new CutSceneCinematicController(State) { ClientWidth = w, ClientHeight = h, MovieScale = 1, TickMs = () => (uint)Now };
            Player p;
            if (native) p = NativeCutScene.NewHost(C).Player;
            else (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000);
            (p.StageW, p.StageH) = (w, h);
            H = new UiHost(p, C, HudTests.Model());
            p.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
            C.Layout(w, h);
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            if (Part is { } n) n.Turn(); else H.Player.Tick();
        }

        /// <summary>All that shows, as text.</summary>
        public string Shown() => Part is { } n ? OfPart(n) : OfMovie();

        static string OfPart(NativeCutScene n)
        {
            var all = new List<string>();
            if (n.Behind != NativeCutScene.Ground.None)
                all.Add($"ground {n.Behind switch { NativeCutScene.Ground.Bars or NativeCutScene.Ground.Light => 42, NativeCutScene.Ground.Fade => 27, NativeCutScene.Ground.Opening => 121, NativeCutScene.Ground.Intro => 643, _ => 60 }}:{n.BehindFrame} '{n.Story}'");
            if (n.DirectFrame < 35 && n.Direct.Length > 0) all.Add($"direct {n.DirectFrame} '{n.Direct}'");
            if (n.Speaker.Length + n.Script.Length > 0) all.Add($"says {n.NameFrame} '{n.Speaker}' '{n.Script}'");
            if (n.PictureFrame < 34) all.Add($"picture {n.PictureFrame} {n.PictureX}");
            if (n.PromptFrame < 37) all.Add(n.PromptOn ? $"prompt {n.PromptFrame} '{n.Key}' '{n.Label}'" : $"prompt {n.PromptFrame}");
            all.AddRange(n.Captions.Select(c => $"caption {c.Frame} '{c.Text1}' '{c.Text2}'"));
            return string.Join("\n", all);
        }

        static AsDisplayObject Named(AsDisplayObject o, string name)
        {
            if (o.name == name) return o;
            if (o is AsContainer c) for (int i = 0; i < c.numChildren; i++) if (c.getChildAt(i) is { } k && Named(k, name) is { } r) return r;
            return null;
        }
        AsMovieClip Clip(string name) => (AsMovieClip)Named(H.Player.Stage, name);
        static string TextOf(AsDisplayObject o) => string.Join("", TooltipTests.TextFields(o).Select(f => f.Text.TrimEnd('\r', '\n')));

        string OfMovie()
        {
            var all = new List<string>();
            var under = Clip("m_bgLayer");
            for (int i = 0; i < under.numChildren; i++)
                if (under.getChildAt(i) is AsMovieClip { totalFrames: > 1 } g)
                    all.Add($"ground {g.totalFrames}:{g.currentFrame - 1} '{(g.totalFrames is 121 or 643 ? TextOf(g).Replace("textField", "") : "")}'");      // the field's own word, which is no text
            var direct = Clip("m_direct");
            if (direct.currentFrame < 36 && TextOf(direct) is { Length: > 0 } line) all.Add($"direct {direct.currentFrame - 1} '{line}'");
            var script = Clip("m_script");
            var name = (AsMovieClip)Named(script, "npcName");
            string speaker = TextOf(name), says = TextOf(Named(script, "typingText"));
            if (speaker.Length + says.Length > 0) all.Add($"says {name.currentFrame - 1} '{speaker}' '{says}'");
            var npc = Clip("m_npc");
            if (npc.currentFrame < 35 && pictured) all.Add($"picture {npc.currentFrame - 1} {npc.x}");
            var skip = Clip("m_skip");
            if (skip.currentFrame < 38 && prompted) all.Add($"prompt {skip.currentFrame - 1}" + (skip.currentFrame > 20 ? "" : $" '{TextOf(Named(skip, "keyCapText"))}' '{TextOf(Named(skip, "keyDesc"))}'"));     // it takes the words off before it goes
            var over = Clip("m_captionLayer");
            for (int i = 0; i < over.numChildren; i++)
                if (over.getChildAt(i) is AsMovieClip { totalFrames: > 1 } c)
                    all.Add($"caption {c.currentFrame - 1} {string.Join(" ", TooltipTests.TextFields(c).Select(f => $"'{f.Text.TrimEnd('\r', '\n')}'"))}");
            return string.Join("\n", all);
        }

        // the movie's clips play their way out once when it loads, with nothing in them
        bool pictured, prompted;
        public void Did(bool picture, bool prompt) => (pictured, prompted) = (pictured | picture, prompted | prompt);

        /// <summary>The movie's captions: where they stand and how wide they are at their own size.</summary>
        public List<(double X, double Y, double Wide, double Scale)> Places()
        {
            var over = Clip("m_captionLayer");
            var all = new List<(double, double, double, double)>();
            for (int i = 0; i < over.numChildren; i++) if (over.getChildAt(i) is AsMovieClip { totalFrames: > 1 } c) all.Add((c.x, c.y, Named(c, "bg").width, c.scaleX));
            return all;
        }
    }

    [Test, GameData]
    public void SameAsTheMovie([Values(1, 2, 3)] int seed)
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(seed);
        var log = new List<string>();
        int number = 0;
        var kinds = new HashSet<string>();
        string Words() => $"w{number++}";
        for (int frame = 0; frame < 5000; frame++)
        {
            if (random.Next(frame / 700 % 2 == 0 ? 25 : 150) == 0)
            {
                string a = Words(), b = Words();
                int what = random.Next(12), pick = random.Next(4);
                float x = random.Next(-2, 3) * .05f;
                // between two frames: the movie counts whole ms, so at a frame's own time it may take one more or less
                int lasts = random.Next(6) == 0 ? 0 : (int)((random.Next(1, 240) + .5) * NoticeClock.FrameMs);
                (string Name, Action<CutSceneCinematicController> Do) act = what switch
                {
                    0 or 1 => ($"cinematic {new[] { 3, 4, 9, 3 }[pick]} {a}", c => c.SetCinematic(new[] { 3, 4, 9, 3 }[pick], a)),
                    2 => ($"cinematic {5 + pick} {a}", c => c.SetCinematic(5 + pick, a)),
                    3 => ($"opening {a} {pick}", c => c.SetOpening(pick == 3 ? "" : a, pick == 0)),
                    4 => ($"intro {a}", c => c.SetIntro(a)),
                    5 or 6 => ($"script {a} {b} {pick}", c => c.SetScript(pick == 3 ? "Guard" : a, b, pick == 1 ? "" : $"file:///{pick % 3}.dds", pick)),
                    7 => ("hide", c => c.HideScript()),
                    8 => ("close", c => c.Close()),
                    9 => ($"skip {pick}", c => c.SetSkip(pick != 0, pick == 0 ? "" : a, pick == 0 ? "" : b, pick != 0)),
                    10 => ($"cinematic {pick} none", c => c.SetCinematic(pick == 3 ? 12 : pick, pick == 0 ? "" : a)),
                    _ => ($"caption {a} {b} {lasts}", c => c.SetCaption(new CinematicPacket.Caption(new[] { "VerticalCaption", "NameCaption", "HorizonCaption", "VerticalCaption" }[pick], a, b, "center", lasts, x, x, 2), a, b)),
                };
                // the Western files have no shade alone
                if (act.Name.StartsWith("cinematic 9") && !HasLight) continue;
                kinds.Add(act.Name.Split(' ')[0]);
                log.Add($"f{frame}: {act.Name}");
                act.Do(movie.C);
                act.Do(native.C);
                movie.Did(what is 5 or 6 && pick != 1, what == 9 && pick != 0);
            }
            movie.Frame();
            native.Frame();
            string expected = movie.Shown(), shown = native.Shown();
            if (shown != expected) Assert.Fail($"frame {frame}\n--movie\n{expected}\n--native\n{shown}\n--\n{string.Join("\n", log.Where(l => l.Contains("caption")).TakeLast(6).Concat(log.TakeLast(8)))}");
        }
        Assert.That(kinds, Has.Count.EqualTo(8), string.Join(" ", kinds));
    }

    static bool HasLight => TestData.Movies(TestData.Packs(DataSets.Dir())).Layout("uicutscenecinematic")?.ToJsonString().Contains("movieCinematicLight") == true;

    [Test, GameData]
    public void CaptionsStandWhereTheMovieHasThem([Values(1920, 2560, 1024, 3120)] int w)
    {
        int h = w switch { 1920 => 1080, 2560 => 1600, 1024 => 768, _ => 1440 };
        Rig movie = new(false, w, h), native = new(true, w, h);
        foreach (string align in new[] { "topLeft", "topCenter", "topRight", "centerLeft", "center", "centerRight", "bottomLeft", "bottomCenter", "bottomRight" })
            foreach (float scale in new[] { 1f, 2.5f })
            {
                var c = new CinematicPacket.Caption("VerticalCaption", "A title", "Its second line", align, 0, .1f, -.05f, scale);
                movie.C.SetCaption(c, c.Text1, c.Text2);
                native.C.SetCaption(c, c.Text1, c.Text2);
            }
        for (int i = 0; i < 3; i++) { movie.Frame(); native.Frame(); }
        var places = movie.Places();
        Assert.That(places, Has.Count.EqualTo(18));
        for (int i = 0; i < places.Count; i++)
        {
            var c = native.C.Native.Captions[i];
            var (x, y) = native.C.Native.PlaceOf(c, places[i].Wide);
            Assert.Multiple(() =>
            {
                Assert.That(places[i].Scale, Is.EqualTo(c.Scale).Within(.001));
                Assert.That(x, Is.EqualTo(places[i].X).Within(w == 1024 ? 4 : 2), $"{c.Align} {c.Scale}: x");
                Assert.That(y, Is.EqualTo(places[i].Y).Within(2), $"{c.Align} {c.Scale}: y");
            });
        }
    }
}
