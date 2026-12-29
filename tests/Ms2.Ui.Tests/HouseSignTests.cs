using Ms2.Avm2.Flash;
using Ms2.Formats.Model;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The sale signs and the names over the building guide without their movies: the controllers tell the drawing what they would tell the movie.</summary>
[NonParallelizable]     // the sound of the button
public class HouseSignTests
{
    sealed class Sign : IHouseSign
    {
        public bool Visible, Popup, Freed;
        public (float X, float Y) At;
        public string Icon;
        public int Waiting, Apart = -1, Popups;
        public HouseMarkController.AddressArgs Address;
        public HouseSignButton Look;
        public void SetVisible(bool visible) => Visible = visible;
        public void Place(float x, float y) => At = (x, y);
        public void SetIcon(string name) => Icon = name;
        public void SetWaiting(int share) => Waiting = share;
        public void SetApart(int kind) => Apart = kind;
        public void SetAddress(in HouseMarkController.AddressArgs address) => Address = address;
        public void ShowPopup(bool show) { Popup = show; Popups++; }
        public void SetButton(HouseSignButton look) => Look = look;
        public void Free() => Freed = true;
    }

    sealed class Rig
    {
        public readonly List<Sign> Signs = new();
        public readonly List<string> Sounds = new();
        public readonly List<int> Contracts = new();
        public readonly HouseMarkController C;
        public NativePartHost Shown;
        public Vec3 Pc = new(0, 0, 0);
        public (int, int) Icon = (0, 0);
        public long Now;
        public bool OnScreen = true;

        public Rig()
        {
            C = new HouseMarkController
            {
                TickMs = () => Now, PcPosition = () => Pc, Project = at => OnScreen ? ((float)at.X, (float)at.Y) : null, IconState = _ => Icon,
                SaleState = _ => (4, 1000), SaleWaitingTime = () => 200, ServerTime = () => 1050, SoldForMerets = g => g == 2,
                Address = g => new HouseMarkController.AddressArgs(g % 4, "Map " + g, "Owner", "10", "", "Free"),
                PlaySound = Sounds.Add, ToggleContract = Contracts.Add, PopupDistance = 10,
                Make = Make,
            };
            Load();
        }

        public IHouseSign Make() { var s = new Sign(); Signs.Add(s); return s; }

        public void Load()
        {
            Shown = new NativePartHost(C, 1280, 720);
            var h = new UiHost(Shown.Player, C, new UiModel(null) { HasLocalPlayer = true });
            Assert.That(h.Load(), Is.True);
        }

        public Sign Add(int group, double x, double y, bool salable = false)
        {
            C.Add(group, new Vec3(x, y, 0), salable);
            Tick(501);
            return Signs[^1];
        }

        public void Tick(int ms = 16) { Now += ms; C.Tick(); Shown.Player.Tick(); }
        public void Move(double x, double y) => Shown.Player.MouseMove(x, y);
    }

    [SetUp]
    public void Quiet() => (was, UiSound.Player) = (UiSound.Player, (name, _) => { played.Add(name); return true; });
    [TearDown]
    public void Loud() { UiSound.Player = was; played.Clear(); }
    Func<string, string, bool> was;
    readonly List<string> played = new();

    [Test]
    public void ASignIsMadeForEachPlotAndSaysWhatTheMovieIsTold()
    {
        var r = new Rig { Icon = (1, 0) };
        var one = r.Add(1, 300, 200, true);
        Assert.That((one.Visible, one.At, one.Icon, one.Waiting), Is.EqualTo((true, (300f, 200f), "waiting", 75)));
        r.Icon = (3, 2);
        r.Tick(501);
        Assert.That((one.Icon, one.Waiting, one.Apart), Is.EqualTo(("open", 0, 1)));
        Assert.That(r.Add(1, 5, 5), Is.SameAs(one), "a second sign of a plot is not made");
        var two = r.Add(2, 400, 200, true);
        Assert.That(two.Apart, Is.EqualTo(2), "sold for merets");
    }

    [Test]
    public void ItGoesAndComesWithItsPlaceOnTheScreen()
    {
        var r = new Rig();
        var s = r.Add(1, 300, 200);
        r.OnScreen = false;
        r.Tick();
        Assert.That(s.Visible, Is.False);
        r.OnScreen = true;
        r.Tick(501);
        Assert.That(s.Visible, Is.True);
        r.Pc = new(90_000, 0, 0);
        r.Tick();
        Assert.That(s.Visible, Is.False, "too far away");
    }

    [Test]
    public void WhoStandsNearSeesTheAddress()
    {
        var r = new Rig { Pc = new(300, 205, 0) };
        var s = r.Add(3, 300, 200);
        r.Tick();
        Assert.That((s.Popup, s.Address.Map, s.Address.State, s.Address.Owner), Is.EqualTo((true, "Map 3", 3, "Owner")));
        Assert.That(r.Sounds, Is.EqualTo(new[] { HouseMarkController.PopupSound }));
        r.Pc = new(300, 260, 0);
        r.Tick();
        Assert.That((s.Popup, s.Popups), Is.EqualTo((false, 2)));
    }

    [Test]
    public void TheMousePressesTheSignOnly()
    {
        var r = new Rig();
        var s = r.Add(1, 300, 200);
        r.Move(300, 182);        // the middle of the button
        Assert.That((s.Look, s.Popup), Is.EqualTo((HouseSignButton.Over, true)));
        r.Shown.Player.MouseButton(true);
        Assert.That((s.Look, r.Contracts.Count), Is.EqualTo((HouseSignButton.Down, 0)));
        Assert.That(played, Is.EqualTo(new[] { UiSound.ButtonClick }));
        r.Shown.Player.MouseButton(false);
        Assert.That((s.Look, r.Contracts.Count), Is.EqualTo((HouseSignButton.Over, 1)));
        r.Move(330, 182);
        Assert.That((s.Look, s.Popup), Is.EqualTo((HouseSignButton.Up, false)));
        r.Shown.Player.MouseButton(true);
        r.Shown.Player.MouseButton(false);
        Assert.That(r.Contracts, Is.EqualTo(new[] { 1 }), "beside it nothing is pressed");
        r.Move(300, 182);
        r.Shown.Player.MouseButton(true);
        r.Move(400, 300);
        r.Shown.Player.MouseButton(false);
        Assert.That((r.Contracts.Count, s.Look), Is.EqualTo((1, HouseSignButton.Up)), "let go beside it");
    }

    [Test]
    public void AHiddenSignTakesNoPress()
    {
        var r = new Rig();
        r.Add(1, 300, 200);
        r.OnScreen = false;
        r.Tick();
        r.Move(300, 182);
        r.Shown.Player.MouseButton(true);
        r.Shown.Player.MouseButton(false);
        Assert.That(r.Contracts, Is.Empty);
    }

    [Test]
    public void DrawnAnewTheSignsShowWhatTheyShowed()
    {
        var r = new Rig { Icon = (1, 2), Pc = new(300, 205, 0) };
        r.Add(1, 300, 200);
        r.Add(2, 600, 500, true);
        var old = r.Signs.ToArray();
        r.C.Redraw();
        Assert.That(old.Select(static s => s.Freed), Is.All.True);
        Assert.That(r.Signs.Skip(2).Select(static s => (s.Visible, s.At, s.Icon, s.Waiting, s.Apart, s.Popup, s.Address)), Is.EqualTo(old.Select(static s => (s.Visible, s.At, s.Icon, s.Waiting, s.Apart, s.Popup, s.Address))));
        // another host, as after the option was switched to the movie and back
        r.Shown.Release();
        r.Load();
        r.C.Redraw();
        Assert.That(r.Signs, Has.Count.EqualTo(6));
        r.Move(600, 482);
        r.Shown.Player.MouseButton(true);
        r.Shown.Player.MouseButton(false);
        Assert.That(r.Contracts, Is.EqualTo(new[] { 2 }), "the new signs hear the mouse, once");
    }

    [Test]
    public void AllGoWithTheField()
    {
        var r = new Rig();
        r.Add(1, 300, 200);
        r.Add(2, 600, 500);
        r.C.Clear();
        Assert.That(r.Signs.Select(static s => s.Freed), Is.All.True);
        r.Move(300, 182);
        r.Shown.Player.MouseButton(true);
        r.Shown.Player.MouseButton(false);
        Assert.That(r.Contracts, Is.Empty);
        r.Add(1, 100, 100);
        Assert.That(r.Signs[^1].Visible, Is.True, "the next field's");
    }

    [Test]
    public void AtRestNothingIsMade()
    {
        var r = new Rig { Icon = (1, 0) };
        for (int i = 0; i < 20; i++) r.Add(i, 60 * i, 300);
        r.Now = 10_000;
        r.C.Tick();
        Assert.That(Alloc.Least(() => r.C.Tick()), Is.LessThanOrEqualTo(64 * 20));
    }

    // ---- the building guide

    sealed class Guide : IGuideSign
    {
        public readonly List<string> Told = new();
        public bool Visible;
        public (float, float) At;
        public void SetVisible(bool visible) => Visible = visible;
        public void Place(float x, float y) => At = (x, y);
        public void Show(string main, string top, int color) => Told.Add($"{main}|{top}|{color:x}");
        public void ShowBelow(string text, bool shown) => Told.Add($"{text}|{shown}");
        public void Free() => Told.Add("free");
    }

    [Test]
    public void TheGuidesNamesAreToldAndFollowIt()
    {
        (float, float)? at = (100f, 50f);
        var c = new BirdHeadController { Project = _ => at };
        var host = new NativePartHost(c, 1280, 720);
        var h = new UiHost(host.Player, c, new UiModel(null) { HasLocalPlayer = true });
        Assert.That(h.Load(), Is.True);
        var s = new Guide();
        c.Draw(s);
        c.SetData("Chair", "Furniture");
        c.SetAdditionalText("Below");
        c.Show();
        c.Tick();
        Assert.That((s.Visible, s.At, s.Told[^2], s.Told[^1]), Is.EqualTo((true, (100f, 50f), "Chair|Furniture|3df0fb", "Below|False")));
        int told = s.Told.Count;
        at = (120f, 50f);
        c.Tick();
        Assert.That((s.At, s.Told.Count), Is.EqualTo(((120f, 50f), told)), "only moved");
        c.ToggleAdditionalText();
        Assert.That(s.Told[^1], Is.EqualTo("Below|True"));
        at = null;
        c.Tick();
        Assert.That(s.Visible, Is.False, "behind the camera");
        at = (1f, 2f);
        c.Tick();
        var next = new Guide();
        c.Draw(next);
        Assert.That((s.Told[^1], next.Told[0], next.Told[1]), Is.EqualTo(("free", "Chair|Furniture|3df0fb", "Below|True")));
        c.Tick();
        Assert.That((next.Visible, next.At), Is.EqualTo((true, (1f, 2f))));
        c.Hide();
        c.Tick();
        Assert.That(next.Visible, Is.False);
    }
}
