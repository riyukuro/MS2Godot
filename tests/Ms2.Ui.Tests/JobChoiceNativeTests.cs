using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The job page of the creation as the engine draws it, on the desktop and on a phone, over the real controller and the game's
/// own job table (needs MS2_DATA).</summary>
[NonParallelizable]
[DataFixture]
public class JobChoiceNativeTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static GameTables Tables => tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    sealed class Rig
    {
        public readonly CharacterCreateSelectController C;
        public readonly WindowHand<PhoneJobChoiceWindow, PhoneJobChoiceHost> Hand;
        public readonly List<string> Told = new();
        public Rig(bool phone, int keep = 10, PhoneScreen? screen = null, double text = 1)
        {
            C = new CharacterCreateSelectController { KeepJob = keep };
            C.Load(TestData.Packs(DataSets.Dir()), "en");
            C.SelectCreateJob += j => Told.Add("create " + j);
            C.Closed += () => Told.Add("back");
            C.PlayVoice += _ => Told.Add("voice " + C.ShownJob);
            Hand = new(C, new UiModel(Tables), phone,
                () => { var h = new JobChoiceWindowHost(C); return (h, h.Window); },
                kit => { var (h, p) = PhoneJobChoiceWindow.For(C, kit); return ((PhoneJobChoiceWindow)p, (PhoneJobChoiceHost)h); },
                screen, text, PhoneJobChoiceWindow.LayoutWidth);
            Hand.Run(1);
        }
        public void Press(bool phone, int i)
        {
            if (phone) Hand.Tap("job " + C.Jobs[i].JobCode);
            else Hand.Click(JobChoiceSpot.Job, i);
        }
        public string Lines => string.Join(", ", Told.Where(t => !t.StartsWith("voice", StringComparison.Ordinal)));
    }

    [Test]
    [GameData]
    public void EveryJobOpensWithOnePressAndALockedOneDoesNot([Values] bool phone)
    {
        var r = new Rig(phone);
        var view = r.C.Native;
        Assert.That(view.Job.JobCode, Is.EqualTo(10));
        Assert.That(view.Jobs, Has.Count.GreaterThan(9));
        for (int i = r.C.Jobs.Count - 1; i >= 0; i--)
        {
            int before = view.Job.JobCode;
            r.Told.Clear();
            r.Press(phone, i);
            r.Hand.Run(0.5);
            var job = r.C.Jobs[i];
            Assert.That(view.Job.JobCode, Is.EqualTo(job.Enabled ? job.JobCode : before), "job " + job.JobCode);
            Assert.That(r.C.ShownJob, Is.EqualTo(view.Job.JobCode));
            Assert.That(view.Film, Is.EqualTo(view.Job.Movie));
            // a second press on the shown one says nothing again
            int told = r.Told.Count;
            r.Press(phone, i);
            r.Hand.Run(0.5);
            Assert.That(r.Told, Has.Count.EqualTo(told));
        }
        Assert.That(r.Lines, Is.Empty, "looking at the jobs decides nothing");
    }

    [Test]
    [GameData]
    public void ThePageIsLeftOnce([Values] bool phone, [Values("create", "back", "escape")] string way)
    {
        var r = new Rig(phone, 50);
        var view = r.C.Native;
        if (way == "escape") r.C.EscapeKey();
        else if (phone) r.Hand.Tap(way);
        else r.Hand.Click(way == "create" ? JobChoiceSpot.Create : JobChoiceSpot.Back);
        // whatever is pressed while it fades is one press too many
        view.Create();
        view.Leave();
        view.Pick(0);
        r.C.EscapeKey();
        r.Hand.Run(1);
        Assert.That(r.Lines, Is.EqualTo(way == "create" ? "create 50" : "back"));
    }

    [Test]
    [GameData]
    public void KeysStepOverALockedJob([Values] bool phone)
    {
        var r = new Rig(phone);
        var view = r.C.Native;
        int open = r.C.Jobs.Count(j => j.Enabled);
        var seen = new List<int>();
        for (int i = 0; i < open; i++)
        {
            Assert.That(view.Step(1), Is.True);
            r.Hand.Run(0.1);
            seen.Add(view.Job.JobCode);
        }
        Assert.That(seen, Is.EquivalentTo(r.C.Jobs.Where(j => j.Enabled).Select(j => j.JobCode)));
        view.Step(-1);
        Assert.That(view.Job.JobCode, Is.EqualTo(seen[^2]));
    }

    [Test]
    [GameData]
    public void ThePageFitsEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, 10, BoardHand.Screens[screen], text);
        for (int i = 0; i < r.C.Jobs.Count; i++)
        {
            r.C.Native.Pick(i);
            r.Hand.Run(0.1);
            r.Hand.PartsFit("job " + r.C.Jobs[i].JobCode);
            var film = r.Hand.Page.Film!.Value.Box;
            Assert.That(film.H, Is.GreaterThan(BoardHand.Screens[screen].Height / 5), "the film is large enough to be seen");
        }
        r.Hand.RestsForNothing();
    }

    /// <summary>The movies of the lobby are as high as 1200 of the stage; a taller one draws them larger (LobbyDialog.applyScale).</summary>
    [TestCase(1920, 1080, 1.0)]
    [TestCase(1920, 1200, 1.0)]
    [TestCase(3440, 1440, 1.2)]
    [TestCase(3840, 2160, 1.8)]
    public void ATallStageDrawsThePageLarger(int wide, int high, double scale) => Assert.That(JobChoiceWindow.Scale(wide, high), Is.EqualTo(scale).Within(1e-9));

    [TestCase(1833, 1031)]
    [TestCase(1920, 1080)]
    [TestCase(2133, 1200)]
    [TestCase(3440, 1440)]
    [TestCase(1440, 1200)]
    [TestCase(1370, 1031)]
    [TestCase(3840, 2160)]
    [TestCase(2560, 1600)]
    [TestCase(1200, 1920)]
    public void EveryPartStandsOnEveryStage(int wide, int high)
    {
        double scale = JobChoiceWindow.Scale(wide, high);
        var w = new JobChoiceWindow(new JobChoiceView());
        w.View.SetStage(wide / scale, high / scale);
        w.View.Fill(Enumerable.Range(1, 12).Select(i => new CharacterCreateSelectController.Job(i * 10, "job", "", "")).ToList(), 0);
        w.Relay(PlacedMarks.All);
        var places = Enumerable.Range(0, w.Places.Count).Select(i => w.Places[i]).Where(p => p.Part is (int)JobChoiceSpot.Job or (int)JobChoiceSpot.Create or (int)JobChoiceSpot.Back).ToList();
        Assert.That(places, Has.Count.EqualTo(14));
        for (int i = 0; i < places.Count; i++)
        {
            var a = places[i];
            Assert.That(a.X >= 0 && a.Y >= 0 && a.X + a.Width <= w.Width && a.Y + a.Height <= w.Height, $"{(JobChoiceSpot)a.Part} {a.Index} at {a.X} {a.Y}");
            for (int k = 0; k < i; k++)
            {
                var b = places[k];
                Assert.That(a.X >= b.X + b.Width || b.X >= a.X + a.Width || a.Y >= b.Y + b.Height || b.Y >= a.Y + a.Height, $"{(JobChoiceSpot)a.Part} {a.Index} over {(JobChoiceSpot)b.Part} {b.Index}");
            }
        }
    }

    [Test]
    [GameData]
    public void AGamepadReachesEveryJob()
    {
        var r = new Rig(false);
        r.Hand.PadReachesAll();
        r.Hand.RestsForNothing();
    }
}
