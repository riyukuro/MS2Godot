using System;
using System.Collections.Generic;
using Ms2.Net.Packets;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A skill set on a round button: where the sets are (<see cref="TouchSets"/>), and that the finger's hold always ends
/// (<see cref="TouchUse.Set"/>).</summary>
public class TouchSetsTests
{
    const long A = 0xaae61, B = 0xaae62, C = 0xaae63;

    TouchLayout layout;
    TouchReader reader;
    TouchKeys keys;
    TouchSets sets;
    readonly List<(int, int)> kept = new();

    [SetUp]
    public void SetUp()
    {
        layout = new TouchLayout();
        layout.Resolve(2400, 1080, 405, 100, false, compact: true);
        for (int i = 0; i < TouchLayout.Buttons; i++) layout.Show((TouchButton)i, true);
        reader = new TouchReader(layout);
        keys = new TouchKeys();
        kept.Clear();
        sets = new TouchSets { Changed = (i, slot) => kept.Add((i, slot)) };
        Array.Fill(reader.Uses, TouchUse.Aim);
        reader.Uses[1] = TouchUse.Set;
        sets.Follow([new("Boss", A, [1]), new("Farm", 0, [2]), new("Mob", C, [3])]);
        sets.Put(A, 1);
    }

    /// <summary>What the HUD does with the events: a tap is held for a frame and a physics step, a hold until its end comes.</summary>
    void Take(ulong step)
    {
        while (reader.Next(out var e))
        {
            if (e.Slot != 1) continue;
            if (e.Act == TouchAct.SlotUse) keys.Tap(1, TouchSets.KeyOf(A), step);
            else if (e.Act == TouchAct.SlotDown) keys.Press(1, TouchSets.KeyOf(A));
            else if (e.Act == TouchAct.SlotUp) keys.Release(1);
        }
    }
    bool Held => keys.Down(TouchSets.KeyOf(A));

    void Hold()
    {
        reader.Down(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 0);
        for (int i = 0; i < TouchReader.DecideFrames; i++) reader.Tick(200);
        Take(1);
        Assert.That(Held, Is.True, "a still finger holds the set");
    }

    // ---- the places

    [Test]
    public void AButtonHasASetOnlyWhileTheCharacterHasOne()
    {
        Assert.That((sets.ActionOf(1), sets.On(1)?.Name, sets.ActionOf(0), kept.Count), Is.EqualTo((A, "Boss", 0L, 1)));
        sets.Follow([new("Other", B, [1])]);
        Assert.That((sets.ActionOf(1), sets.On(1), sets.PlaceOf(A)), Is.EqualTo((0L, (SkillMacroTab)null, 1)), "the slot shows its own skill, the place stays for the first character");
        sets.Follow(null);
        Assert.That(sets.ActionOf(1), Is.Zero);
        sets.Follow([new("Boss", A, [1])]);
        Assert.That(sets.ActionOf(1), Is.EqualTo(A));
    }

    [Test]
    public void OneButtonHoldsOneSetAndASetHasOneButton()
    {
        sets.Put(C, 1);
        Assert.That((sets.ActionOf(1), sets.PlaceOf(A)), Is.EqualTo((C, -1)));
        sets.Put(C, 7);
        Assert.That((sets.ActionOf(1), sets.ActionOf(7)), Is.EqualTo((0L, C)));
        sets.Uncover(7);
        sets.Uncover(7);
        Assert.That(sets.PlaceOf(C), Is.EqualTo(-1));
        Assert.That(kept, Is.EqualTo(new[] { (0, 1), (0, -1), (2, 1), (2, 7), (2, -1) }), "each change is kept once");
    }

    [TestCase(-1)]
    [TestCase(TouchLayout.Slots)]
    public void APlaceThatIsNoSlotIsNone(int slot)
    {
        sets.Put(A, slot);
        Assert.That(sets.PlaceOf(A), Is.EqualTo(1));
        sets.Read(0, slot);
        Assert.That(sets.PlaceOf(A), Is.EqualTo(-1));
        sets.Put(0x493e1, 3);
        Assert.That((sets.ActionOf(3), TouchSets.KeyOf(0x493e1), TouchSets.KeyOf(0)), Is.EqualTo((0L, 0, 0)), "only a set's action");
    }

    [Test]
    public void TheHeldActionIsNoKeyOfTheKeyboard()
    {
        Assert.That(new[] { TouchSets.KeyOf(A), TouchSets.KeyOf(B), TouchSets.KeyOf(C) }, Is.Unique.And.All.LessThan(0));
    }

    // ---- the finger

    [Test]
    public void AButtonThatLosesItsSetLetsGoAndDoesNothingUntilTheNextTouch()
    {
        Hold();
        reader.Uses[1] = TouchUse.Aim;
        reader.Tick(400);
        Take(2);
        Assert.That(Held, Is.False, "the set is gone under a still finger");
        reader.Move(1, layout.X(TouchButton.Slot2) + layout.Radius(TouchButton.Slot2) * 3, layout.Y(TouchButton.Slot2), 420);
        reader.Move(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 440);
        reader.Tick(900);
        reader.Up(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 920);
        Assert.That(reader.Next(out _), Is.False, "the finger uses the slot's own skill by itself");
        reader.Uses[1] = TouchUse.Set;
        Hold();
    }

    [Test]
    public void ATapIsHeldForAFrameAndGoesUp()
    {
        reader.Down(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 0);
        reader.Tick(20);
        reader.Up(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 60);
        Take(1);
        Assert.That(Held, Is.True);
        keys.Frame();
        keys.Frame();
        while (keys.NextTapEnd(3, out _, out _)) { }
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
    }

    [Test]
    public void TheHoldEndsAsTheFingerLifts()
    {
        Hold();
        reader.Up(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 5000);
        Take(9);
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
    }

    [Test]
    public void AFingerThatSlidesOffLetsGoAndHoldsAgainOnTheButton()
    {
        Hold();
        float x = layout.X(TouchButton.Slot2), y = layout.Y(TouchButton.Slot2), r = layout.Radius(TouchButton.Slot2);
        reader.Move(1, x + r * 1.4f, y, 400);
        Take(2);
        Assert.That(Held, Is.True, "a thumb that rolls over the rim keeps it");
        reader.Move(1, x + r * 1.7f, y, 500);
        Take(3);
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
        reader.Move(1, x + r * 1.4f, y, 600);
        Take(4);
        Assert.That(Held, Is.False, "not back on it yet");
        reader.Move(1, x + r, y, 700);
        Take(5);
        Assert.That(Held, Is.True);
        reader.Move(1, x + r * 5, y, 800);
        reader.Up(1, x + r * 5, y, 900);
        Take(6);
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
    }

    [Test]
    public void ADragThatLeavesBeforeTheHoldBeginsHoldsNothing()
    {
        float x = layout.X(TouchButton.Slot2), y = layout.Y(TouchButton.Slot2), r = layout.Radius(TouchButton.Slot2);
        reader.Down(1, x, y, 0);
        reader.Move(1, x, y - r * 3, 60);
        for (int i = 0; i < TouchReader.DecideFrames; i++) reader.Tick(400);
        Take(1);
        Assert.That((Held, reader.CanCancel), Is.EqualTo((false, false)), "nor is there anything to aim");
        reader.Up(1, x, y - r * 3, 500);
        Take(2);
        Assert.That(keys.Any, Is.False);
    }

    [Test]
    public void APageTurnedByAnotherFingerEndsNothingAndLeavesNothing()
    {
        Hold();
        reader.TurnPage(1, 300);
        reader.Tick(310);
        Take(2);
        Assert.That(Held, Is.True, "the finger is where it was");
        reader.Uses[1] = TouchUse.Empty;        // and the slot may have changed meanwhile
        reader.Up(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 600);
        Take(3);
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
    }

    /// <summary>The system takes the finger (a call), or something else takes over (the death, a mount, a window, Home).</summary>
    [Test]
    public void WhatEndsTheFingersEndsTheHold([Values] bool lost)
    {
        Hold();
        if (lost) reader.Up(1, 0, 0, 300, true); else reader.ReleaseAll();
        Take(2);
        Assert.That((Held, keys.Any), Is.EqualTo((false, false)));
        reader.Move(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 400);
        for (int i = 0; i < 20; i++) reader.Tick(500 + i * 50);
        Take(3);
        Assert.That(keys.Any, Is.False, "a finger still down does nothing until it lands again");
    }

    [Test]
    public void ASecondFingerOnAnotherSkillLeavesTheSetHeld()
    {
        Hold();
        reader.Down(2, layout.X(TouchButton.Slot3), layout.Y(TouchButton.Slot3), 300);
        reader.Up(2, layout.X(TouchButton.Slot3), layout.Y(TouchButton.Slot3), 350);
        Take(2);
        Assert.That(Held, Is.True);
        reader.Up(1, layout.X(TouchButton.Slot2), layout.Y(TouchButton.Slot2), 600);
        Take(3);
        Assert.That(keys.Any, Is.False);
    }
}
