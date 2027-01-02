using Ms2.Net;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The wait for a server that starts again in the drawn message box (<see cref="RestartBox"/>).</summary>
public partial class MessageBoxTests
{
    /// <summary>A wait on a clock of its own. The server answers what the test says, and a login stays open until the test ends it.</summary>
    sealed class RestartCase
    {
        public long Now = 1_000_000;
        public RestartLook Found = RestartLook.NotYet;
        public readonly List<TaskCompletionSource<RestartTry>> Logins = [];
        public readonly List<RestartEnd> Ends = [];
        public CancellationToken Stop;
        public int Gone;
        public RestartWait Wait;
        public RestartBox Box;

        public RestartCase(int down = 600, string reason = "New maps")
        {
            var note = new ReturnNote(Enumerable.Range(1, 16).Select(i => (byte)i).ToArray());
            Assert.That(note.Take(RestartReturnTests.Note(note.Request())));
            Wait = new RestartWait(note, Now + down * 1000L, 20)
            {
                Text = key => key switch
                {
                    LaunchText.RestartWaits => "{0} is away.", LaunchText.RestartBackIn => "back {0} ({1})", LaunchText.RestartTurn => "login {0} s", LaunchText.RestartTurnLong => "login {0}", _ => key,
                },
                Server = "Garden", Reason = reason, Now = () => Now, Chance = () => .5, TimeOfDay = _ => "18:26",
                LookAt = (_, _) => Task.FromResult(Found),
                Enter = (_, stop) => { Stop = stop; Logins.Add(new()); return Logins[^1].Task; },
                Ended = Ends.Add,
            };
            Box = new RestartBox(Wait);
            Box.Gone += () => Gone++;
            Wait.Start();
            Box.Tick();
        }

        /// <summary>The wait goes on by this long, and to a step if one is named.</summary>
        public void Go(int ms) { for (long to = Now + ms; Now < to && !Box.Over;) { Now += 200; Box.Tick(); } }
        public void To(RestartStep step)
        {
            for (int i = 0; i < 1000 && Wait.Step != step; i++) Go(200);
            Assert.That(Wait.Step, Is.EqualTo(step));
        }
        public MessageBoxData Shown => MessageBoxQueue.Current();
    }

    [Test, GameData]
    public void TheRestartCountsDownInTheSameBox()
    {
        var s = Drawn();
        var r = new RestartCase();
        var box = r.Shown;
        Assert.That((box.Type, box.Btn0, box.Msg), Is.EqualTo((0, LaunchText.RestartLeave, "Garden is away.\nNew maps\nback 18:26 (10:00)\n" + LaunchText.RestartReturns)));
        s.Run(0.6);
        double high = s.Window.Laid.Height;
        r.Go(2000);
        s.Run(0.1);
        Assert.That((r.Shown == box, MessageBoxQueue.Count, s.Window.Box.Message), Is.EqualTo((true, 0, "Garden is away.\nNew maps\nback 18:26 (9:58)\n" + LaunchText.RestartReturns)));
        Assert.That(s.Window.Laid.Height, Is.EqualTo(high), "the same lines, the same height");
        r.Go(11 * 60_000);
        Assert.That((r.Shown == box, r.Ends.Count), Is.EqualTo((true, 0)), "the countdown's end presses nothing");
        Assert.That(s.Window.Box.Message, Is.EqualTo(LaunchText.RestartLate + "\nNew maps\n" + LaunchText.RestartReturns));
    }

    /// <summary>A box is as high as what it says.</summary>
    [Test, GameData]
    public void TheRestartsBoxHasNoRoomForWhatIsNotSaid()
    {
        double High(string reason)
        {
            var s = Drawn();
            var r = new RestartCase(reason: reason);
            s.Run(0.6);
            double high = s.Window.Laid.Height;
            r.Box.Drop();
            return high;
        }
        Assert.That(High(""), Is.LessThan(High("New maps")));
    }

    [Test, GameData]
    public void EveryInputLeavesTheRestartsWaitOnce([Values("click", "enter", "escape")] string how, [Values(RestartStep.Waiting, RestartStep.Turn, RestartStep.Entering, RestartStep.Stopped)] RestartStep at)
    {
        var s = Drawn();
        s.Boxes.InputGraceMs = 0;
        var r = new RestartCase();
        if (at != RestartStep.Waiting) { r.Found = at == RestartStep.Stopped ? RestartLook.Unknown : RestartLook.Ready; r.To(at); }
        s.Run(0.6);
        Assert.That((MessageBoxQueue.Count, r.Shown.Btn0), Is.EqualTo((0, at == RestartStep.Stopped ? LaunchText.Ok : LaunchText.RestartLeave)));
        if (how == "click") s.Click(BoxItem.Button); else s.Boxes.ProcessKey(how);
        s.Run(0.6);
        Assert.That(r.Ends, Is.EqualTo(new[] { RestartEnd.Login }));
        Assert.That((s.Boxes.IsIdle, MessageBoxQueue.Count, r.Gone, r.Box.Over), Is.EqualTo((true, 0, 1, true)));
        if (at == RestartStep.Entering) Assert.That(r.Stop.IsCancellationRequested);
        r.Box.Tick(); r.Box.Drop();
        Assert.That((s.Boxes.IsIdle, r.Ends.Count, r.Gone), Is.EqualTo((true, 1, 1)), "over is over");
    }

    /// <summary>The game closes all its boxes when a scene or the session changes: nobody pressed the button, and the box is there again.</summary>
    [Test, GameData]
    public void TheRestartsBoxComesBackWhenAllBoxesAreClosed([Values("scene", "field", "clear")] string how, [Values] bool covered)
    {
        var s = Drawn();
        var r = new RestartCase();
        if (covered) MessageBoxQueue.ShowWithCallback("other", 0, (_, _) => true);
        s.Run(0.6);
        switch (how)
        {
            case "scene": SceneChange.GameSceneLeft(); break;
            case "field": SceneChange.FieldUnloaded(); break;
            default: MessageBoxQueue.Clear(1); break;
        }
        s.Run(0.6);
        Assert.That((r.Ends.Count, s.Boxes.IsIdle), Is.EqualTo((0, true)));
        r.Go(1000);
        s.Run(0.6);
        Assert.That((r.Shown?.Msg, MessageBoxQueue.Count, r.Ends.Count), Is.EqualTo((r.Wait.Message, 0, 0)));
        s.Boxes.ProcessKey("escape");
        Assert.That(r.Ends, Is.EqualTo(new[] { RestartEnd.Login }), "and its button still ends the wait");
    }

    /// <summary>Another box over it is not touched, and under it the wait goes on: the text and the button are today's when it comes back.</summary>
    [Test, GameData]
    public void AnotherBoxLiesOverTheRestart()
    {
        var s = Drawn();
        s.Boxes.InputGraceMs = 0;
        var r = new RestartCase();
        var other = MessageBoxQueue.ShowWithCallback("other", 0, (_, _) => true);
        r.Go(3000);
        Assert.That((r.Shown == other, MessageBoxQueue.Count, s.Window.Box.Message), Is.EqualTo((true, 1, "other")));
        r.Found = RestartLook.OtherServer;
        r.To(RestartStep.Stopped);
        Assert.That((r.Shown == other, MessageBoxQueue.Count), Is.EqualTo((true, 1)));
        s.Run(0.6);
        s.Boxes.ProcessKey("enter");
        s.Run(0.6);
        Assert.That((r.Shown?.Msg, r.Shown?.Btn0, r.Ends.Count), Is.EqualTo((LaunchText.RestartOther, LaunchText.Ok, 0)));
        s.Boxes.ProcessKey("enter");
        Assert.That(r.Ends, Is.EqualTo(new[] { RestartEnd.Login }));
    }

    /// <summary>What the login screen says itself stays when the wait ends under it.</summary>
    [Test, GameData]
    public void TheRestartsBoxGoesFromUnderARefusal()
    {
        Drawn();
        var r = new RestartCase { Found = RestartLook.Ready };
        r.To(RestartStep.Entering);
        var refusal = MessageBoxQueue.ShowWithCallback("refused", 0, (_, _) => true);
        r.Logins[0].SetResult(RestartTry.Told);
        Assert.That((r.Shown == refusal, MessageBoxQueue.Count, r.Ends.Count, r.Gone), Is.EqualTo((true, 0, 1, 1)));
    }

    /// <summary>A login that got through takes the login screen away: the box goes, and the login goes on to its end.</summary>
    [Test, GameData]
    public void TheLoginGoesOnWithoutTheRestartsBox()
    {
        var s = Drawn();
        var r = new RestartCase { Found = RestartLook.Ready };
        r.To(RestartStep.Entering);
        r.Box.Drop();
        s.Run(0.6);
        Assert.That((s.Boxes.IsIdle, r.Gone, r.Logins.Count, r.Stop.IsCancellationRequested), Is.EqualTo((true, 1, 1, false)));
    }
}
