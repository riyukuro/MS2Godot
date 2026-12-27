using System.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The item preview drawn without its movie, on the desktop and on the phone.</summary>
[DataFixture]
public class ItemPreviewDrawnTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    const uint Skin0 = 0xFF102030, Skin1 = 0xFF405060;

    sealed class Rig
    {
        public readonly ItemPreviewController C;
        public readonly UiModel Model;
        public readonly List<string> Figure = new();
        public PreviewWindowHost Pc;
        public PhonePreviewHost Page;
        public UiHost Host;
        public double Clock;
        readonly MovieSource src;
        readonly PhoneScreen? screen;
        readonly double text;

        public Rig(BoardLook look, Func<ItemData, bool> which, PhoneScreen? screen = null, double text = 1, int arg = 1)
        {
            (this.screen, this.text) = (screen, text);
            var packs = new PackSet(DataSets.Dir());
            src = TestData.Movies(packs);
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            (Model.Player.Gender, Model.Player.JobGroup) = (0, 10);
            var data = ItemSweep.All(packs, Model.Tables.Items).First(d => d.DoNotPreview == 0 && which(d));
            C = new ItemPreviewController { PlayerSkinColor = () => (Skin0, Skin1) };
            Assert.That(C.Open(Model, Item.Create(Model.Tables.Items, data.Id, 1), arg), Is.True);
            if (C.AvatarControl is { } figure)
            {
                figure.PoseChanged += pose => Figure.Add("pose " + pose);
                figure.SkinColorChanged += (a, b) => Figure.Add($"skin {a:X} {b:X}");
                figure.Zoom += nearer => Figure.Add(nearer ? "nearer" : "farther");
            }
            Load(look);
        }

        public void Load(BoardLook look)
        {
            (Pc, Page, C.Native) = (null, null, null);
            Player p;
            if (look == BoardLook.Desktop) p = (Pc = new PreviewWindowHost(C)).Player;
            else if (look == BoardLook.Phone)
            {
                p = (Page = new PhonePreviewHost(C, new PhonePreviewWindow(PhoneHand.KitOf(screen, text), (name, args) => C.OnCallback(name, args)))).Player;
                Page.Window.Clock = () => Clock;
            }
            else p = src.Open(C.Movie, r => r.Budget = 20_000_000).Player;
            (p.StageW, p.StageH) = (1280, 720);
            p.Translate = k => k.TrimStart('$');
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True);
            for (int i = 0; i < 5; i++) p.Tick();
            Page?.Window.Settle();
        }

        public void Switch(BoardLook look)
        {
            Host.Unload();
            Pc?.Release();
            Page?.Release();
            Load(look);
        }

        public PreviewBoard Board => Pc?.Window.Board ?? Page.Window.Board;

        public void Tap(string part)
        {
            var w = Page.Window;
            Clock += 1;
            var b = (w.Materials.Find(part) ?? w.Items.Find(part)).Box;
            w.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
            Clock += 0.05;
            w.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
            w.Advance(0.02);
            w.Settle();
        }

        public void Pose(int i) { if (Pc != null) RewardHand.Click(Pc.Window, new(RewardPart.Button, i)); else Tap("pose " + i); }
        public void Skin(int i) { if (Pc != null) RewardHand.Click(Pc.Window, new(RewardPart.Tile, i)); else Tap("skin " + i); }

        /// <summary>The figure is held and drawn sideways.</summary>
        public void Drag(double by, bool right = true)
        {
            if (Pc != null)
            {
                const double x = 230, y = 300;
                if (right) Pc.Window.RightDown(x, y); else Pc.Window.MouseDown(x, y);
                Pc.Window.MouseMove(x + by, y);
                if (right) Pc.Window.RightUp(x + by, y); else Pc.Window.MouseUp(x + by, y);
                return;
            }
            var w = Page.Window;
            var f = w.Figure;
            double at = f.X + f.W / 2.0, down = f.Y + f.H / 2.0;
            Clock += 1;
            w.MouseDown(at, down);
            w.MouseMove(at + by, down);
            w.MouseUp(at + by, down, false);
            w.Advance(0.02);
        }
    }

    static bool OtherGender(ItemData d) => d.IsEquip && !d.IsGenderAllowed(0) && d.IsGenderAllowed(1);

    [GameData]
    [Test]
    public void AFigureOfTheOtherGenderHasPosesAndSkinColours([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, OtherGender);
        var rows = r.Model.Tables.ColorPalettes.Rows(10000);
        Assert.That((r.Board.Figure, r.Board.Poses, r.Board.Pose, r.Board.Skin), Is.EqualTo((true, true, 0, 0)));
        Assert.That(r.Board.Skins, Has.Count.EqualTo(rows.Count + 1));
        Assert.That(r.Board.Skins[^1], Is.EqualTo(new ItemPreviewController.SkinChoice(Skin0, Skin1, Skin0)), "the player's own is the last");
        r.Pose(2);
        r.Pose(2);
        r.Skin(rows.Count);
        r.Skin(rows.Count);
        r.Skin(0);
        Assert.That(r.Figure, Is.EqualTo(new[] { "pose 2", $"skin {Skin0:X} {Skin1:X}", $"skin {rows[0].Ch0:X} {rows[0].Ch2:X}" }), "one press, one change");
        Assert.That((r.Board.Pose, r.Board.Skin), Is.EqualTo((2, 0)));
    }

    [GameData]
    [Test]
    public void TheMovieGetsTheSameSkinColours()
    {
        var r = new Rig(BoardLook.Movie, OtherGender);
        var list = r.Host.Get(r.Host.Child("m_skinColorList"), "dataProvider");
        Assert.That(Avm2.Rt.ToInt32(r.Host.Get(list, "length")), Is.EqualTo(r.C.SkinColors.Count).And.GreaterThan(1));
        Assert.That(Avm2.Rt.ToBoolean(r.Host.Get(r.Host.Child("m_skinColorList"), "visible")), Is.True);
        Assert.That(r.Host.RT.Errors, Is.Empty);
        var own = new Rig(BoardLook.Movie, static d => d.IsEquip && d.IsGenderAllowed(0));
        if (!own.C.UseDefaultAvatar) Assert.That(own.C.SkinColors, Is.Empty, "a copy of the player keeps its skin");
    }

    [GameData]
    [Test]
    public void ThePickedPoseAndColourStayInAnotherLook()
    {
        var r = new Rig(BoardLook.Desktop, OtherGender);
        r.Pose(1);
        r.Skin(1);
        float turned = r.C.AvatarControl.Angle.Z;
        r.Figure.Clear();
        r.Switch(BoardLook.Phone);
        Assert.That((r.Board.Pose, r.Board.Skin, r.Figure.Count), Is.EqualTo((1, 1, 0)));
        r.C.Dressed();
        Assert.That(r.Figure, Is.EqualTo(new[] { "pose 1" }), "the new picture's figure takes it, and is not built a second time for its skin");
        Assert.That(r.C.SkinWorn, Is.EqualTo((r.Board.Skins[1].Color0, r.Board.Skins[1].Color1)), "the skin it is built in");
        Assert.That(r.C.AvatarControl.Angle.Z, Is.EqualTo(turned));
        r.Switch(BoardLook.Movie);
        Assert.That(r.Host.RT.Errors, Is.Empty);
        r.Switch(BoardLook.Desktop);
        Assert.That((r.Board.Pose, r.Board.Skin), Is.EqualTo((0, 1)), "the movie began with its first pose");
    }

    [GameData]
    [Test]
    public void WhatWasPickedInTheMovieIsPickedInTheDrawnWindow()
    {
        var r = new Rig(BoardLook.Movie, OtherGender);
        int own = r.C.SkinColors.Count - 1;
        r.C.OnCallback("onAvatarSkinColor", [(double)r.C.SkinColors[own].Color0, (double)r.C.SkinColors[own].Color1]);
        r.C.OnCallback("onAvatarClickPose", [2.0]);
        r.Switch(BoardLook.Desktop);
        Assert.That((r.Board.Pose, r.Board.Skin), Is.EqualTo((2, own)));
        r.Figure.Clear();
        r.C.Dressed();
        Assert.That(r.Figure, Is.EqualTo(new[] { "pose 2" }));
        Assert.That(r.C.SkinWorn, Is.EqualTo((Skin0, Skin1)));
        r.Pose(0);
        Assert.That(r.Figure[^1], Is.EqualTo("pose 0"), "the first pose can be picked again");
    }

    [GameData]
    [Test]
    public void AWindowClosedAsTheMovieLeavesNoSlotOfTheDrawnOne()
    {
        var r = new Rig(BoardLook.Desktop, OtherGender);
        Assert.That(r.Model.ItemSlots, Does.ContainKey(r.C.TypeName));
        r.Switch(BoardLook.Movie);
        r.C.Close();
        Assert.That(r.Model.ItemSlots, Does.Not.ContainKey(r.C.TypeName));
    }

    [GameData]
    [Test]
    public void AClosedPreviewTakesNoPick()
    {
        var r = new Rig(BoardLook.Desktop, OtherGender);
        int other = r.C.Skin == 0 ? 1 : 0;
        int closed = 0;
        r.C.Closed += () => closed++;
        r.Figure.Clear();
        r.C.Close();
        Assert.DoesNotThrow(() => { r.C.PickPose(r.C.Pose == 1 ? 2 : 1); r.C.PickSkin(other); }, "a press while it fades away");
        r.C.OnCallback("onEndClose", []);
        Assert.That(r.C.IsClosed, Is.True);
        other = r.C.Skin == 0 ? 1 : 0;
        var before = (r.C.Pose, r.C.Skin);
        r.Figure.Clear();
        r.C.PickPose(before.Pose == 1 ? 2 : 1);
        r.C.PickSkin(other);
        Assert.That((r.C.Pose, r.C.Skin), Is.EqualTo(before));
        Assert.That(r.Figure, Is.Empty);
        r.C.Close();
        Assert.That(closed, Is.EqualTo(1), "closed a second time");
    }

    [GameData]
    [Test]
    public void TheFigureTurnsAndComesNearer([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look, static d => d.IsEquip && d.IsGenderAllowed(0));
        var figure = r.C.AvatarControl;
        float start = figure.Angle.Z;
        r.Drag(60);
        float once = figure.Angle.Z;
        Assert.That(once, Is.Not.EqualTo(start));
        r.Drag(60);
        Assert.That(AvatarControl.NormalizeAngle(figure.Angle.Z - once), Is.EqualTo(AvatarControl.NormalizeAngle(once - start)).Within(.8f), "the next pull goes on from there");
        if (r.Pc == null)
        {
            Assert.That(r.Page.Window.Counting, Is.False, "nothing runs once the finger is gone");
            r.Tap("nearer"); r.Tap("farther");
        }
        else
        {
            float before = figure.Angle.Z;
            r.Drag(60, right: false);
            Assert.That(figure.Angle.Z, Is.EqualTo(before), "the left button turns nothing");
            r.Pc.Window.Wheel(230, 300, 2); r.Pc.Window.Wheel(230, 300, -1);
        }
        Assert.That(r.Figure, Is.EqualTo(new[] { "nearer", "farther" }));
    }

    [GameData]
    [Test]
    public void EveryKindOfItemShowsWhatItsFigureTakes([ValueSource(nameof(Looks))] BoardLook look)
    {
        var kinds = new (string Name, Func<ItemData, bool> Which, bool Figure, bool Poses)[]
        {
            ("furniture", static d => d.IsInstallItem, true, false), ("pet", static d => d.IsPetItem, true, false), ("mount", static d => d.IsRideItem, true, false),
            ("emotion", static d => d.IsEmotionItem, true, false),
            ("nothing to see", static d => ItemPreviewController.AvatarFor(d) == ItemPreviewController.AvatarKind.None && !d.IsGemItem && !ItemPreviewController.IsPackageItem(d) && string.IsNullOrEmpty(d.FunctionName), false, false),
        };
        foreach (var (name, which, figure, poses) in kinds)
        {
            var r = new Rig(look, which);
            Assert.That((r.Board.Figure, r.Board.Poses), Is.EqualTo((figure, poses)), name);
            Assert.That(r.Board.Slot, Is.EqualTo(r.C.TypeName), name);
            r.C.PickPose(1);
            Assert.That(r.C.Pose, Is.Zero, name + " has no poses to pick");
            if (r.Pc != null) Assert.That(r.Pc.Window.HitTest(230, 300).Part, Is.EqualTo(figure ? RewardPart.Figure : RewardPart.Body), name);
            else Assert.That(r.Page.Window.Figure.Empty, Is.EqualTo(!figure), name);
        }
    }

    [GameData]
    [Test]
    public void TheItemsSlotTellsWhatItIsAndGoesWithTheWindow([ValueSource(nameof(Looks))] BoardLook look, [Values] bool key)
    {
        var r = new Rig(look, OtherGender);
        int closed = 0;
        r.C.Closed += () => closed++;
        var members = new List<(string, object)>();
        Assert.That(RewardWindowHost.Members(r.Host, r.Board.Slot, members), Is.True);
        Assert.That(r.C.GetSlotTooltip(r.Board.Slot), Is.EqualTo(r.C.GetItemTooltip()));
        if (key) r.C.EscapeKey();
        else if (r.Pc != null) RewardHand.Click(r.Pc.Window, new(RewardPart.Close));
        else r.Page.Window.CloseAsked();
        Assert.That((closed, r.C.IsClosed), Is.EqualTo((1, true)));
        Assert.That(r.Model.ItemSlots, Does.Not.ContainKey(r.C.TypeName));
        r.C.PickPose(1); r.C.PickSkin(1);
        Assert.That(r.Figure, Is.Empty, "a closed window changes nothing");
    }

    [GameData]
    [Test]
    public void ThePadReachesTheItemTheColoursAndThePoses()
    {
        var r = new Rig(BoardLook.Desktop, OtherGender);
        var f = PadWalk.On(r.Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)RewardPart.Button, 2), Is.True);
        f.Act(Pad.PadAct.Confirm);
        Assert.That(r.Figure, Is.EqualTo(new[] { "pose 2" }));
        RewardHand.RestCostsNothing(r.Pc.Window);
    }

    [GameData]
    [Test]
    public void ThePhonesPageFitsEveryScreen([Values(1, 1.5, 2)] double text)
    {
        foreach (var screen in BoardHand.Screens)
        {
            var w = new Rig(BoardLook.Phone, OtherGender, screen, text).Page.Window;
            new PhoneHand(w).PartsFit($"{screen.Width} x {screen.Height}, text {text}");
            foreach (string part in new[] { "pose 0", "skin 0", "nearer" })
                Assert.That(w.Materials.Find(part).Box.H, Is.GreaterThanOrEqualTo(w.M.Tap), part);
            Assert.That(w.Figure.W >= w.M.S(500) && w.Figure.H >= w.M.S(700), Is.True, "the figure has room");
        }
    }

    /// <summary>The window is dragged by its title bar and keeps its place in every look.</summary>
    [GameData]
    [Test]
    public void TheBarMovesTheWindow()
    {
        var r = new Rig(BoardLook.Desktop, static d => d.IsPetItem);
        RewardHand.BarKeepsThePlace(r.Pc.Window, () => r.Host, r.C, r.Switch);
    }
}
