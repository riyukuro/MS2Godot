using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;
using static Ms2.Ui.Hud.SystemTextController;

namespace Ms2.Ui.Tests;

/// <summary>
/// The system lines drawn by the engine beside the movie's: the same controller is given the same messages at the same times, and in
/// every frame both show the same lines, at the same frame of their timelines (<see cref="NativeSystemText"/>).
/// </summary>
[DataFixture]
public class NativeSystemTextTests
{
    static readonly (int Type, string Clip)[] Clips =
    [
        (Warning, "m_gameWarnMessage"), (Warning2, "m_gameWarnMessage2"), (Info, "m_gameInfoMessage"), (Info2, "m_gameInfoMessage2"),
        (SystemTextController.Quest, "m_questMessage"), (Gm, "m_gmMessage"), (FieldName, "m_fieldMessage"), (Letter, "m_letterMessage"),
        (Emergency, "m_emergency"), (Interact, "m_interactMessage"), (GuildMegaphone, "m_guildMegaphoneMessage"), (AiWarning, "m_aiWarningMessage"),
    ];

    /// <summary>One set of lines, the movie's or ours.</summary>
    sealed class Rig
    {
        public readonly SystemTextController C;
        public UiHost H;
        public double Now = 100_000;
        public readonly List<string> Said = new(), Sounds = new();

        public Rig(bool native, bool classic)
        {
            C = new SystemTextController { TickMs = () => (uint)Now, ClassicBanners = classic };
            C.MessageShown += Said.Add;
            C.SystemSound += Sounds.Add;
            Load(native);
        }

        public void Load(bool native)
        {
            if (native) H = new UiHost(NativeSystemText.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = 1920; p.StageH = 1080;
                H = new UiHost(p, C, HudTests.Model());
            }
            Assert.That(H.Load(), Is.True);
            H.Player.Clock = () => Now;
            for (int i = 0; i < 3; i++) H.Player.Tick();
        }

        public void Switch()
        {
            bool native = C.PartHost == null;
            H.Unload();
            C.PartHost?.Release();
            Load(native);
        }

        public void Frame()
        {
            Now += NativeSystemText.FrameMs;
            C.Process();
            if (C.Native is { } n) { n.Turn(); return; }
            H.Player.Tick();
            // with the movie's own timing its clock stops at the last quest text and leaves a line up for good: ours goes on
            if (C.ClassicBanners && Slot("m_timer") is AsTimer { running: false } clock && ((AsMovieClip)H.Child("m_questMessage")).Frame > 0)
                clock.start();
        }

        object Slot(string name)
        {
            var o = (AsObject)H.Entity;
            return o.Slots[o.Traits.FindAny(name).Slot];
        }

        static string Texts(AsDisplayObject of, string step)
        {
            string found = "";
            void Walk(AsDisplayObject o)
            {
                if (o is AsTextField f) found += f.Text.TrimEnd('\r', '\n');
                else if (o is AsContainer c)
                    foreach (var k in c.Children)
                        if (k.InstanceName is not ("step1" or "step2" or "step3") || (step ?? "step1") == k.InstanceName) Walk(k);
            }
            Walk(of);
            return found;
        }

        /// <summary>Every line that shows: its type, its frame and its texts.</summary>
        public string Shown()
        {
            var all = new List<string>();
            foreach (var (type, clip) in Clips)
            {
                if (C.Native is { } n)
                {
                    var l = n.Of(type);
                    if (l.Frame > 1) all.Add($"{type}@{l.Frame} {l.Text}/{l.Before}/{l.Oldest}");
                    continue;
                }
                var m = (AsMovieClip)H.Child(clip);
                if (m.Frame == 0) continue;
                bool steps = type is Warning or SystemTextController.Quest or GuildMegaphone or AiWarning;
                all.Add($"{type}@{m.Frame + 1} {Texts(m, null)}/{(steps ? Texts(m, "step2") : "")}/{(type == SystemTextController.Quest ? Texts(m, "step3") : "")}");
            }
            return string.Join(", ", all);
        }
    }

    /// <summary>Messages at random times, close together and far apart; the lines of both forms, frame by frame.</summary>
    [Test, GameData]
    public void SameAsTheMovie([Values] bool classic, [Values(1, 2, 3, 4)] int seed)
    {
        Rig movie = new(false, classic), native = new(true, classic);
        var random = new Random(seed * 1000 + (classic ? 1 : 0));
        var log = new List<string>();
        string last = "";
        int number = 0;
        for (int frame = 0; frame < 9000; frame++)
        {
            // busy stretches and quiet ones, in which everything ends
            bool busy = frame / 700 % 2 == 0;
            int odds = frame / 1400 % 3 == 0 ? 12 : 60;
            while (busy && random.Next(odds) == 0)
            {
                int type = Clips[random.Next(4) == 0 ? random.Next(Clips.Length) : random.Next(5)].Type;
                string text = random.Next(5) == 0 ? "again" : random.Next(12) == 0 && type is not (Warning or SystemTextController.Quest) ? "" : $"t{number++}";
                log.Add($"f{frame}: {type} '{text}'");
                foreach (var r in new[] { movie, native })
                    if (type == AiWarning) r.C.ShowTimedMessage(text, type, 1500);
                    else r.C.ShowMessage(text, type, 0);
            }
            string expected = movie.Shown(), shown = native.Shown();
            if (shown != expected)
                Assert.Fail($"frame {frame}\nmovie  {expected}\nnative {shown}\nbefore {last}\n{string.Join("\n", log.TakeLast(12))}");
            last = expected;
            movie.Frame();
            native.Frame();
        }
        Assert.That(number, Is.GreaterThan(100));
        Assert.That(native.Said, Is.EqualTo(movie.Said));
        Assert.That(native.Sounds, Is.EqualTo(movie.Sounds));
    }
}
