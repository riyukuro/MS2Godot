using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UISceneGameCinematicCutScene::vfunc_48/vfunc_49 (uiscenegame.cpp:774-797) and
/// UICutSceneCinematic::SkipCinematic (uicutscenecinematic.cpp:482-494): zeroing player motion on sub-scene entry,
/// blocking move input, hiding the field scene layer, and resetting the active action key on skip.
/// </summary>
[NonParallelizable]
public class CutSceneCinematicSubSceneTests
{
    [SetUp]
    public void Reset() => KeyInput.BeginScope();

    [TearDown]
    public void Cleanup() => KeyInput.EndScope();

    [Test]
    public void EnteringSubSceneStopsPlayerHoldsMoveAndHidesFieldScene()
    {
        int stops = 0;
        var layers = new MovieLayers();
        var cine = new CutSceneCinematic
        {
            Layers = layers,
            StopPlayer = () => stops++,
        };

        Assert.That(layers.InFieldScene, Is.True);
        Assert.That(KeyInput.Shared.MoveHeld, Is.False);

        cine.Apply(new CinematicPacket.KeyMode(true));
        Assert.That(stops, Is.EqualTo(1));
        Assert.That(layers.InFieldScene, Is.False);
        Assert.That(KeyInput.Shared.MoveHeld, Is.True);

        // Leaving does not call StopPlayer again and restores move input + field scene
        cine.Apply(new CinematicPacket.KeyMode(false));
        Assert.That(stops, Is.EqualTo(1));
        Assert.That(layers.InFieldScene, Is.True);
        Assert.That(KeyInput.Shared.MoveHeld, Is.False);
    }

    [Test]
    public void SkipCinematicResetsActionKeyAndRaisesSkipped()
    {
        int triggers = 0, actionResets = 0, skips = 0;
        var cine = new CutSceneCinematic
        {
            SendTrigger = () => triggers++,
            ResetActionKey = () => actionResets++,
        };
        cine.Skipped += () => skips++;

        cine.Apply(new CinematicPacket.KeyMode(true));
        cine.Apply(new CinematicPacket.SetSkip(1, ""));
        cine.SkipCinematic();

        Assert.That(triggers, Is.EqualTo(1));
        Assert.That(actionResets, Is.EqualTo(1));
        Assert.That(skips, Is.EqualTo(1));
    }
}
