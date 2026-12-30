using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The window that makes an account, with a mouse and for a finger, and its button on the login screen: where things stand and
/// what the keys, the mouse and a tap do. The requests are the tests' own.</summary>
public class RegisterWindowTests
{
    const string Id = "player", Word = "a good one";

    sealed class Asked
    {
        public readonly List<(string, string)> Sent = new();
        public TaskCompletionSource<RegisterAnswer> Answer;
        public readonly RegisterForm Form;
        public Asked() => Form = new RegisterForm { Send = (id, password, _) => { Sent.Add((id, password)); return (Answer = new()).Task; } };
        public Asked Filled() { Form.Type(RegisterField.Id, Id); Form.Type(RegisterField.Password, Word); Form.Type(RegisterField.Again, Word); return this; }
        public void Say(RegisterStatus status, RegisterRule rule = RegisterRule.None) => Answer.SetResult(new RegisterAnswer(status, rule, 8, 16));
    }

    // ---- the desktop's

    static (RegisterWindow W, Asked A, Func<int> Closes) Desk(bool filled = false)
    {
        var a = new Asked();
        if (filled) a.Filled();
        int closes = 0;
        return (new RegisterWindow(a.Form) { CloseAsked = () => closes++, Sound = _ => { } }, a, () => closes);
    }

    static void Click(RegisterWindow w, AccountSpot part)
    {
        var b = w.BoxOf(part);
        w.MouseDown(b.X + b.W / 2, b.Y + b.H / 2);
        w.MouseUp(b.X + b.W / 2, b.Y + b.H / 2);
    }

    [Test]
    public void TabGoesRoundTheFieldsAndTheButtonsThatCanBePressed()
    {
        var (w, _, _) = Desk();
        var way = new List<AccountSpot> { w.Focus };
        for (int i = 0; i < 4; i++) { w.Tab(1); way.Add(w.Focus); }
        Assert.That(way, Is.EqualTo(new[] { AccountSpot.Id, AccountSpot.Password, AccountSpot.Again, AccountSpot.Cancel, AccountSpot.Id }), "nothing can be sent yet");
        (w, _, _) = Desk(filled: true);
        way.Clear();
        for (int i = 0; i < 5; i++) { w.Tab(-1); way.Add(w.Focus); }
        Assert.That(way, Is.EqualTo(new[] { AccountSpot.Cancel, AccountSpot.Send, AccountSpot.Again, AccountSpot.Password, AccountSpot.Id }));
    }

    [Test]
    public void EnterGoesFromFieldToFieldAndTheLastOneSends()
    {
        var (w, a, _) = Desk(filled: true);
        w.Enter();
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Password));
        w.Enter();
        Assert.That((w.Focus, a.Sent.Count), Is.EqualTo((AccountSpot.Again, 0)));
        w.Enter();
        Assert.That(a.Sent, Is.EqualTo(new[] { (Id, Word) }));
    }

    [Test]
    public void TheArrowsGoUpAndDownTheFieldsAndBetweenTheButtons()
    {
        var (w, _, _) = Desk(filled: true);
        w.Arrow(1, 0);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Id), "in a field the caret's");
        w.Arrow(0, -1);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Id), "nothing is above it");
        for (int i = 0; i < 3; i++) w.Arrow(0, 1);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Send));
        w.Arrow(1, 0);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Cancel));
        w.Arrow(-1, 0);
        w.Arrow(0, -1);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Again));
    }

    [Test]
    public void TheButtonIsGreyUntilEverythingIsRight()
    {
        var (w, a, closes) = Desk();
        Click(w, AccountSpot.Send);
        Assert.That((w.At(w.BoxOf(AccountSpot.Send).X + 5, w.BoxOf(AccountSpot.Send).Y + 5), a.Sent.Count), Is.EqualTo((AccountSpot.None, 0)));
        a.Filled();
        Click(w, AccountSpot.Send);
        Assert.That((a.Sent.Count, w.Focus), Is.EqualTo((1, AccountSpot.Cancel)), "while it waits only Cancel can be pressed");
        foreach (var part in new[] { AccountSpot.Id, AccountSpot.Password, AccountSpot.Again, AccountSpot.Send }) Assert.That(w.Enabled(part), Is.False, part.ToString());
        Click(w, AccountSpot.Cancel);
        Assert.That(closes(), Is.EqualTo(1));
    }

    [TestCase(RegisterStatus.Taken, RegisterRule.None, AccountSpot.Id, true)]
    [TestCase(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, AccountSpot.Password, true)]
    [TestCase(RegisterStatus.Limited, RegisterRule.None, AccountSpot.Send, false)]
    [TestCase(RegisterStatus.Failed, RegisterRule.None, AccountSpot.Send, false)]
    public void AfterARefusalTheKeysAreWhereItIsWrongEachTime(RegisterStatus status, RegisterRule rule, AccountSpot to, bool chosen)
    {
        var (w, a, _) = Desk(filled: true);
        for (int i = 0; i < 2; i++)
        {
            Click(w, AccountSpot.Send);
            a.Say(status, rule);
            Assert.That((a.Sent.Count, w.Focus), Is.EqualTo((i + 1, to)));
            Assert.That((w.TakeChoice(), w.TakeChoice()), Is.EqualTo((chosen, false)), "the text is chosen, once");
        }
    }

    [Test]
    public void WithTheAccountMadeOneButtonIsLeft()
    {
        var (w, a, closes) = Desk(filled: true);
        Click(w, AccountSpot.Send);
        a.Say(RegisterStatus.Made);
        var ok = w.BoxOf(AccountSpot.Cancel);
        Assert.That((w.BoxOf(AccountSpot.Send), w.Focus), Is.EqualTo((default(ServerBox), AccountSpot.Cancel)));
        Assert.That(ok.X + ok.W / 2, Is.EqualTo(RegisterWindow.Width / 2));
        w.Tab(1);
        Assert.That(w.Focus, Is.EqualTo(AccountSpot.Cancel));
        w.Enter();
        Assert.That(closes(), Is.EqualTo(1));
    }

    [Test]
    public void APressThatIsLetGoElsewhereDoesNothing()
    {
        var (w, a, closes) = Desk(filled: true);
        foreach (var part in new[] { AccountSpot.Send, AccountSpot.Cancel })
        {
            var b = w.BoxOf(part);
            w.MouseDown(b.X + 5, b.Y + 5);
            w.MouseUp(b.X + 5, b.Bottom + 5);
        }
        Assert.That((a.Sent.Count, closes()), Is.EqualTo((0, 0)));
    }

    [Test]
    public void EscapeClosesInEveryState()
    {
        var (w, a, closes) = Desk(filled: true);
        w.Escape();
        w.Enter(); w.Enter(); w.Enter();
        w.Escape();
        a.Say(RegisterStatus.Made);
        w.Escape();
        Assert.That(closes(), Is.EqualTo(3));
    }

    [Test]
    public void NothingLiesOnAnotherThing()
    {
        var (w, _, _) = Desk();
        var boxes = Enum.GetValues<AccountSpot>().Where(p => p != AccountSpot.None).Select(w.BoxOf).Append(new ServerBox(RegisterWindow.Side, RegisterWindow.NoteY, RegisterWindow.Width - 2 * RegisterWindow.Side, RegisterWindow.NoteHeight)).ToArray();
        for (int i = 0; i < boxes.Length; i++)
        {
            Assert.That(boxes[i].X >= RegisterWindow.Side && boxes[i].Right <= RegisterWindow.Width - RegisterWindow.Side && boxes[i].Bottom < RegisterWindow.Height, boxes[i].ToString());
            for (int k = 0; k < i; k++)
                Assert.That(boxes[i].X >= boxes[k].Right || boxes[k].X >= boxes[i].Right || boxes[i].Y >= boxes[k].Bottom || boxes[k].Y >= boxes[i].Bottom, $"{boxes[i]} and {boxes[k]}");
        }
        // a rule has its line under the first two fields
        for (var p = AccountSpot.Id; p < AccountSpot.Again; p++) Assert.That(w.BoxOf(p).Bottom + RegisterWindow.RuleGap + RegisterWindow.RuleHeight, Is.LessThanOrEqualTo(w.BoxOf(p + 1).Y));
    }

    [Test]
    public void WhatDoesNotChangeIsNotDrawnAgain()
    {
        var (w, _, _) = Desk();
        w.Drawn();
        w.MouseMove(3, 3);
        w.Took(w.Focus);
        w.MouseGone();
        Assert.That(w.Dirty, Is.False);
    }

    /// <summary>Every button of the form clicks, by the mouse and by Enter; the lines to write in are silent, as the original's.</summary>
    [Test]
    public void EveryButtonOfTheFormClicks()
    {
        var (w, _, _) = Desk(filled: true);
        var sounds = new List<string>();
        w.Sound = sounds.Add;
        foreach (var part in Enum.GetValues<AccountSpot>().Where(p => p != AccountSpot.None))
        {
            var b = w.BoxOf(part);
            sounds.Clear();
            w.MouseDown(b.X + b.W / 2, b.Y + b.H / 2);
            w.MouseUp(-5000, -5000);
            Assert.That(sounds, Is.EqualTo(RegisterWindow.IsField(part) ? Array.Empty<string>() : new[] { UiSound.ButtonClick }), part.ToString());
        }
        sounds.Clear();
        var button = new RegisterButton(() => { }) { Sound = sounds.Add };
        button.Fit(1920, 1080, 1);
        button.MouseDown(button.Box.X + 4, button.Box.Y + 4);
        Assert.That(sounds, Is.EqualTo(new[] { UiSound.ButtonClick }));
    }

    [Test]
    public void OnAPhoneEveryButtonOfTheFormClicks()
    {
        foreach (var (part, clicks) in new[] { ("send", 1), ("show", 1) })
        {
            var h = new Hand(filled: true);
            int heard = 0;
            h.W.Click = () => heard++;
            h.Tap(part);
            Assert.That(heard, Is.EqualTo(clicks), part);
        }
        var keys = new Hand(filled: true);
        int n = 0;
        keys.W.Click = () => n++;
        for (int i = 0; i < 4; i++) keys.W.Step(1);
        Assert.That(keys.W.Focus, Is.EqualTo(AccountSpot.Send));
        keys.W.Enter();
        Assert.That((n, keys.A.Sent.Count), Is.EqualTo((1, 1)), "Enter on the button");
        keys.W.Enter();
        Assert.That(n, Is.EqualTo(1), "it is being asked: Enter does nothing");
    }

    // ---- the button

    [TestCase(800, 600, 0.4348)]
    [TestCase(1280, 720, 0.6957)]
    [TestCase(1280, 720, 0.97)]        // a large interface
    [TestCase(1920, 1080, 1.0435)]
    [TestCase(3840, 2160, 2.087)]
    public void TheButtonStandsAsFarFromTheRightAsTheOthersFromTheLeft(int width, int height, double movies)
    {
        int presses = 0;
        var b = new RegisterButton(() => presses++) { Sound = _ => { } };
        b.Fit(width, height, movies);
        double edge = Math.Round(18 * Math.Min(1, height / movies / 1080.0)) * movies;
        Assert.That(width - b.Box.Right, Is.EqualTo(edge).Within(0.01));
        Assert.That(b.Box.X, Is.GreaterThan((LoginWindowHost.RestOf(width / movies, height / movies).X + LoginWindow.W) * movies), "it is on the form");
        Assert.That(b.Box.W, Is.LessThanOrEqualTo(LoginWindow.LoginWide * movies + 0.01), "it is wider than the Login button");
        b.MouseDown(b.Box.X + 4, b.Box.Y + 4);
        b.MouseUp(b.Box.X - 4, b.Box.Y + 4);
        Assert.That(presses, Is.Zero, "the press ended beside it");
        b.MouseDown(b.Box.X + 4, b.Box.Y + 4);
        b.MouseUp(b.Box.X + 4, b.Box.Y + 4);
        Assert.That(presses, Is.EqualTo(1));
    }

    static readonly PhoneScreen[] Screens =
    {
        PhonePartsTests.Phone, new(2400, 1080, 400), new(2400, 1080, 400, Left: 100, Bottom: 48), new(1280, 720, 300), new(1280, 720, 300, Left: 80, Right: 80),
    };

    [Test]
    public void OnAPhoneTheButtonStandsBesideTheForm([ValueSource(nameof(Screens))] PhoneScreen on)
    {
        var m = new PhoneMetrics(on, PhoneLoginWindow.LayoutWidth);
        var b = RegisterPhoneButton.BoxFor(m);
        var form = new PhoneLoginWindow(new PhoneKit(m, new PhonePartsTests.Letters()));
        int right = m.Screen.Width - PhoneLoginWindow.FormLeft(m);
        Assert.Multiple(() =>
        {
            Assert.That(b.X, Is.GreaterThan(right), "beside the form");
            Assert.That(b.Right, Is.LessThan(m.SafeRight));
            Assert.That(b.Bottom, Is.LessThanOrEqualTo(m.SafeBottom));
            Assert.That(b.H, Is.EqualTo(m.Foot));
            Assert.That(b.W, Is.GreaterThanOrEqualTo(m.Tap).And.LessThanOrEqualTo((PhoneLoginWindow.FormLeft(m) * -2 + m.Screen.Width) / 2), "wide enough for a finger, narrower than the button to log in");
        });
    }

    // ---- the phone's

    sealed class Hand
    {
        public readonly Asked A = new();
        public readonly RegisterPhoneWindow W;
        public int Closes;
        public readonly List<(int Field, bool Choose)> Wanted = new();
        double now;
        public Hand(PhoneScreen? on = null, double text = 1, bool filled = false)
        {
            if (filled) A.Filled();
            W = new RegisterPhoneWindow(A.Form, new PhoneKit(new PhoneMetrics(on ?? PhonePartsTests.Phone, RegisterPhoneWindow.LayoutWidth, text), new PhonePartsTests.Letters()))
            {
                Clock = () => now, Click = () => { }, CloseAsked = () => Closes++,
            };
            W.FieldWanted = (n, choose) => { Wanted.Add((n, choose)); W.Written = n; };
            W.Settle();
        }
        public PhonePart Part(string name) { W.Settle(); return W.Page.Find(name); }
        public PhoneRect On(string name)
        {
            var p = Part(name);
            return W.Page.List.Parts.Contains(p) ? p.Box.Moved(W.View.X, W.View.Y - W.Page.List.Scroll.Offset) : p.Box;
        }
        public void Tap(string name)
        {
            var b = On(name);
            now++;
            W.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            W.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        }
    }

    [Test]
    public void OnAPhoneATapTakesAFieldAndEnterGoesOn()
    {
        var h = new Hand(filled: true);
        Assert.That(h.Wanted, Is.Empty, "no keyboard before a tap");
        h.Tap("id");
        h.W.Enter(); h.W.Enter();
        Assert.That(h.Wanted, Is.EqualTo(new[] { (0, false), (1, false), (2, false) }));
        h.W.Enter();
        Assert.That(h.A.Sent, Is.EqualTo(new[] { (Id, Word) }));
        h.A.Say(RegisterStatus.Taken);
        Assert.That(h.Wanted[^1], Is.EqualTo((0, true)), "the id is wrong: its text is chosen");
    }

    [Test]
    public void OnAPhoneTheButtonSendsAndThenCloses()
    {
        var h = new Hand();
        h.Tap("send");
        Assert.That(h.A.Sent, Is.Empty);
        h.A.Filled();
        h.Tap("send");
        Assert.That(h.A.Sent, Has.Count.EqualTo(1));
        h.Tap("send");
        Assert.That((h.A.Sent.Count, h.Closes), Is.EqualTo((1, 0)), "it waits");
        h.A.Say(RegisterStatus.Made);
        h.Tap("send");
        Assert.That((h.A.Sent.Count, h.Closes), Is.EqualTo((1, 1)));
    }

    [TestCase(RegisterStatus.Taken, RegisterRule.None, "id", "password")]
    [TestCase(RegisterStatus.NotAllowed, RegisterRule.PasswordLength, "password", "id")]
    public void WhatTheServerRefusedHasNoTickUntilItIsWrittenAnew(RegisterStatus status, RegisterRule rule, string wrong, string other)
    {
        var h = new Hand(filled: true);
        bool Ticked(string name) { h.W.Settle(); return h.W.Page.List.Parts.Any(p => p.Name == name + " good"); }
        Assert.That((Ticked(wrong), Ticked(other)), Is.EqualTo((true, true)));
        h.Tap("send");
        h.A.Say(status, rule);
        Assert.That((Ticked(wrong), Ticked(other), h.A.Form.Ready), Is.EqualTo((false, true, true)), "it can be sent again as it is");
        h.A.Form.Type(wrong == "id" ? RegisterField.Id : RegisterField.Password, "another1");
        Assert.That(Ticked(wrong), Is.True);
    }

    [Test]
    public void TheEyeIsOffAtFirstAndShowsBothPasswords()
    {
        var h = new Hand(filled: true);
        Assert.That(h.W.Shows, Is.False);
        h.Tap("show");
        Assert.That(h.W.Shows, Is.True);
        h.Tap("show");
        Assert.That(h.W.Shows, Is.False);
        Assert.That(new Hand().W.Shows, Is.False);
    }

    [Test]
    public void OnAStreamThereIsNoEyeAndBehindAnotherAppTheWordsAreStarsAgain()
    {
        var h = new Hand(filled: true);
        int told = 0;
        h.W.FieldsChanged = () => told++;
        h.Tap("show");
        h.W.HidePasswords();
        Assert.That((h.W.Shows, told), Is.EqualTo((false, 2)));
        h.W.HidePasswords();
        Assert.That((h.W.Shows, told), Is.EqualTo((false, 2)), "hidden words stay hidden");
        h.Tap("show");
        h.W.Streaming = true;
        Assert.That((h.W.Shows, h.Part("show")), Is.EqualTo((false, (PhonePart)null)));
        h.W.Streaming = false;
        Assert.That((h.W.Shows, h.Part("show") != null), Is.EqualTo((false, true)));
    }

    [Test]
    public void TheFieldsAreLargeEnoughAndNothingLeavesTheScreen([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5)] double text)
    {
        var h = new Hand(on, text);
        var m = h.W.M;
        foreach (string name in new[] { "id", "password", "again", "send" })
        {
            Assert.That(h.Part(name).Box.H, Is.GreaterThanOrEqualTo(48 * m.Screen.Dpi / 160), name);
            Assert.That(h.On(name).X >= m.SafeLeft && h.On(name).Right <= m.SafeRight, name);
        }
        Assert.That(h.On("send").Bottom, Is.LessThanOrEqualTo(m.SafeBottom));
    }

    [Test]
    public void AboveTheKeyboardTheFieldBeingWrittenIsInSightWithItsRule([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5)] double text)
    {
        var h = new Hand(on, text);
        h.W.Keyboard = (int)(on.Height * 0.55);
        int top = on.Height - h.W.Keyboard;
        for (int i = 0; i < 3; i++)
        {
            h.W.Written = i;
            string name = new[] { "id", "password", "again" }[i];
            var box = h.On(name);
            Assert.That(box.Y >= h.W.View.Y && box.Bottom <= h.W.View.Bottom, $"{name} at {box} in {h.W.View}");
            for (int l = 0; h.Part($"{name} rule {l}") != null; l++) Assert.That(h.On($"{name} rule {l}").Bottom, Is.LessThanOrEqualTo(h.W.View.Bottom + 1), $"{name}, line {l} of its rule");
            Assert.That(h.On("send").Bottom, Is.LessThan(top));
            Assert.That(h.On("send").Y, Is.GreaterThanOrEqualTo(h.W.View.Bottom));
        }
        h.W.Keyboard = 0;
        Assert.That(h.W.Frame.Parts, Is.Not.Empty, "the page has its frame again");
    }

    [Test]
    public void TheWayBackIsCancel()
    {
        var h = new Hand();
        h.W.Back();
        Assert.That(h.Closes, Is.EqualTo(1));
        Assert.That(h.W.Bar.Find("back"), Is.Not.Null);
        Assert.That(h.W.Bar.Find("close"), Is.Null, "one way back is enough");
    }
}
