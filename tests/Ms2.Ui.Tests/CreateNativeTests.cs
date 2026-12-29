using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The look page of the creation as the engine draws it, on the desktop and on a phone, with a stand-in for the character
/// (the real one is made of models): what a press reports, once, and that every part can be reached (needs MS2_DATA).</summary>
[NonParallelizable]
[DataFixture]
public class CreateNativeTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static GameTables Tables => tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    /// <summary>Answers as the page's controller does: a category brings its items, an item its colours and what can be changed at it.</summary>
    sealed class Character : UiController
    {
        public CreateView View;
        public readonly List<string> Told = new();
        public int Items = 15, Colors = 20, Sizes = 2, Places = 11;
        readonly int[] worn = new int[CreateView.Categories];
        int category, color;
        public override string Movie => "uicharactercreatedialog";
        protected override string EntityMethod => "";
        public override AsObject FindEntity() => View.Open(Host);
        public override bool CoversStage => View.CoversStage;
        protected override bool AlignEntity(double w, double h)
        {
            if (View.CoversStage) return true;
            double r = CreateWindow.Scale(w, h);
            Host.Set(Host.Entity, "scaleX", r);
            Host.Set(Host.Entity, "scaleY", r);
            Host.Set(Host.Entity, "x", 0.0);
            Host.Set(Host.Entity, "y", 0.0);
            View.SetStage(w / r, h / r);
            return true;
        }
        public override void OnLoadComplete()
        {
            View.Fill(0, "<font size='24'>Bigleaf</font><font size='16'> | CH.1</font>", "");
            for (int c = 0; c < worn.Length; c++) { worn[c] = Id(c, 0); Line(c); }
            View.Start(0);
            Host.Invoke(Host.Entity, "startOpen");
        }
        static int Id(int c, int i) => (c + 1) * 1000 + i;
        void Line(int c) => View.SetLine(c, new CreateLine(worn[c], c == CreateView.Skin ? "" : "A rather long name of a thing to wear " + worn[c], c == 1 ? null : 0xff8040u));
        public override bool OnCallback(string name, object[] args)
        {
            string said = string.Join(" ", args.Select(a => Convert.ToString(a, CultureInfo.InvariantCulture)));
            Told.Add((name + " " + said).Trim());
            switch (name)
            {
                case CreateView.CategoryCall:
                    category = Convert.ToInt32(args[1], CultureInfo.InvariantCulture);
                    if (category != CreateView.Skin) View.SetItems(category, Enumerable.Range(0, Items).Select(i => new CreationItem(Id(category, i), "Thing " + i, "", i % 2 == 1, 0, i > 9)).ToList());
                    else View.SetColors(Enumerable.Range(0, Colors).Select(i => (uint)(i * 0x0a0b0c)).ToList(), color);
                    break;
                case CreateView.ItemCall:
                    int id = int.Parse((string)args[0], CultureInfo.InvariantCulture);
                    worn[category] = id;
                    Line(category);
                    View.SetColors(Enumerable.Range(0, Colors).Select(i => (uint)(i * 0x0a0b0c)).ToList(), color);
                    View.SetCustom(id % 2 == 0 ? null : new CreateCustom
                    {
                        Name = "Thing", Movie = "", Degree = 90, Picked = 0, Positions = Enumerable.Range(0, Places).Select(_ => "").ToList(),
                        Sizes = Enumerable.Range(0, Sizes).Select(i => new CreateSize(i, 1, 0.5, 1.5, "$s_charcreate_front_hair")).ToList(),
                    });
                    break;
                case CreateView.GenderCall: View.NewCharacter(Convert.ToInt32(args[0], CultureInfo.InvariantCulture)); View.ShowAgain(); break;
                case CreateView.RandomCall: View.NewCharacter(View.Gender); View.ShowAgain(); break;
                case CreateView.CreateCall: View.SetBusy(true); break;
                case CreateView.BackCall: View.SetLeaving(); break;
                case "onEndClose" or "OnEndClose": Told.Add("gone"); break;
            }
            return true;
        }
        public int Count(string call) => Told.Count(t => t.StartsWith(call, StringComparison.Ordinal));
    }

    sealed class Rig
    {
        public readonly Character C = new();
        public readonly WindowHand<PhoneCreateWindow, PhoneCreateHost> Hand;
        readonly bool phone;
        public Rig(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            this.phone = phone;
            C.View = new CreateView();
            Hand = new(C, new UiModel(Tables), phone,
                () => { var h = new CreateWindowHost(C.Movie, C.View, static () => { }); return (h, h.Window); },
                kit => { var (h, p) = PhoneCreateWindow.For(C.Movie, C.View, static () => { }, kit); return ((PhoneCreateWindow)p, (PhoneCreateHost)h); },
                screen, text, PhoneCreateWindow.LayoutWidth);
            Hand.Run(1);
        }
        public void Press(string part, CreateSpot spot, int index = 0)
        {
            if (phone) Hand.Tap(part); else Hand.Click(spot, index);
            Hand.Run(0.5);
        }
    }

    [Test]
    [GameData]
    public void EveryLookIsReachedAndReportedOnce([Values] bool phone)
    {
        var r = new Rig(phone);
        var v = r.C.View;
        for (int sex = 1; sex >= 0; sex--)
        {
            r.C.Told.Clear();
            r.Press(sex == 0 ? "male" : "female", sex == 0 ? CreateSpot.Male : CreateSpot.Female);
            Assert.That(v.Gender, Is.EqualTo(sex));
            Assert.That(r.C.Count(CreateView.GenderCall), Is.EqualTo(1));
            for (int c = CreateView.Categories - 1; c >= 0; c--)
            {
                if (v.Category != c) r.Press("category " + c, CreateSpot.Category, c);
                Assert.That(v.Category, Is.EqualTo(c));
                Assert.That(v.Items, Has.Count.EqualTo(c == CreateView.Skin ? 0 : 15));
                for (int i = 0; i < v.Items.Count; i++)
                {
                    if (v.Chosen == i) continue;
                    r.C.Told.Clear();
                    r.Press("item " + i, CreateSpot.Item, i);
                    Assert.That(v.Chosen, Is.EqualTo(i), $"category {c} item {i}");
                    Assert.That(r.C.Told, Is.EqualTo(new[] { CreateView.ItemCall + " " + v.Items[i].Id }));
                }
                for (int i = 0; i < v.Colors.Count; i++)
                {
                    if (v.ChosenColor == i) continue;
                    r.C.Told.Clear();
                    r.Press("color " + i, CreateSpot.Color, i);
                    Assert.That(r.C.Told, Is.EqualTo(new[] { CreateView.ColorCall + " " + i }), $"category {c} colour {i}");
                }
            }
        }
    }

    [Test]
    [GameData]
    public void TheItemIsChangedAtItsPlacesAndSliders([Values] bool phone)
    {
        var r = new Rig(phone);
        var v = r.C.View;
        r.Press("item 1", CreateSpot.Item, 1);
        Assert.That(v.Custom, Is.Not.Null);
        Assert.That(v.Custom!.Sliders, Is.EqualTo(3));
        for (int i = 1; i < v.Custom!.Positions.Count; i++)
        {
            r.C.Told.Clear();
            r.Press("place " + i, CreateSpot.Position, i);
            Assert.That(r.C.Told, Is.EqualTo(new[] { CreateCustom.PositionCall + " " + i }));
        }
        for (int i = 0; i < v.Custom!.Sliders; i++)
        {
            r.C.Told.Clear();
            v.Custom!.Slide(i, 0);
            v.Custom!.Slide(i, 0);
            Assert.That(r.C.Told, Has.Count.EqualTo(1), "the same value is not told again");
            Assert.That(v.Custom!.ShareOf(i), Is.Zero);
            v.Custom!.Slide(i, 1);
            Assert.That(v.Custom!.ShareOf(i), Is.EqualTo(1));
        }
        r.Press("item 2", CreateSpot.Item, 2);
        Assert.That(v.Custom, Is.Null, "an item without anything to change closes the panel");
    }

    [Test]
    [GameData]
    public void ARequestIsSentOnceAndARefusalLetsThePlayerGoOn([Values] bool phone)
    {
        var r = new Rig(phone);
        var v = r.C.View;
        r.C.Told.Clear();
        r.Press("create", CreateSpot.Create);
        // everything pressed while the request is out
        v.Create(); v.Random(); v.Leave(); v.PickGender(1); v.Pick(3); v.PickColor(3); v.Open(4); v.Guide();
        Assert.That(v.Step(1), Is.False);
        r.Hand.Run(0.5);
        Assert.That(r.C.Told, Is.EqualTo(new[] { CreateView.CreateCall }));
        v.SetBusy(false);       // refused
        r.Hand.Run(0.5);
        r.Press("item 3", CreateSpot.Item, 3);
        Assert.That(v.Chosen, Is.EqualTo(3));
        r.C.Told.Clear();
        r.Press("create", CreateSpot.Create);
        v.SetBusy(false);
        r.Hand.Run(0.5);
        r.Press("back", CreateSpot.Back);
        v.Leave(); v.Create();
        Assert.That(r.C.Told, Is.EqualTo(new[] { CreateView.CreateCall, CreateView.BackCall }));
    }

    [Test]
    [GameData]
    public void ThePageFitsEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, BoardHand.Screens[screen], text);
        for (int c = 0; c < CreateView.Categories; c++)
        {
            r.C.View.Open(c);
            for (int i = 0; i < (c == CreateView.Skin ? 1 : 2); i++)
            {
                r.C.View.Pick(i);
                r.Hand.Run(0.1);
                r.Hand.PartsFit($"category {c} item {i}");
            }
        }
        r.Hand.RestsForNothing();
    }

    /// <summary>The movies of the lobby are as high as 1200 of the stage; a taller one draws them larger (LobbyDialog.applyScale).</summary>
    [TestCase(1920, 1080, 1.0)]
    [TestCase(1920, 1200, 1.0)]
    [TestCase(3440, 1440, 1.2)]
    [TestCase(3840, 2160, 1.8)]
    public void ATallStageDrawsThePageLarger(int wide, int high, double scale) => Assert.That(CreateWindow.Scale(wide, high), Is.EqualTo(scale).Within(1e-9));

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
        var c = new Character { View = new CreateView() };
        var w = new CreateWindow(c.View);
        double scale = CreateWindow.Scale(wide, high);
        c.View.SetStage(wide / scale, high / scale);
        c.View.SetItems(0, Enumerable.Range(0, 15).Select(i => new CreationItem(i + 1, "", "", true)).ToList());
        for (int category = 0; category < CreateView.Categories; category++)
        {
            c.View.Open(category);
            c.View.SetItems(category, category == CreateView.Skin ? [] : Enumerable.Range(0, 15).Select(i => new CreationItem(i + 1, "", "", true)).ToList());
            c.View.SetColors(Enumerable.Range(0, 20).Select(i => (uint)i).ToList(), 0);
            c.View.SetCustom(new CreateCustom { Degree = 0, Positions = Enumerable.Repeat("", 11).ToList(), Sizes = [new(0, 1, 0, 2, ""), new(1, 1, 0, 2, "")] });
            w.Relay(PlacedMarks.All);
            var places = Enumerable.Range(0, w.Places.Count).Select(i => w.Places[i]).Where(p => p.Part >= (int)CreateSpot.Category).ToList();
            Assert.That(places, Has.Count.GreaterThan(40));
            for (int i = 0; i < places.Count; i++)
            {
                var a = places[i];
                Assert.That(a.X >= 0 && a.Y >= 0 && a.X + a.Width <= w.Width && a.Y + a.Height <= w.Height, $"{(CreateSpot)a.Part} {a.Index} at {a.X} {a.Y} of {w.Width}x{w.Height}");
                for (int k = 0; k < i; k++)
                {
                    var b = places[k];
                    Assert.That(a.X >= b.X + b.Width || b.X >= a.X + a.Width || a.Y >= b.Y + b.Height || b.Y >= a.Y + a.Height, $"{(CreateSpot)a.Part} {a.Index} over {(CreateSpot)b.Part} {b.Index}");
                }
            }
        }
    }

    [Test]
    [GameData]
    public void AGamepadReachesEveryPart()
    {
        var r = new Rig(false);
        r.Press("item 1", CreateSpot.Item, 1);
        r.Hand.PadReachesAll();
        r.Hand.RestsForNothing();
    }
}
