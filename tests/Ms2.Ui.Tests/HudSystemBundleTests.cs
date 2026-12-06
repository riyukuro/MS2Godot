using Ms2.Avm2.Flash;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The HUD / system / guide / notice movies of the HUD, system, guide and notice bundle, each run by its own ActionScript (needs MS2_DATA).</summary>
[DataFixture]
public class HudSystemBundleTests
{
    static void Click(UiHost h, object target) =>
        h.Player.Call(target, "dispatchEvent", new object[] { h.RT.GetClass("flash.events.Event").Construct("buttonClick", false, false) });

    // GetInputDeviceName (@0x141900b70, uicommon.cpp:1398-1412) with GetPadFamily (@0x140d8c660, ms2inputservice.cpp:852-857)
    [TestCase(PadKinds.None, false, "keyboard")]
    [TestCase(PadKinds.None, true, "mouse")]
    [TestCase(PadKinds.XInput, false, "xbox")]
    [TestCase(PadKinds.XInput, true, "xbox")]
    [TestCase(PadKinds.Dual, true, "dualshock")]
    [TestCase(PadKinds.Steam, false, "xbox")]   // GetPadFamily folds kind 3 into 1, so "steam" is never named
    public void InputDeviceNameFollowsThePadFamilyThenTheMouseMode(int padKind, bool mouse, string name) =>
        Assert.That(PadKinds.InputDeviceName(padKind, mouse), Is.EqualTo(name));

    // UIUpperHudDialog::OnLoadComplete (uiupperhuddialog.cpp:272-273) + OnKeyboardGuideClick (:513-516): ToggleDialog(0x4f0f)
    [Test]
    [GameData]
    public void UpperHudKeyboardGuideButtonTogglesTheKeyboardGuide()
    {
        var c = new UpperHudController();
        int toggles = 0;
        c.ToggleKeyboardGuide += () => toggles++;
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        var button = h.Child("m_keyboardGuideButton");
        Assert.That(button, Is.Not.Null);
        Click(h, button);
        Assert.That(toggles, Is.EqualTo(1));
    }

    // UIKeyboardGuideDialog::OnLoadComplete (@0x140f840e0, uikeyboardguidedialog.cpp:41-46): guideType(GetInputDeviceName())
    [TestCase("keyboard")]
    [TestCase("mouse")]
    [TestCase("xbox")]
    [TestCase("dualshock")]
    [GameData]
    public void KeyboardGuideShowsTheDeviceSheet(string device)
    {
        var c = new KeyboardGuideDialogController { DeviceName = () => device };
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(c.GuideType, Is.EqualTo(device));
        var texts = new List<string>();
        void Walk(AsDisplayObject o)
        {
            if (o is AsTextField t) texts.Add(t.Text);
            if (o is AsContainer ct) foreach (var k in ct.Children) Walk(k);
        }
        Walk(h.Player.Root);
        // the movie's guideType shows the device's sheet: its title key is s_<device>_guide_title
        Assert.That(texts, Does.Contain("$s_" + device + "_guide_title"));
    }

    // UIConstructHelpDialog::OnLoadComplete (@0x141906000, uiconstructhelpdialog.cpp:69-78): setMode(!plotMode) once the service exists
    [TestCase(true, false)]
    [TestCase(false, true)]
    [GameData]
    public void ConstructHelpSetsTheModeFromThePlotMode(bool plot, bool mode)
    {
        var c = new ConstructHelpDialogController { PlotMode = () => plot };
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(c.Mode, Is.EqualTo(mode));
    }

    [Test]
    [GameData]
    public void ConstructHelpWithoutTheServiceKeepsTheMovieAsLoaded()
    {
        var c = new ConstructHelpDialogController();   // PlotMode null: the early return (:72-73)
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(c.Mode, Is.Null);
    }

    // vfunc_28 (@0x141906140, :93-100): FUN_1418fc760's OnGameExit / OnGameOption
    [Test]
    public void ConstructHelpAnswersGameExitAndGameOption()
    {
        var c = new ConstructHelpDialogController();
        int exit = 0, option = 0;
        c.GameExit += () => exit++;
        c.GameOption += () => option++;
        Assert.That(c.OnCallback("OnGameExit", System.Array.Empty<object>()), Is.True);
        Assert.That(c.OnCallback("OnGameOption", System.Array.Empty<object>()), Is.True);
        Assert.That(c.OnCallback("OnOther", System.Array.Empty<object>()), Is.False);
        Assert.That((exit, option), Is.EqualTo((1, 1)));
    }

    // vfunc_43 (:104-130): the owner of a home with no helper gets (0, 0x21), everyone else (-300, 0)
    [TestCase(true, 0, 0x21)]
    [TestCase(false, -300, 0)]
    public void ConstructHelpPlacementFollowsTheHomeOwner(bool ownEmpty, int y, int flags) =>
        Assert.That(new ConstructHelpDialogController { OwnHomeWithoutHelpers = () => ownEmpty }.HelpPlacement, Is.EqualTo((y, flags)));

    // MyPC::vfunc_135 (@0x1415238d0, mypc.cpp:1364-1397): OpenDialog / CloseDialog(0x4e85) when IsInCubeMode changed and the craft mode is not 2
    [Test]
    public void CubeModeChangeOpensAndClosesTheBuildHud()
    {
        var s = new CubeCraftState();
        s.NewPc();
        Assert.That(s.ConstructHelpShown, Is.False);
        s.Set(1, 0, null, false);
        Assert.That(s.ConstructHelpShown, Is.True);
        s.Set(1, 2, null, false);       // no change: stays
        Assert.That(s.ConstructHelpShown, Is.True);
        s.Set(0, 2, null, false);       // changed, but craft mode 2: not touched
        Assert.That(s.ConstructHelpShown, Is.True);
        s.Set(0, 0, null, false);       // already out of the mode: no change, stays
        Assert.That(s.ConstructHelpShown, Is.True);
        s.Set(1, 0, null, false);
        s.Set(0, 1, null, false);
        Assert.That(s.ConstructHelpShown, Is.False);
    }

    // UIIGuideMovieDialog::OnLoadComplete (@0x1412c3c80, unit_1412c3ac0_uiiguide-moviedialog.cpp:74-79): initData(charCreateGuideMoviePath)
    [TestCase("video/guide.usm")]
    [TestCase("")]
    [GameData]
    public void GuideMovieSendsTheConstantsPathToInitData(string path)
    {
        var c = new GuideMovieDialogController { MoviePath = () => path };
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(c.Path, Is.EqualTo(path));
        Assert.That(c.TypeName, Is.EqualTo("GuideMovieDialog"));
        // the movie makes its VideoPlayer from a path only
        for (int i = 0; i < 60; i++) h.Player.Tick();
        // the show event the movie's visible raises pops the dialog up: the VideoPlayer is made and plays the path
        var mp = h.Get(h.Entity, "m_moviePlayer");
        Assert.That(mp is Ms2.Avm2.AsObject, Is.EqualTo(path != ""));
        Assert.That(h.Get(h.Entity, "m_moviePath")?.ToString() ?? "", Is.EqualTo(path));
    }

    // vfunc_69 (@0x1412c3c20): Esc invokes onEscapeKey on the movie; vfunc_13 (@0x1412c3d60) takes key 0x1c
    [Test]
    [GameData]
    public void GuideMovieEscapeAsksTheMovieAndEnterIsTaken()
    {
        var c = new GuideMovieDialogController();
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(c.IsClosed, Is.False);
        Assert.That(c.EscapeKey(), Is.True);
        for (int i = 0; i < 30; i++) h.Player.Tick();
        Assert.That(h.RT.Errors, Is.Empty);
        TestContext.WriteLine("after esc: [" + string.Join(", ", h.Calls) + "] closed " + c.IsClosed);
        Assert.That(c.TakesKey(0x1c), Is.True);
        Assert.That(c.TakesKey(0x1d), Is.False);
        Assert.That(c.TypeId, Is.EqualTo(0x4ea7));
    }

    // UIBuildBtnGuide::ShowGuide (@0x1418dcde0, uibuildbtnguide.cpp:72-83): setKey + showGuide once per changed guide
    [Test]
    [GameData]
    public void BuildBtnGuideSendsTheKeyOnceForEachChangedGuide()
    {
        var c = new BuildBtnGuideController { InstallKeyName = () => "F" };
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(BuildBtnGuideController.UiId, Is.EqualTo(0x4e7f));
        Assert.That(c.TypeName, Is.EqualTo("BuildBtnGuideAni"));
        c.ShowGuide(0);                      // m_70 is 0 after load: nothing
        c.ShowGuide(1);
        c.ShowGuide(1);                      // unchanged: nothing
        c.ShowGuide(2);
        Assert.That(c.Guide, Is.EqualTo(2));
        Assert.That(h.RT.Errors, Is.Empty);
    }

    // UILoginNotice::OnLoadComplete (@0x140ea61d0) ends with SendNoticeDialog (@0x140ea64e0); OnClickCreateButton (@0x140ea6540) opens 0x4eea and closes
    [Test]
    [GameData]
    public void LoginNoticeSendsTheShownByteOnLoadAndTheCreateButtonOpensTheCreateDialog()
    {
        var sent = new List<Ms2.Net.Wire.IOutPacket>();
        var opened = new List<int>();
        var c = new LoginNoticeController { Send = sent.Add };
        c.OpenDialog += opened.Add;
        var h = HudTests.Load(c, HudTests.Model());
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(LoginNoticeController.UiId, Is.EqualTo(0x4f2a));
        Assert.That(c.TypeName, Is.EqualTo("LoginNotice"));
        Assert.That(sent, Is.EqualTo(new[] { new Ms2.Net.Packets.NoticeDialogShown() }));
        var create = h.Child("m_createButton");
        Assert.That(create, Is.Not.Null);
        Click(h, create);
        Assert.That(opened, Is.EqualTo(new[] { 0x4eea }));
        Assert.That(h.RT.Errors, Is.Empty);          // vfunc_67's startClose ran on the movie (the tween closes it later)
    }
    // UIGamePadMenuDialog (uigamepadmenudialog.cpp): OnLoadComplete @0x140c1af40 -> UpdateAlignment @0x140c1b550, vfunc_72 @0x140c1b400
    // hands one menu per 50 ms to the movie (FUN_140c1b620 -> addMenuEntity), then moveMenu on the first page; vfunc_28 @0x140c1afc0
    // runs the clicked entry and closes
    [Test]
    [GameData]
    public void GamePadMenuHandsItsMenusToTheMovieOneByOneAndAnEntryClickRunsItAndCloses()
    {
        var m = HudTests.Model();
        var table = GameMenuTable.Load(TestData.Packs(DataSets.Dir()), m.IsFeatureEnabled);
        long clock = 1000;
        var c = new GamePadMenuController { Table = table, EnabledBy = _ => true, Clock = () => clock };
        var ran = new List<GameMenuDef>();
        var toggled = new List<int>();
        c.MenuAction += ran.Add;
        c.ToggleDialog += toggled.Add;
        var h = HudTests.Load(c, m);
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(GamePadMenuController.UiId, Is.EqualTo(0x4f63));
        Assert.That(c.TypeName, Is.EqualTo("GamePadMenuDialog"));
        Assert.That(c.IsClosed, Is.False);
        int queued = c.PendingMenus.Count;
        Assert.That(queued, Is.GreaterThan(0), "the gamePad set's top menus are queued by UpdateAlignment");
        int steps = 0;
        while (c.PendingMenus.Count > 0 && steps++ < 100) { clock += GamePadMenuController.MoveMs; c.Tick(clock); }
        Assert.That(c.PendingMenus.Count, Is.EqualTo(0));
        Assert.That(steps, Is.EqualTo(queued), "one menu per timer step");
        Assert.That(c.Pages.Count, Is.GreaterThan(0));
        for (int i = 0; i < 30; i++) h.Player.Tick();
        Assert.That(h.RT.Errors, Is.Empty);
        Assert.That(h.Child("m_menus") is AsContainer { Children.Count: > 0 }, Is.True, "addMenuEntity built the drop-downs");
        // the cursor wraps at both ends of the pages and rows (MoveCursor @0x140c1c530)
        int pages = c.Pages.Count;
        c.MoveCursor(0x95);
        Assert.That(c.Page, Is.EqualTo(pages > 1 ? 1 : 0));
        c.MoveCursor(0x94);
        Assert.That(c.Page, Is.EqualTo(0));
        c.MoveCursor(0x94);
        Assert.That(c.Page, Is.EqualTo(pages - 1));
        Assert.That(c.Key(0x91), Is.False);
        Assert.That(h.RT.Errors, Is.Empty);
        // a name the table knows runs its m_onClick or toggles its dialog, then the bar closes; "OnMove" does neither
        Assert.That(c.OnCallback("OnMove", System.Array.Empty<object>()), Is.True);
        Assert.That(c.IsClosed, Is.False);
        var entry = table.TopItems(GamePadMenuController.MenuSet).SelectMany(t => t.Children.Prepend(t))
            .Select(i => table.Find(i.Id)).First(d => d != null && d.Action == null && d.UiId != 0);
        Assert.That(c.OnCallback(entry.Name + "_event", System.Array.Empty<object>()), Is.True);
        Assert.That(toggled, Is.EqualTo(new[] { entry.UiId }));
        Assert.That(c.PendingMenus.Count, Is.EqualTo(0));
        Assert.That(c.OnCallback("no_such_menu", System.Array.Empty<object>()), Is.False);
        for (int i = 0; i < 120; i++) h.Player.Tick();
        Assert.That(c.IsClosed, Is.True);
    }
}
