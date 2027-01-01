using System.Reflection;
using Ms2.Net.Packets;
using Ms2.Net;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The question about a server's data as a window and as a page for fingers. What the form does itself is in ServerDataFormTests.</summary>
[TestFixture]
public class ServerDataWindowTests
{
    static readonly string A = new('a', 64);

    /// <summary>A form that stands where it is put, with a clock of its own; what it ends with is written down.</summary>
    sealed class Asked
    {
        public readonly ServerDataForm Form;
        public readonly List<string> Done = [];
        public long Now = 10_000;
        public Asked(bool needed = true, bool long_ = false)
        {
            string many = string.Concat(Enumerable.Repeat("many words of a long sentence ", 8)).Trim();
            Form = new(new ServerDataOffer(A, needed, 700L << 20, long_ ? new string('W', 100) : "Garden", "http://192.0.2.1/pack"), null, new())
            {
                Text = k => k == LaunchText.PhoneProgress ? "{0} of {1}" : long_ && k is LaunchText.PackNeeded or LaunchText.PackOffered or LaunchText.PackWhat or LaunchText.PackStays ? many + (k is LaunchText.PackNeeded or LaunchText.PackOffered ? " {0}" : "") : k,
                Server = long_ ? new string('M', 60) : "My server", Clock = () => Now, Metered = () => true,
                Keep = _ => true, Restart = _ => RestartAnswer.Cannot, EndFor = _ => { Done.Add("end"); return true; },
            };
            Form.Ended = (how, _) => Done.Add(how.ToString());
        }
        public Asked At(ServerDataStep step, double part = 0)
        {
            void Set(string field, object value) => typeof(ServerDataForm).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Form, value);
            typeof(ServerDataForm).GetProperty(nameof(ServerDataForm.Step))!.SetValue(Form, step);
            Set("size", 700L << 20);
            Set("of", 700L << 20);
            Set("got", (long)((700L << 20) * part));
            Set("problem", step == ServerDataStep.Failed ? LaunchText.PackUnreachable : "");
            Set("again", true);
            Now += 1000;
            return this;
        }
    }

    static readonly ServerDataStep[] Steps = Enum.GetValues<ServerDataStep>().Where(static s => s != ServerDataStep.None).ToArray();

    /// <summary>With the client's real texts no step shows the place of a name or a size instead of it.</summary>
    [Test]
    public void EveryTextIsFilled([ValueSource(nameof(Steps))] ServerDataStep step, [Values] bool needed)
    {
        var f = new Asked(needed).At(step, 0.5).Form;
        f.Text = static k => LaunchText.Of(k);
        foreach (string s in new[] { f.Title, f.Line, f.What, f.SizeText, f.Note, f.Progress, f.YesText, f.NoText })
            Assert.That(s, Does.Not.Contain("{").And.Not.StartWith("$s_").Or.EqualTo(LaunchText.PackUnreachable));
        if (step is ServerDataStep.Restarting or ServerDataStep.Close) Assert.That(f.Line, Does.Contain("My server"));
    }

    // ---- the keys, the same for both

    [Test]
    public void EnterBeginsOnTheFirstButtonAndNeverStopsALoad()
    {
        var a = new Asked();
        var keys = new ServerDataKeys(a.Form);
        var at = Steps.ToDictionary(static s => s, s => { a.At(s); keys.Follow(); return keys.At; });
        Assert.That(at.Where(static x => x.Value == ServerDataSpot.Yes).Select(static x => x.Key), Is.EquivalentTo(new[] { ServerDataStep.Ask, ServerDataStep.Mobile, ServerDataStep.Failed, ServerDataStep.Close }));
        Assert.That(at.Values, Does.Not.Contain(ServerDataSpot.No));
        a.At(ServerDataStep.Loading);
        keys.Follow();
        keys.Press(keys.At);
        Assert.That(a.Form.Step, Is.EqualTo(ServerDataStep.Loading));
        keys.Step(1);
        Assert.That((keys.At, keys.Used), Is.EqualTo((ServerDataSpot.No, true)), "the one button there is");
        keys.Follow();
        Assert.That(keys.At, Is.EqualTo(ServerDataSpot.No), "the count goes on: the place stays");
        a.At(ServerDataStep.Ask);
        keys.Follow();
        keys.Step(1);
        Assert.That(keys.At, Is.EqualTo(ServerDataSpot.No));
        keys.Step(1);
        Assert.That(keys.At, Is.EqualTo(ServerDataSpot.Yes));
        keys.Step(-1);
        Assert.That(keys.At, Is.EqualTo(ServerDataSpot.No));
    }

    // ---- the window

    static ServerDataWindow Window(Asked a)
    {
        var w = new ServerDataWindow(a.Form) { Sound = _ => { } };
        a.Form.Changed = w.Follow;
        return w;
    }

    static (double X, double Y, double W, double H) Box(ServerDataWindow w, ServerDataSpot spot) => w.PlaceOf(new((int)spot)) is { } p ? (p.X, p.Y, p.Width, p.Height) : default;

    static void Click(ServerDataWindow w, ServerDataSpot spot)
    {
        var b = Box(w, spot);
        Assert.That(b.W, Is.GreaterThan(0), spot + " is not there");
        Assert.That(w.PressSound(b.X + b.W / 2, b.Y + b.H / 2), Is.Not.Null.And.Not.Empty, spot + " makes no sound");
        w.MouseDown(b.X + b.W / 2, b.Y + b.H / 2);
        w.MouseUp(b.X + b.W / 2, b.Y + b.H / 2, false);
    }

    /// <summary>Every button there is clicks when it is pressed, by the mouse, a finger or Enter, and nothing else does.</summary>
    [Test]
    public void EveryButtonClicks([ValueSource(nameof(Steps))] ServerDataStep step, [Values] bool needed)
    {
        var sounds = new List<string>();
        foreach (var spot in new[] { ServerDataSpot.Yes, ServerDataSpot.No })
        {
            ServerDataWindow Fresh() { var w = Window(new Asked(needed).At(step)); w.Sound = sounds.Add; return w; }
            var byMouse = Fresh();
            if (!byMouse.Keys.Has(spot)) continue;
            var b = Box(byMouse, spot);
            Assert.That(byMouse.PressSound(b.X + b.W / 2, b.Y + b.H / 2), Is.EqualTo(UiSound.ButtonClick), spot + " by the mouse");
            var byKeys = Fresh();
            for (int n = 0; byKeys.Keys.At != spot && n < 3; n++) byKeys.Step(1);
            sounds.Clear();
            byKeys.Enter();
            Assert.That(sounds, Is.EqualTo(new[] { UiSound.ButtonClick }), spot + " by Enter");

            int clicks = 0;
            var tapped = new Hand(new Asked(needed).At(step));
            tapped.W.Click = () => clicks++;
            tapped.Tap(spot == ServerDataSpot.Yes ? "yes" : "no");
            Assert.That(clicks, Is.EqualTo(1), spot + " by a finger");
            var phoneKeys = new Hand(new Asked(needed).At(step));
            phoneKeys.W.Click = () => clicks++;
            for (int n = 0; phoneKeys.W.Keys.At != spot && n < 3; n++) phoneKeys.W.Step(1);
            phoneKeys.W.Enter();
            Assert.That(clicks, Is.EqualTo(2), spot + " by a phone's Enter");
        }
        sounds.Clear();
        var still = Window(new Asked(needed).At(step));
        still.Sound = sounds.Add;
        if (still.Keys.At == ServerDataSpot.None) still.Enter();
        Assert.That(sounds, Is.Empty, "Enter with no button under it");
        Assert.That(still.PressSound(2, 2), Is.Null, "the ground");
    }

    [Test]
    public void TheButtonsLieInTheWindowAndApart([ValueSource(nameof(Steps))] ServerDataStep step, [Values] bool needed)
    {
        var a = new Asked(needed).At(step);
        var w = Window(a);
        var boxes = new[] { ServerDataSpot.Yes, ServerDataSpot.No }.Where(w.Keys.Has).Select(s => Box(w, s)).ToArray();
        Assert.That(boxes.Length, Is.EqualTo((a.Form.YesText.Length > 0 ? 1 : 0) + (a.Form.NoText.Length > 0 ? 1 : 0)));
        foreach (var b in boxes) Assert.That(b.X >= ServerDataWindow.Side && b.X + b.W <= w.Width - ServerDataWindow.Side && b.Y >= ServerDataWindow.NoteY + ServerDataWindow.NoteHeight && b.Y + b.H < w.Height);
        if (boxes.Length > 0) Assert.That(boxes[0].X, Is.EqualTo(w.Width - (boxes[^1].X + boxes[^1].W)).Within(0.01), "in the middle");
        if (boxes.Length == 2) Assert.That(boxes[1].X - (boxes[0].X + boxes[0].W), Is.EqualTo(ServerDataWindow.ButtonGap));
        var (y, height) = w.LineRoom;
        Assert.That(y + height, Is.LessThanOrEqualTo(a.Form.HasBar ? ServerDataWindow.BarY : a.Form.SizeText.Length > 0 ? ServerDataWindow.SizeY : ServerDataWindow.NoteY));
    }

    [Test]
    public void EachPressDoesItsThingOnce()
    {
        var a = new Asked().At(ServerDataStep.Ask);
        var w = Window(a);
        Click(w, ServerDataSpot.Yes);
        Assert.That(a.Form.Step, Is.EqualTo(ServerDataStep.Mobile));
        Click(w, ServerDataSpot.No);
        Assert.That((a.Form.Step, a.Done.Count), Is.EqualTo((ServerDataStep.Mobile, 0)), "the second press of a double click");
        a.Now += 1000;
        Click(w, ServerDataSpot.No);
        Assert.That(a.Form.Step, Is.EqualTo(ServerDataStep.Ask));
        a.Now += 1000;
        w.Back();
        w.Back();
        Click(w, ServerDataSpot.No);
        Assert.That(a.Done, Is.EqualTo(new[] { "Back" }));
    }

    [Test]
    public void APressThatBeganOnAnotherStepDoesNothing()
    {
        var a = new Asked().At(ServerDataStep.Loading);
        var w = Window(a);
        var b = Box(w, ServerDataSpot.No);
        w.MouseDown(b.X + b.W / 2, b.Y + b.H / 2);
        a.At(ServerDataStep.Failed);
        w.Follow();
        var (yes, no) = (Box(w, ServerDataSpot.Yes), Box(w, ServerDataSpot.No));
        w.MouseUp(no.X + 5, no.Y + 5, false);
        w.MouseUp(yes.X + 5, yes.Y + 5, false);
        Assert.That((a.Form.Step, a.Done.Count), Is.EqualTo((ServerDataStep.Failed, 0)));
    }

    [Test]
    public void EnterAndEscape()
    {
        var a = new Asked().At(ServerDataStep.Close);
        var w = Window(a);
        w.Enter();
        w.Enter();
        Assert.That(a.Done, Is.EqualTo(new[] { "end", "Restart" }));
        a = new Asked(needed: false).At(ServerDataStep.Ask);
        w = Window(a);
        w.Step(1);
        w.Enter();
        Assert.That(a.Done, Is.EqualTo(new[] { "Without" }));
        a = new Asked(needed: false).At(ServerDataStep.Ask);
        w = Window(a);
        w.Back();
        Assert.That(a.Done, Is.EqualTo(new[] { "Back" }), "Escape is no answer to the question");
    }

    // ---- the page for fingers

    static readonly PhoneScreen[] Screens =
    [
        PhonePartsTests.Phone, new(2400, 1080, 400), new(2400, 1080, 400, Left: 100, Bottom: 48), new(1280, 720, 300), new(1280, 720, 300, Left: 80, Right: 80),
    ];

    sealed class Hand
    {
        public readonly ServerDataPhoneWindow W;
        double now;
        public Hand(Asked a, PhoneScreen? on = null, double text = 1)
        {
            W = new(a.Form, new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, ServerDataPhoneWindow.LayoutWidth, text), new PhonePartsTests.Letters())) { Clock = () => now, Click = () => { } };
            a.Form.Changed = W.Follow;
            W.Settle();
        }
        public PhonePart Part(string name) { W.Settle(); return W.Areas.Select(x => x.Find(name)).First(static x => x != null); }
        public void Tap(string name)
        {
            var b = Part(name).Box;
            now++;
            W.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            W.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        }
    }

    [Test]
    public void ThePageFitsEveryScreen([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5)] double text, [Values] bool long_)
    {
        foreach (var step in Steps)
        {
            var h = new Hand(new Asked(long_: long_).At(step, 0.4), on, text);
            var (m, list) = (h.W.M, h.W.Page.List);
            string at = step.ToString();
            var buttons = h.W.Page.Parts.Where(static p => p.Name is "yes" or "no").ToArray();
            foreach (var p in buttons)
            {
                Assert.That(p.Box.H, Is.GreaterThanOrEqualTo(48 * on.Dpi / 160.0 - 1), at);
                Assert.That(p.Box.X >= m.SafeLeft && p.Box.Right <= m.SafeRight && p.Box.Bottom <= m.SafeBottom, Is.True, $"{at} {p.Name}");
                Assert.That(list.View.Bottom, Is.LessThan(p.Box.Y), at);
            }
            if (buttons.Length == 2) Assert.That(buttons[0].Box.Right, Is.LessThan(buttons[1].Box.X), at);
            Assert.That(list.View.Y, Is.GreaterThanOrEqualTo(h.W.Page.Box.Y), at);
            int y = 0;
            foreach (var p in list.Parts)
            {
                Assert.That(p.Box.Y, Is.GreaterThanOrEqualTo(y - 1), $"{at} {p.Name} lies on the one before");
                y = p.Box.Bottom;
                foreach (var t in p.Texts) Assert.That(t.Text.Length * t.Size * 0.6, Is.LessThanOrEqualTo(list.View.W + 1), $"{at} {p.Name}");
            }
            Assert.That(y, Is.LessThanOrEqualTo(list.Content), "all of it can be reached");
        }
    }

    /// <summary>A text of two lines keeps them: without the break two sentences would stand with no room between them.</summary>
    [Test]
    public void ATextKeepsItsLineBreaks([Values] bool long_)
    {
        var a = new Asked(long_: long_).At(ServerDataStep.Close);
        a.Form.Text = static k => LaunchText.Of(k);
        Assert.That(a.Form.Line, Does.Contain("\n"));
        var lines = new Hand(a).W.Page.List.Parts.Where(static p => p.Name.StartsWith("line ")).Select(static p => string.Concat(p.Texts.Select(static t => t.Text))).ToArray();
        foreach (string part in a.Form.Line.Split('\n'))
        {
            Assert.That(lines.Any(l => l.Length > 0 && part.StartsWith(l.Trim())), Is.True, $"no line begins with: {part}");
            Assert.That(lines.Any(l => l.Length > 0 && part.EndsWith(l.Trim())), Is.True, $"no line ends with: {part}");
        }
    }

    [Test]
    public void EachTapDoesItsThingOnce()
    {
        var a = new Asked().At(ServerDataStep.Ask);
        var h = new Hand(a);
        h.Tap("yes");
        Assert.That(a.Form.Step, Is.EqualTo(ServerDataStep.Mobile));
        h.Tap("no");
        Assert.That(a.Form.Step, Is.EqualTo(ServerDataStep.Mobile), "a double tap");
        a.Now += 1000;
        h.Tap("no");
        a.Now += 1000;
        h.Tap("back");
        Assert.That(a.Done, Is.EqualTo(new[] { "Back" }));
    }

    [Test]
    public void TheBarShowsHowFarItIs()
    {
        foreach (var (part, icons) in new[] { (0.0, 1), (0.25, 2), (1.0, 1) })
        {
            var h = new Hand(new Asked().At(ServerDataStep.Loading, part));
            var bar = h.W.Page.List.Parts.Single(static p => p.Name == "bar");
            Assert.That(bar.Icons.Count, Is.EqualTo(icons));
            if (icons == 2) Assert.That((double)bar.Icons[1].Box.W / bar.Box.W, Is.EqualTo(part).Within(0.01));
        }
        // nothing jumps when the count comes or the last file is tested
        int High(ServerDataStep s, double part) { var h = new Hand(new Asked().At(s, part)); return h.W.Page.List.Parts.Single(static p => p.Name == "bar").Box.Y; }
        Assert.That(High(ServerDataStep.Loading, 0), Is.EqualTo(High(ServerDataStep.Loading, 0.9)));
    }
}
