using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The menu over a house as the engine draws it, over the real controller: which tools the owner, a guest and a guest who may build
/// have, and what each press asks for (needs MS2_DATA).</summary>
[DataFixture]
public class HomeMenuWindowTests
{
    sealed class Rig
    {
        public readonly HomeMenuDialogTests.Host Env = new() { CanChange = true };
        public readonly List<string> Notices = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly HomeMenuDialogController C;
        public readonly ProgressHand Hand;
        public HomeMenuWindow Pc => (HomeMenuWindow)Hand.Pc;

        public Rig(Action<HomeMenuDialogTests.Host> with = null)
        {
            with?.Invoke(Env);
            C = new HomeMenuDialogController(Env) { SystemNotice = Notices.Add, ShowBox = Boxes.Add, CommonText = id => "c" + id.ToString("x"), Str = k => k };
            Hand = new ProgressHand(C, ProgressData.Of.Model(50), false, () => { var h = new HomeMenuWindowHost(C); return (h, h.Window); }, null);
            Env.Log.Clear();
        }

        public string[] Tools => Pc.View.Items.Select(i => i.Tool.Button).ToArray();
        public void Press(string button) => Hand.Click(HomeMenuSpot.Tool, HomeMenuWindow.HitOf(button).Index);
        public bool Lit(string button) => Hand.Lit(HomeMenuSpot.Tool, HomeMenuWindow.HitOf(button).Index);
        public bool On(string button) => Pc.Chosen(HomeMenuWindow.HitOf(button));
        public string Log() { string all = string.Join(", ", Env.Log); Env.Log.Clear(); return all; }
    }

    [GameData]
    [Test]
    public void EachViewerHasTheirOwnTools()
    {
        foreach (var (who, with) in new (string, Action<HomeMenuDialogTests.Host>)[]
        {
            ("the owner", _ => { }), ("the owner who builds", h => h.InCubeMode = true), ("the planner", h => h.PlotMode = 1), ("the planner who builds", h => (h.PlotMode, h.InCubeMode) = (1, true)),
            ("the blueprint", h => h.PlotMode = 3), ("the blueprint, building", h => (h.PlotMode, h.InCubeMode) = (3, true)), ("a guest", h => h.OwnsHome = false),
            ("a guest who builds", h => (h.OwnsHome, h.InCubeMode, h.InOwnersHouse) = (false, true, true)),
        })
        {
            var r = new Rig(with);
            Assert.That(r.Tools, Is.EqualTo(HomeMenuDialogController.ToolsOf(r.C.GetStateFrameName()).Select(t => t.Button)), who);
            Assert.That(r.Pc.Places.Count, Is.EqualTo(r.Tools.Length), who);
            for (int i = 0; i < r.Pc.Places.Count; i++) if (r.Pc.Places[i] is var p) Assert.That(p.X >= 0 && p.X + p.Width <= r.Pc.Width && p.Y >= 0 && p.Y + p.Height <= r.Pc.Height, Is.True, $"{who}: {p.Index} is inside");
        }
        Assert.That(new Rig(h => h.OwnsHome = false).Tools, Is.EqualTo(new[] { "m_freeCamera", "m_screenshot" }), "a guest changes nothing");
        Assert.That(new Rig(h => (h.OwnsHome, h.InCubeMode) = (false, true)).Tools, Is.EqualTo(new[] { "m_craftMode", "m_screenshot" }), "a guest who builds can stop");
    }

    [GameData]
    [Test]
    public void EachPressAsksForItsThing()
    {
        var r = new Rig(h => h.PlotMode = 0);
        foreach (var (button, asks) in new[]
        {
            ("m_designSave", "slots save"), ("m_designLoad", "slots load"), ("m_homePriority", "toggle 4f26"), ("m_homeAttribute", "toggle 4f7a"), ("m_screenshot", "screenshot"), ("m_blueprintShop", "market 3 cc"),
        })
        {
            r.Press(button);
            Assert.That(r.Log(), Is.EqualTo(asks), button);
        }
        r.Press("m_homeDemolish");
        Assert.That((r.Boxes.Count, r.Env.Log), Is.EqualTo((1, new List<string>())), "clearing the house is asked first");
        Assert.That(r.Notices, Is.Empty);
    }

    [GameData]
    [Test]
    public void WhatIsOnShowsAndWhatCannotBeUsedDoesNothing()
    {
        var r = new Rig(h => (h.PlotMode, h.Shop) = (1, false));
        Assert.That((r.On("m_designMode"), r.On("m_craftMode"), r.On("m_blueprintMode")), Is.EqualTo((true, false, false)));
        Assert.That((r.Lit("m_designMode"), r.Lit("m_blueprintMode"), r.Lit("m_blueprintShop")), Is.EqualTo((true, false, false)));
        r.Press("m_blueprintMode");
        r.Press("m_blueprintShop");
        Assert.That((r.Log(), r.Boxes.Count, r.Notices.Count), Is.EqualTo(("", 0, 0)));
        r.Pc.TakeMarks();
        r.C.UpdateButtons();
        Assert.That(r.Pc.Dirty, Is.False, "the same again draws nothing");
        r.Env.Shop = true;
        r.Hand.Redraws("the shop is open", r.C.UpdateButtons);
        Assert.That(r.Lit("m_blueprintShop"), Is.True);
    }

    [GameData]
    [Test]
    public void ItStaysInTheMiddleWhenItsToolsChange()
    {
        var r = new Rig();
        void Middle(string when)
        {
            var e = r.Hand.PcHost.Entity;
            Assert.That(e.x + r.Pc.Width / 2, Is.EqualTo(960).Within(.51), when);
            Assert.That(e.y, Is.EqualTo((double)HomeResizeDialogController.AlignY), when);
        }
        Middle("the owner's");
        double wide = r.Pc.Width;
        r.Env.InCubeMode = true;
        r.Hand.Redraws("the build mode", () => r.C.Refresh(true));
        Assert.That(r.Pc.Width, Is.EqualTo(wide - HomeMenuWindow.Step), "without the camera");
        Middle("while building");
        Assert.That(r.Env.Log, Does.Contain("camera False"));
        r.Hand.StaysWhole(0, () => r.Pc.View.Fit, HomeMenuSpot.Tool);
    }

    [GameData]
    [Test]
    public void AnotherFormKeepsTheFlyingCamera()
    {
        var r = new Rig();
        r.Press("m_freeCamera");
        Assert.That((r.C.FreeCamera, r.Log()), Is.EqualTo((true, "camera True")));
        r.C.InOtherForm(() => r.Hand.Switch(false));
        Assert.That(r.C.FreeCamera, Is.True);
        r.Log();
        r.Press("m_freeCamera");
        Assert.That((r.C.FreeCamera, r.Log()), Is.EqualTo((false, "camera False")), "one press ends it");
        r.Hand.Close();
        Assert.DoesNotThrow(() => { r.C.UpdateButtons(); r.C.Refresh(false); }, "late news of a closed menu");
        Assert.That(r.C.Native, Is.Null);
    }

    [GameData]
    [Test]
    public void AGamepadReachesEveryTool() => new Rig().Hand.PadReachesAll();
}
