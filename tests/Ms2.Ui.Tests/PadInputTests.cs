using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The game pad's key reads (MS2InputService over NiInputGamePad, ms2inputservice.cpp): the stick keys' edges, the combo keys,
/// the modifier gate of the gated reads over DefaultXboxKey.xml's bindings, the left stick's move direction and the cursor mode.
/// </summary>
[DataFixture]
public class PadInputTests
{
    const int L2 = GamePadKeys.L2, R1 = GamePadKeys.R1, L1 = GamePadKeys.L1;
    const int DpadLeft = GamePadKeys.DpadLeft, DpadRight = GamePadKeys.DpadRight, South = GamePadKeys.South;
    const int Select = GamePadKeys.Select, LeftStick = GamePadKeys.LeftStick, RightStick = GamePadKeys.RightStick;

    static uint Bits(params int[] keys)
    {
        uint b = 0;
        foreach (int k in keys) b |= PadInput.ButtonBit(k);
        return b;
    }

    static PadInput Pad(KeyTable keys = null) => new PadInput { Keys = keys };

    static KeyTable XboxKeys()
    {
        var k = new KeyTable(new PackSet(DataSets.Dir()), "en");
        Assert.That(k.LoadDefaultPadKeys(1), Is.True, "DefaultXboxKey.xml");
        return k;
    }

    [TestCase(0f, 0)]
    [TestCase(0.19f, 0)]
    [TestCase(-0.19f, 0)]
    [TestCase(0.5f, 64)]
    [TestCase(1f, 127)]
    [TestCase(-1f, -127)]
    public void AxisValueHasADeadZoneAndTheClientsRange(float godot, int expect) =>
        Assert.That(PadInput.AxisValue(godot), Is.EqualTo(expect));

    [Test]
    public void StickKeyPressNeedsTheStickCentredTheFrameBefore()
    {
        var p = Pad();
        p.Update(true, 0, 0, -60, 0, 0);
        Assert.That(p.IsKeyDown(PadInput.LeftStickUp), Is.True);
        Assert.That(p.WasKeyPressed(PadInput.LeftStickUp), Is.True);
        Assert.That(p.IsKeyDown(PadInput.LeftStickDown), Is.False);
        p.Update(true, 0, 0, -90, 0, 0);
        Assert.That(p.WasKeyPressed(PadInput.LeftStickUp), Is.False, "held");
        p.Update(true, 0, 0, 70, 0, 0);
        Assert.That(p.IsKeyDown(PadInput.LeftStickDown), Is.True);
        Assert.That(p.WasKeyPressed(PadInput.LeftStickDown), Is.False, "the last value was not 0");
        Assert.That(p.WasKeyReleased(PadInput.LeftStickUp), Is.False, "released only to 0");
        p.Update(true, 0, 0, 0, 0, 0);
        Assert.That(p.WasKeyReleased(PadInput.LeftStickDown), Is.True);
        p.Update(true, 0, 0, 0, 0, 50);
        Assert.That(p.WasKeyPressed(PadInput.RightStickDown), Is.True);
        Assert.That(p.WasKeyPressed(PadInput.RightStickUp), Is.False);
    }

    [Test]
    public void ButtonEdgesAndNoPadReadsUp()
    {
        var p = Pad();
        p.Update(true, Bits(South), 0, 0, 0, 0);
        Assert.That(p.WasKeyPressed(South), Is.True);
        p.Update(true, Bits(South), 0, 0, 0, 0);
        Assert.That(p.WasKeyPressed(South), Is.False);
        Assert.That(p.IsKeyDown(South), Is.True);
        p.Update(true, 0, 0, 0, 0, 0);
        Assert.That(p.WasKeyReleased(South), Is.True);
        p.Update(false, Bits(South), 0, 0, 0, 0);
        Assert.That(p.IsKeyDown(South), Is.False);
        Assert.That(p.Present, Is.False);
    }

    [Test]
    public void ComboKeyIsTheSecondKeyPressedWithTheFirstHeld()
    {
        int combo = KeyTable.MakeCombineKey(L2, DpadLeft, 0xf0);
        Assert.That(combo, Is.EqualTo(0xf00603));
        var p = Pad();
        Assert.That(p.IsComboKeyDown(DpadLeft), Is.EqualTo(0), "not a combo");
        p.Update(true, Bits(DpadLeft), 0, 0, 0, 0);
        Assert.That(p.WasComboKeyPressed(combo), Is.EqualTo(-1), "the second without the first");
        p.Update(true, Bits(L2), 0, 0, 0, 0);
        p.Update(true, Bits(L2, DpadLeft), 0, 0, 0, 0);
        Assert.That(p.WasComboKeyPressed(combo), Is.EqualTo(1));
        Assert.That(p.IsComboKeyDown(combo), Is.EqualTo(1));
        p.Update(true, 0, 0, 0, 0, 0);
        Assert.That(p.WasComboKeyReleased(combo), Is.EqualTo(1));
    }

    [Test]
    public void StickSignFlipDropsOneFrame()
    {
        var p = Pad();
        p.Update(true, 0, 80, 0, 0, 0);
        Assert.That(p.StickKeptSign(), Is.True);
        p.Update(true, 0, -80, 0, 0, 0);
        Assert.That(p.StickKeptSign(), Is.False);
        p.Update(true, 0, -80, 0, 0, 0);
        Assert.That(p.StickKeptSign(), Is.True);
    }

    [Test]
    public void LeftStickDirectionIsUnitLengthWithUpForward()
    {
        var p = Pad();
        p.Update(true, 0, 0, 0, 0, 0);
        Assert.That(p.LeftStickMoveDir(out _, out _), Is.False);
        p.Update(true, 0, 0, -127, 0, 0);
        Assert.That(p.LeftStickMoveDir(out float x, out float y), Is.True);
        Assert.That((x, y), Is.EqualTo((0f, 1f)));
        p.Update(true, 0, 60, 60, 0, 0);
        p.LeftStickMoveDir(out x, out y);
        Assert.That(x, Is.EqualTo(0.7071f).Within(1e-3f));
        Assert.That(y, Is.EqualTo(-0.7071f).Within(1e-3f));
        Assert.That(p.LeftStickXPercent, Is.EqualTo(47));   // (int)(60 / 127 * 100)
    }

    [Test]
    public void CursorModeMovesByStickTimesSensitivityAndClicks()
    {
        var p = Pad();
        p.Update(true, Bits(Select), 100, 0, 0, 0);
        var s = p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select);
        Assert.That(s.Toggled && p.CursorMode, Is.True);
        Assert.That(s.Dx, Is.EqualTo(0), "the switch comes after the move");
        p.Update(true, 0, 100, -40, 0, 0);
        s = p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select);
        Assert.That((s.Dx, s.Dy), Is.EqualTo((25, -10)));
        p.Update(true, 0, 100, 0, 0, 0);
        int a = p.TickCursor(0.25f, 0.25f, 0.5f, LeftStick, RightStick, Select).Dx;
        int b = p.TickCursor(0.25f, 0.25f, 0.5f, LeftStick, RightStick, Select).Dx;
        Assert.That(a + b, Is.EqualTo(25), "a frame's fraction is carried");
        p.Update(true, Bits(LeftStick), 0, 0, 0, 0);
        Assert.That(p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select).LeftDown, Is.True);
        p.Update(true, 0, 0, 0, 0, 0);
        Assert.That(p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select).LeftUp, Is.True);
        p.Update(true, Bits(Select), 0, 0, 0, 0);
        s = p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select);
        Assert.That(s.Toggled && !p.CursorMode, Is.True);
        p.Update(true, 0, 100, 0, 0, 0);
        Assert.That(p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select).Dx, Is.EqualTo(0), "out of the cursor mode");
    }

    // cursor mode on, then the left click row's button held: the click's down was posted
    static PadInput PadInCursorModeWithLeftClickHeld()
    {
        var p = Pad();
        p.Update(true, Bits(Select), 0, 0, 0, 0);
        p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select);
        p.Update(true, Bits(LeftStick), 0, 0, 0, 0);
        Assert.That(p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select).LeftDown, Is.True);
        return p;
    }

    [Test]
    public void ClearGivesTheHeldClickItsUpOnce()
    {
        var p = PadInCursorModeWithLeftClickHeld();
        p.Clear();
        Assert.That(p.TakeClickRelease(out bool left, out bool right), Is.True, "the held click has no up after the option went off");
        Assert.That((left, right), Is.EqualTo((true, false)));
        Assert.That(p.TakeClickRelease(out _, out _), Is.False, "the up is given once");
        Assert.That(p.CursorMode, Is.False, "the option off leaves the cursor mode");
    }

    [Test]
    public void PulledPadKeepsTheCursorModeAndGivesTheHeldClickItsUp()
    {
        var p = PadInCursorModeWithLeftClickHeld();
        p.Update(false, 0, 0, 0, 0, 0);
        Assert.That(p.Present, Is.False);
        Assert.That(p.CursorMode, Is.True, "a pulled pad left the cursor mode (the client keeps m_nCursorMode)");
        Assert.That(p.TakeClickRelease(out bool left, out _) && left, Is.True, "the held click has no up after the pad was pulled");
        p.Update(true, 0, 0, 0, 0, 0);
        var s = p.TickCursor(0.25f, 0.25f, 1f, LeftStick, RightStick, Select);
        Assert.That(p.CursorMode && !s.Toggled && !s.LeftUp, Is.True, "back in the cursor mode with the pad, no second up");
    }

    [Test]
    [GameData]
    public void XboxTableHasTheClientsPadRows()
    {
        var k = XboxKeys();
        Assert.That(k.FindKeyByActionAndPriority(0x493e1, 2), Is.EqualTo(South), "jump 300001");
        Assert.That(k.FindKeyByActionAndPriority(0x49409, 2), Is.EqualTo(GamePadKeys.East), "cancel 300041");
        Assert.That(k.FindKeyByActionAndPriority(PadInput.CursorModeSetting, 2), Is.EqualTo(Select));
        Assert.That(k.FindKeyByActionAndPriority(PadInput.LeftClickSetting, 2), Is.EqualTo(LeftStick));
        Assert.That(k.FindKeyByActionAndPriority(PadInput.RightClickSetting, 2), Is.EqualTo(RightStick));
        Assert.That(k.FindKeyByActionAndPriority(0x30d41, 2), Is.EqualTo(PadInput.LeftStickUp), "move up 200001");
        Assert.That(k.GetKeyAction(KeyTable.MakeCombineKey(L2, DpadLeft, 0xf0)), Is.EqualTo(500001));
    }

    // CKeyTable::GetKeyName (keytable.cpp:1339-1369): with feature 0xb5 a game pad key's name is the pad icon html of
    // s_gamepad_key_icon(_combine) in GetPadKindName's layout, which the action tooltip shows without its key box
    [Test]
    [GameData]
    public void PadKeyNameIsThePadIconWithTheGamePadFeature()
    {
        var packs = new PackSet(DataSets.Dir());
        Assert.That(LobbyFeatures.IsEnabledByName(packs, FeatureTable.Names[0xb5 - 1]), Is.True, "feature 0xb5 in the data");
        var k = XboxKeys();
        int kind = PadKinds.XInput;
        k.PadFeature = () => true;
        k.PadKind = () => kind;
        int interact = k.FindKeyByActionAndPriority(ActionTooltipController.ActionKeyCode, 2);
        Assert.That(KeyTable.IsGamepadKey(interact), Is.True, "the interaction action's pad key");
        Assert.That(k.GetKeyName(GamePadKeys.West), Does.StartWith("<Img Src='export_icon_key_xbox_x'"));
        Assert.That(k.GetKeyName(KeyTable.MakeCombineKey(L2, DpadLeft, 0xf0)),
            Does.StartWith("<Img Src='export_icon_key_xbox_lt'").And.Contains("<Img Src='export_icon_key_xbox_dleft'"));
        kind = PadKinds.Dual;
        Assert.That(k.GetKeyName(GamePadKeys.West), Does.StartWith("<Img Src='export_icon_key_dual_x'"));
        Assert.That(k.GetKeyName(0x2d), Is.EqualTo("X"), "a keyboard key keeps its name");
        Assert.That(k.GetKeyName(0), Is.EqualTo(""), "no key");
        k.PadFeature = () => false;
        Assert.That(k.GetKeyName(GamePadKeys.North), Is.EqualTo("Y"), "feature off: the name");
    }

    [Test]
    [GameData]
    public void DpadWithL2HeldGivesTheQuickSlotComboNotTheWindowKey()
    {
        var k = XboxKeys();
        var p = Pad(k);
        var pressed = new System.Collections.Generic.List<int>();
        p.Update(true, Bits(L2), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.Empty, "L2 is a prefix-only row (800001)");
        p.Update(true, Bits(L2, DpadLeft), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.EqualTo(new[] { KeyTable.MakeCombineKey(L2, DpadLeft, 0xf0) }));
        Assert.That(p.IsKeyDownGated(DpadLeft), Is.False, "the bare d-pad key reads up under the modifier");
        p.Update(true, 0, 0, 0, 0, 0);
        p.Update(true, Bits(DpadRight), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.EqualTo(new[] { DpadRight }), "the bare d-pad key: its window row (400001)");
    }

    [Test]
    [GameData]
    public void ModifierWithItsOwnActionPressesAloneAndHeldModifierIsReported()
    {
        var k = XboxKeys();
        var p = Pad(k);
        var events = new System.Collections.Generic.List<(int, bool)>();
        p.ModifiedKeySelect += (key, on) => events.Add((key, on));
        var pressed = new System.Collections.Generic.List<int>();
        p.Update(true, Bits(R1), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.EqualTo(new[] { R1 }), "R1 is pickup (300003), not prefix-only");
        Assert.That(p.IsActionKeyDown(0x493e3), Is.True);
        p.Update(true, 0, 0, 0, 0, 0);
        p.PressedKeys(pressed);
        p.Update(true, Bits(L1), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.Empty);
        p.Update(true, Bits(L1, South), 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(pressed, Is.EqualTo(new[] { KeyTable.MakeCombineKey(L1, South, 0xf0) }));
        Assert.That(p.IsActionKeyDown(0x493e1), Is.False, "no jump while L1 holds South");
        p.Update(true, 0, 0, 0, 0, 0);
        p.PressedKeys(pressed);
        Assert.That(events, Is.EqualTo(new[] { (R1, true), (R1, false), (L1, true), (L1, false) }));
        p.Update(true, Bits(South), 0, 0, 0, 0);
        Assert.That(p.IsActionKeyDown(0x493e1), Is.True, "jump 300001");
    }
}
