using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The chapter book page (UIChapterBook 0x4f37) holds the own pc while it is up: vfunc_2 (@0x140e0a7d0, uichapterbook.cpp:195)
/// is FUN_141901470(0, 0x4f37), the move and attack channels of the key input layers (state flag 0x20 on the own pc: no move, jump,
/// cast or pickup key and a shut move gate; the action keys off), and vfunc_3 (@0x140e0a800) gives them back. Every way the page
/// goes gives them back, and a cut scene (layers 0x4e58 / 0x4e7e) taking the same channel in either order keeps its own hold.</summary>
public class ChapterBookInputLockTests
{
    uint flags;

    [SetUp]
    public void Hook()
    {
        flags = 0;
        KeyInput.Shared.LocalPcFlag = block => { if (block) flags |= KeyInputLayers.MoveStateFlag; else flags &= ~KeyInputLayers.MoveStateFlag; };
    }

    static bool Held => KeyInput.Shared.MoveHeld;

    static ChapterBookController Page() => new();

    static CutSceneCinematic CutScene() => new() { Clock = () => 0 };

    [Test]
    public void TheLayerIsThePagesTypeId() => Assert.That(ChapterBookController.UiId, Is.EqualTo(0x4f37));

    [Test]
    public void ShowTakesTheMoveAndAttackChannelsAndHideGivesThemBack()
    {
        var c = Page();
        Assert.That((Held, KeyInput.Shared.AttackHeld, flags), Is.EqualTo((false, false, 0u)));
        c.Show();
        Assert.That((c.KeysHeld, Held, KeyInput.Shared.AttackHeld, KeyInput.ActionKeyMode, flags), Is.EqualTo((true, true, true, 0, KeyInputLayers.MoveStateFlag)));
        c.Hide();
        Assert.That((c.KeysHeld, Held, KeyInput.Shared.AttackHeld, KeyInput.ActionKeyMode, flags), Is.EqualTo((false, false, false, 1, 0u)));
    }

    [Test]
    public void ShowAndHideTwiceTakeAndGiveOnce()
    {
        var c = Page();
        c.Show(); c.Show();
        c.Hide();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)), "a second show took no second hold");
        c.Hide();
        Assert.That(Held, Is.False, "a second hide gave nothing twice");
    }

    [Test]
    public void TheHudsTeardownGivesTheKeysBack()
    {
        var c = Page();
        c.Show();
        KeyInput.ReleaseAll();
        Assert.That((Held, KeyInput.Shared.AttackHeld, KeyInput.ActionKeyMode, flags), Is.EqualTo((false, false, 1, 0u)));
        c.Hide();       // the page's own give after that is a no-op, not a second release
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    /// <summary>The page loads again while one is up (a chapter's epilogue right after its prologue): the new page takes the same
    /// layer (a set member) and the old one, gone, must not give it back under the new page.</summary>
    [Test]
    public void ABookThatReplacesAnotherKeepsTheHold()
    {
        var first = Page();
        first.Show();
        var second = Page();
        second.Show();
        Assert.That(Held, Is.True);
        second.Hide();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)), "the layer is one hold, given back once");
    }

    // ---- a cut scene over the book, in either order ------------------------------------------------------------------------

    [Test]
    public void TheCutSceneTakesTheChannelAfterTheBookAndKeepsItWhenTheBookCloses()
    {
        var book = Page();
        book.Show();
        var cut = CutScene();
        cut.Apply(new CinematicPacket.KeyMode(true));
        book.Hide();
        Assert.That((Held, flags), Is.EqualTo((true, KeyInputLayers.MoveStateFlag)), "the cut scene still holds the pc");
        Assert.That(KeyInput.Shared.AttackHeld, Is.False, "the cut scene's own layer takes no attack channel; the book's went");
        cut.Apply(new CinematicPacket.KeyMode(false));
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void TheCutSceneEndingFirstLeavesTheBookHolding()
    {
        var book = Page();
        book.Show();
        var cut = CutScene();
        cut.Apply(new CinematicPacket.KeyMode(true));
        cut.Apply(new CinematicPacket.KeyMode(false));
        Assert.That((Held, KeyInput.Shared.AttackHeld, flags), Is.EqualTo((true, true, KeyInputLayers.MoveStateFlag)), "the book still holds the pc");
        book.Hide();
        Assert.That((Held, KeyInput.Shared.AttackHeld, flags), Is.EqualTo((false, false, 0u)));
    }

    [Test]
    public void TheBookOpeningAndClosingInsideACutSceneLeavesItsHold()
    {
        var cut = CutScene();
        cut.Apply(new CinematicPacket.KeyMode(true));
        var book = Page();
        book.Show();
        book.Hide();
        Assert.That((Held, flags), Is.EqualTo((true, KeyInputLayers.MoveStateFlag)), "the book's close gave the cut scene's hold away");
        cut.ForceEnd();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }

    [Test]
    public void ACutSceneThatNeverEndsButTheFieldUnloadsLeavesNothingHeldByTheBook()
    {
        var book = Page();
        var cut = CutScene();
        cut.Apply(new CinematicPacket.KeyMode(true));
        book.Show();
        cut.FieldUnloaded();
        Assert.That(Held, Is.True, "the book is still up over the new field's load");
        book.Hide();
        Assert.That((Held, flags), Is.EqualTo((false, 0u)));
    }
}
