using Ms2.Avm2.Flash;
using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The HUD / system / guide / notice movies of the gd510 bundle, each run by its own ActionScript (needs MS2_DATA).</summary>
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
}
