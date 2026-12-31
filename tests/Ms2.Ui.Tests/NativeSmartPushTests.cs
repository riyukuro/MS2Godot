using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The strip of offers drawn by the engine beside the movie's: with the same offers it has the same buttons, captions and bubbles at
/// the same places in the same frames, and the same presses are said (<see cref="NativeSmartPush"/>).
/// </summary>
[DataFixture]
public class NativeSmartPushTests
{
    sealed class Rig
    {
        public readonly SmartPushStripController C = new();
        public readonly List<int> Said = [];
        public UiHost H;
        public double Now = 100_000;
        readonly UiModel model = HudTests.Model();

        public Rig(bool native)
        {
            C.TickMs = () => (uint)Now;
            C.PushClicked += Said.Add;
            Load(native);
        }

        void Load(bool native)
        {
            if (native) H = new UiHost(NativeSmartPush.NewHost(C).Player, C, model);
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                (p.StageW, p.StageH) = (1920, 1080);
                H = new UiHost(p, C, model);
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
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
            Now += NoticeClock.FrameMs;
            C.Native?.Step();
            H.Player.Tick();
        }

        public AsDisplayObject Entity => (AsDisplayObject)H.Entity;

        static AsDisplayObject Child(AsContainer of, string name) => of.Children.FirstOrDefault(c => c.name == name);

        /// <summary>Every offer with the places of its parts, to a tenth, and the frames of what moves.</summary>
        public string Look()
        {
            var lines = new List<string>();
            if (C.Native is { } n)
                foreach (var b in n.Buttons)
                    lines.Add(Line(b.X, b.Come, b.Text, b.W, b.HasButton ? b.ButtonX - b.X : -1, b.Down ? "down" : b.Over ? "over" : "up", b.Swept % SmartPushButton.SweepFrames,
                        b.HasBubble, b.Popup, (b.W - b.BubbleW) / 2, b.BubbleW, b.Bobbed % SmartPushButton.BubbleFrames, b.Glows ? b.Lit % SmartPushButton.GlowFrames : b.Turns ? b.Lit % SmartPushButton.TurnFrames : -1));
            else
                foreach (var clip in ((AsContainer)H.Entity).Children.OfType<AsMovieClip>())
                {
                    var entity = (AsContainer)Child(clip, "entity");
                    var (label, button, active, bubble) = ((AsContainer)Child(entity, "m_label"), (AsMovieClip)Child(entity, "m_button"),
                        (AsContainer)Child(entity, "m_active"), (AsMovieClip)Child(entity, "m_eventPopup"));
                    var sweep = (AsMovieClip)button.Children[2];
                    var inside = (AsContainer)bubble.Children[0];
                    int lit = -1;
                    if (Child(button, "activeEffect") is AsMovieClip { visible: true } round) lit = round.Frame;
                    else if (active.visible)
                    {
                        var picture = active.Children.Count > 0 ? (AsMovieClip)active.Children[0] : null;
                        lit = picture == null ? -1 : picture.totalFrames == SmartPushButton.TurnFrames ? picture.Frame
                            : picture.Children.OfType<AsMovieClip>().FirstOrDefault(c => c.blendMode == "add")?.Frame ?? -1;
                    }
                    string state = button.Frame switch { < 10 => "up", < 20 => "over", < 30 => "down", _ => "off" };
                    lines.Add(Line(clip.x + entity.x + label.x, clip.Frame, ((AsTextField)Child(label, "textField")).Text.TrimEnd('\r', '\n'), Child(label, "bg").scaleX * label.scaleX * 100,
                        button.visible ? button.x - label.x : -1, state, sweep.Frame, bubble.visible, bubble.visible ? ((AsTextField)Child(inside, "textField")).Text.TrimEnd('\r', '\n') : "",
                        bubble.x - label.x, bubble.visible ? Child(inside, "bg").scaleX * 25 : 0, bubble.Frame, lit));
                }
            return string.Join("\n", lines);
        }

        static string Line(double x, int come, string text, double w, double button, string state, int sweep, bool has, string popup, double popupX, double popupW, int bob, int glow) =>
            $"{x:0.0} f{come} '{text}' {w:0.0} | {(button < 0 ? "no button" : $"button {button:0.0} {state} {sweep}")} | {(has ? $"bubble '{popup}' {popupX:0.0} {popupW:0.0} {bob}" : "no bubble")} | {glow}";
    }

    const string Image = "./data/resource/image/smartpush/icon.png";

    static SmartPushView Offer(int id, string text, bool active = false, bool toggle = false, string popup = "", string movie = null, bool small = false) =>
        new() { Id = id, Text = text, Icon = Image, Active = active, IsToggle = toggle, EventPopup = popup, ActiveMovie = movie ?? Image, IsSmallActiveIcon = small };

    static readonly SmartPushView[] Offers =
    [
        Offer(1, "Safe ride"), Offer(2, "A caption longer than the button"), Offer(3, "Fish", movie: "UISmartPush_autofish"), Offer(4, "Water", toggle: true),
        Offer(1, "Safe ride", active: true), Offer(1, "Safe ride", active: true, small: true), Offer(3, "Fish", active: true, movie: "UISmartPush_autofish"),
        Offer(4, "Water", active: true, toggle: true), Offer(5, "Sale", popup: "50% off"), Offer(5, "Sale", active: true, popup: "50% off"),
        Offer(1, "Safe ride", active: true, movie: ""), Offer(1, "Safe ride", active: true, movie: "UISmartPush_autofish"),
        Offer(4, "Water", active: true, toggle: true, popup: "10% off"), Offer(4, "Water", toggle: true, popup: "10% off"),
        Offer(6, "Two\nlines & <b>signs</b>"),
    ];

    /// <summary>Offers come, change and go at random; every frame looks the same.</summary>
    [Test, GameData]
    public void SameAsTheMovieInEveryFrame()
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(11);
        int most = 0;
        for (int i = 0; i < 3000; i++)
        {
            if (random.Next(30) == 0)
            {
                var offer = Offers[random.Next(Offers.Length)];
                bool take = random.Next(3) == 0;
                foreach (var r in new[] { movie, native })
                    if (take) r.C.RemovePush(offer.Id); else r.C.AddPush(offer);
            }
            Assert.That(native.Look(), Is.EqualTo(movie.Look()), $"frame {i}");
            most = Math.Max(most, native.C.Native.Buttons.Count);
            movie.Frame();
            native.Frame();
        }
        Assert.That(most, Is.GreaterThan(3));
        Assert.That((native.Entity.x, native.Entity.y), Is.EqualTo((movie.Entity.x, movie.Entity.y)));
    }

    /// <summary>The mouse on the button, beside it, on the caption and the bubble, held and let go elsewhere: the same looks and the same presses.</summary>
    [Test, GameData]
    public void TheSamePressesAreSaid()
    {
        Rig movie = new(false), native = new(true);
        foreach (var r in new[] { movie, native })
        {
            foreach (var o in new[] { Offers[0], Offers[7], Offers[6], Offers[8] }) r.C.AddPush(o);
            for (int i = 0; i < 30; i++) r.Frame();
        }
        var (x, y) = (native.Entity.x, native.Entity.y);
        var at = native.C.Native.Buttons.Select(b => x + b.ButtonX).ToArray();
        (double X, double Y, bool? Down)[] moves =
        [
            (at[0] + 30, y + 30, null), (at[0] + 30, y + 30, true), (at[0] + 30, y + 30, false), (at[0] + 30, y + 80, null), (at[0] + 30, y + 80, true), (at[0] + 30, y + 80, false),
            (at[0] + 60, y + 60, true), (at[1] + 30, y + 30, null), (at[1] + 30, y + 30, false), (at[1] + 30, y + 30, true), (at[1] + 30, y + 30, false),
            (at[2] + 30, y + 30, null), (at[2] + 30, y + 30, true), (at[2] + 30, y + 30, false), (at[0] + 30, y + 30, null), (at[0] + 30, y + 30, true), (at[0] - 30, y + 30, null),
            (at[0] - 30, y + 30, false), (at[0] + 30, y + 30, null), (at[0] + 30, y + 80, true), (at[0] + 30, y + 30, false), (at[0] + 30, y + 80, null),
            (at[0] + 30, y + 80, true), (at[1] + 30, y + 80, false), (at[2] + 30, y + 80, true), (at[2] + 30, y + 80, false),
            (at[3] + 30, y - 25, true), (at[3] + 30, y - 25, false), (at[3] + 30, y - 9, true), (at[3] + 30, y - 9, false), (at[3], y - 2, true), (at[3], y - 2, false), (5, 5, null),
        ];
        for (int i = 0; i < moves.Length; i++)
        {
            foreach (var r in new[] { movie, native })
            {
                r.H.Player.MouseMove(moves[i].X, moves[i].Y);
                r.Frame();
                if (moves[i].Down is { } down) r.H.Player.MouseButton(down);
                r.Frame();
            }
            Assert.That(native.Look(), Is.EqualTo(movie.Look()), $"move {i}");
            Assert.That(native.Said, Is.EqualTo(movie.Said), $"move {i}");
        }
        Assert.That(native.Said, Is.SupersetOf(new[] { 1, 4, 5 }).And.No.Member(3), "the running one is not pressed");
    }

    /// <summary>An offer that goes while it is pressed says nothing any more.</summary>
    [Test, GameData]
    public void AnOfferThatIsGoneIsNotPressed()
    {
        var r = new Rig(true);
        r.C.AddPush(Offers[0]);
        r.Frame();
        var b = r.C.Native.Buttons[0];
        r.H.Player.MouseMove(r.Entity.x + b.ButtonX + 30, r.Entity.y + 30);
        r.H.Player.MouseButton(true);
        r.C.RemovePush(1);
        r.C.AddPush(Offers[0]);
        r.H.Player.MouseButton(false);
        Assert.That(r.Said, Is.Empty);
        r.C.Native.Press(b);
        Assert.That(r.Said, Is.Empty, "the one before");
        r.C.Native.Press(r.C.Native.Buttons[0]);
        Assert.That(r.Said, Is.EqualTo(new[] { 1 }));
    }

    /// <summary>Switched to the other form the strip is empty until the client says its offers again, and stands where it stood.</summary>
    [Test, GameData]
    public void GoesOnInTheOtherForm([Values] bool native)
    {
        var r = new Rig(native);
        r.C.AddPush(Offers[1]);
        for (int i = 0; i < 20; i++) r.Frame();
        var (look, x, y) = (r.Look(), r.Entity.x, r.Entity.y);
        r.Switch();
        Assert.That(r.Look(), Is.Empty);
        r.C.AddPush(Offers[1]);
        for (int i = 0; i < 20; i++) r.Frame();
        Assert.That(r.Look(), Is.EqualTo(look));
        Assert.That((r.Entity.x, r.Entity.y), Is.EqualTo((x, y)));
    }

    /// <summary>The strip stands empty from the HUD's first frame: its pictures and its canvas are asked for once, with the first offer.</summary>
    [Test, GameData]
    public void AnEmptyStripAsksForItsCanvasWithTheFirstOffer()
    {
        var r = new Rig(true);
        var part = r.C.Native;
        int made = 0;
        part.OnceShown(() => part.Buttons.Count > 0, () => made++);
        part.MarkAll();
        for (int i = 0; i < 30; i++) r.Frame();
        Assert.That(made, Is.Zero);
        r.C.AddPush(Offers[0]);
        Assert.That((made, part.Dirty), Is.EqualTo((1, true)));
        r.C.AddPush(Offers[1]);
        part.Drawn();
        part.MarkAll();
        Assert.That(made, Is.EqualTo(1));
        part.OnceShown(() => part.Buttons.Count > 0, () => made++);     // a strip made anew with the offers it had
        Assert.That(made, Is.EqualTo(2));
    }

    /// <summary>A strip that was marked before anyone waited for its first offer (its screen got another width) shows that offer too.</summary>
    [Test, GameData]
    public void AStripMarkedWhileEmptyStillAsksForItsCanvas()
    {
        var part = new Rig(true).C.Native;
        part.MarkAll();
        int made = 0;
        part.OnceShown(() => part.Buttons.Count > 0, () => made++);
        part.Add(new SmartPushView { Id = 7, Text = "a" });
        Assert.That((made, part.Dirty), Is.EqualTo((1, true)));
    }

    /// <summary>With no offer there it does not even ask for the time, and the first one after that comes in from its first frame.</summary>
    [Test, GameData]
    public void WithoutAnOfferItAsksForNothing()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        int asked = 0;
        r.C.TickMs = () => { asked++; return (uint)r.Now; };
        for (int i = 0; i < 300; i++) { r.Now += NoticeClock.FrameMs; n.Step(); }
        Assert.That(asked, Is.Zero);
        r.C.AddPush(Offer(1, "Safe ride"));
        int from = n.Buttons[0].Come;
        r.Now += NoticeClock.FrameMs;
        n.Step();
        Assert.That(n.Buttons[0].Come, Is.EqualTo(from + 1));
    }

    /// <summary>A running offer has no button: the mouse goes through it into the field.</summary>
    [Test, GameData]
    public void ARunningOfferTakesNoMouse()
    {
        var r = new Rig(true);
        var n = r.C.Native;
        r.C.AddPush(Offer(1, "Safe ride"));
        var at = n.PlaceOf(n.Buttons[0]);
        Assert.That(n.At(at.X + at.W / 2, at.Y + at.H / 2), Is.SameAs(n.Buttons[0]));
        r.C.AddPush(Offer(1, "Safe ride", active: true));
        Assert.That(n.At(at.X + at.W / 2, at.Y + at.H / 2), Is.Null);
        r.C.AddPush(Offer(1, "Safe ride", active: true, toggle: true));
        Assert.That(n.At(at.X + at.W / 2, at.Y + at.H / 2), Is.SameAs(n.Buttons[0]));
    }

    /// <summary>Larger letters make the caption and the bubble wider, what the canvas laid out is held, and another width of the
    /// screen moves the row.</summary>
    [Test, GameData]
    public void LargerLettersGetTheirRoom()
    {
        var r = new Rig(true);
        r.C.AddPush(Offers[1]);
        r.C.AddPush(Offers[8]);
        var n = r.C.Native;
        var (first, sale) = (n.Buttons[0], n.Buttons[1]);
        double caption = first.W, bubble = sale.BubbleW, middle = n.Room.X + n.Room.W / 2;
        n.Letters(22.5, 18);
        Assert.That(first.W, Is.GreaterThan(caption * 1.3));
        Assert.That(sale.BubbleW, Is.GreaterThan(bubble * 1.2));
        n.Holds(first, 700, 0);
        Assert.That(first.W, Is.GreaterThanOrEqualTo(700));
        double wide = first.W;
        r.C.AddPush(Offer(2, "Short"));
        Assert.That(first.W, Is.LessThan(700), "other words do not keep the room of those before");
        r.C.AddPush(Offers[1]);
        n.Holds(first, 700, 0);
        Assert.That(first.W, Is.EqualTo(wide));
        Assert.That(sale.X, Is.EqualTo(first.X + first.W + NativeSmartPush.Gap));
        Assert.That(n.Room.X + n.Room.W / 2, Is.EqualTo(middle).Within(0.01));
        r.H.Player.StageW = 2400;
        n.Fit();
        Assert.That(n.Room.X + n.Room.W / 2, Is.EqualTo(middle + 240).Within(0.01));
        n.Finger = true;
        Assert.That(n.PlaceOf(first).W, Is.EqualTo(first.W));
        Assert.That(n.At(first.X + 5, 80), Is.SameAs(first), "a finger may press the caption");
    }

    /// <summary>The Korean client has the row beside the skills, the global one over them in the middle of the screen, 10 higher.</summary>
    [Test, GameData]
    public void StandsWhereItsClientHasIt([Values] bool native)
    {
        var r = new Rig(native);
        bool global = r.H.Model.Tables.Locale == "NA";
        Assert.That((r.Entity.x, r.Entity.y), Is.EqualTo((global ? 0.0 : 436.0, 1080.0 - r.C.BottomInset - (global ? 100 : 90))));
        if (r.C.Native is not { } n) return;
        r.C.AddPush(Offers[0]);
        Assert.That(r.Entity.x + n.Room.X + n.Room.W / 2, Is.EqualTo(global ? 960 : 1396).Within(1));
    }

    /// <summary>A frame costs nothing, and a strip whose lights are out is not drawn again.</summary>
    [Test, GameData]
    public void AFrameAllocatesNothing()
    {
        var r = new Rig(true);
        r.C.AddPush(Offers[0]);
        var n = r.C.Native;
        void Frame() { r.Now += NoticeClock.FrameMs; n.Step(); }
        Assert.That(Alloc.Least(Frame), Is.Zero);
        n.TakeAnew();
        int drawn = 0;
        for (int i = 0; i < SmartPushButton.SweepFrames; i++)
        {
            n.Drawn();
            Frame();
            if (n.Dirty) drawn++;
        }
        Assert.That(drawn, Is.InRange(SmartPushButton.SweepSeen - 1, SmartPushButton.SweepSeen + 2), "the light crosses the button in half of the time");
        r.C.RemovePush(1);
        n.Drawn();
        for (int i = 0; i < 200; i++) Frame();
        Assert.That(n.Dirty, Is.False, "an empty strip");
    }
}
