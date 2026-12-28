using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Tests;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The key guide drawn by the engine: the sheet of the device, and the keys the player has bound otherwise.</summary>
[DataFixture]
public class KeyboardGuideWindowTests
{
    const int KeyG = 34, KeyQ = 16, KeyZ = 44, KeyF1 = 59, KeyI = 23;

    sealed class Bench
    {
        public readonly UiModel Model;
        public readonly KeyboardGuideDialogController C = new();
        public readonly KeyboardGuideWindowHost Host;

        public Bench(string device = "keyboard", string file = KeyTable.DefaultKeyPath)
        {
            var packs = TestData.Packs(DataSets.Dir());
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true, Keys = new KeyTable(packs, "en") };
            Model.Keys.LoadDefaultKeys(file);
            if (device == "xbox") Model.Keys.LoadDefaultPadKeys(1);
            if (device == "dualshock") Model.Keys.LoadDefaultPadKeys(2);
            C.DeviceName = () => device;
            Host = new KeyboardGuideWindowHost(C, KeySheet.Of(device));
            (Host.Player.StageW, Host.Player.StageH) = (1920, 1080);
            Assert.That(new UiHost(Host.Player, C, Model).Load(), Is.True);
            Settle();
        }

        public KeyboardGuideWindow W => Host.Window;
        public void Settle() { for (int i = 0; i < 10; i++) Host.Advance(0.05); W.TakeMarks(); }
        public (KeyGroup Group, string Label)? Change(int key)
        {
            foreach (var c in W.Model.Caps)
                if (KeySheet.Caps[c.Cap].Key == key) return (c.Group, c.Label);
            return null;
        }
        public string Of(int key) => Model.Keys.TryGetBinding(key, out var b) ? b.Type + " " + b.Code : "none";
    }

    static readonly object[][] Devices =
    [
        ["keyboard", KeyTable.DefaultKeyPath, KeySheet.Keyboard], ["mouse", KeyTable.DefaultMouseControlKeyPath, KeySheet.Mouse],
        ["xbox", KeyTable.DefaultKeyPath, KeySheet.Xbox], ["dualshock", KeyTable.DefaultKeyPath, KeySheet.DualShock],
    ];

    /// <summary>With the game's own keys the sheet stands as it was made.</summary>
    [Test, GameData, TestCaseSource(nameof(Devices))]
    public void TheGamesOwnKeysChangeNothingOnTheSheet(string device, string file, string sheet)
    {
        var b = new Bench(device, file);
        Assert.That(b.W.Model.Sheet, Is.EqualTo(sheet));
        Assert.That(b.W.Model.Caps.Select(c => KeySheet.Caps[c.Cap].Key + ": " + c.Label), Is.Empty);
        for (int key = KeySheet.FirstPadKey; key <= KeySheet.LastPadKey; key++)
            Assert.That(b.Model.Keys.IsAsInFile(key, KeySheet.FileOf(sheet)) || !KeySheet.IsPad(sheet), Is.True, $"pad key {key}");
        Assert.That(b.W.Height, Is.EqualTo(KeySheet.IsPad(sheet) ? KeySheet.PadHeight : KeySheet.KeyHeight));
    }

    /// <summary>The place on the stage and the parts are the movie's.</summary>
    [Test, GameData, TestCaseSource(nameof(Devices))]
    public void ThePlacesAreTheMovies(string device, string file, string sheet)
    {
        var ours = new Bench(device, file);
        var c = new KeyboardGuideDialogController { DeviceName = () => device };
        var (rt, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        double now = 0;
        p.Clock = () => now;
        var h = new UiHost(p, c, ours.Model);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 40; i++) { now += 1000.0 / 60; p.Tick(); }
        double N(object o, string name) => Rt.ToNumber(h.Get(o, name));
        Assert.That((ours.Host.Entity.x, ours.Host.Entity.y), Is.EqualTo((N(h.Entity, "x"), N(h.Entity, "y"))), sheet);
        object close = h.Child("m_close"), bar = h.Child("m_dragBar");
        Assert.That((N(close, "x"), N(close, "y")), Is.EqualTo((KeyboardGuideWindow.Close.X, KeyboardGuideWindow.Close.Y)));
        Assert.That((N(bar, "width"), N(bar, "height")), Is.EqualTo((KeySheet.Width, ours.W.BarHeight)).Within(0.1));
    }

    /// <summary>The words on the keys are the movie's: each stands on its key, with the text the movie gives it.</summary>
    [Test, GameData]
    public void TheWordsOnTheKeysAreTheMovies([Values] bool mouse)
    {
        string device = mouse ? "mouse" : "keyboard";
        var c = new KeyboardGuideDialogController { DeviceName = () => device };
        var (rt, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        double now = 0;
        p.Clock = () => now;
        p.Translate = k => "[" + k + "]";
        var h = new UiHost(p, c, new Bench(device).Model);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 40; i++) { now += 1000.0 / 60; p.Tick(); }
        var theirs = new Dictionary<int, string>();
        void Walk(AsDisplayObject o)
        {
            if (o is AsTextField t && t.parent?.name?.StartsWith("__id") == true)
            {
                var (x, y) = t.LocalToGlobal(t.width / 2 / t.scaleX, 10);
                int cap = KeySheet.CapAt(x - Rt.ToNumber(h.Get(h.Entity, "x")), y - Rt.ToNumber(h.Get(h.Entity, "y")));
                Assert.That(cap, Is.Not.Negative, t.text);
                theirs[KeySheet.Caps[cap].Key] = t.text;
            }
            if (o is AsContainer box) foreach (var k in box.Children) Walk(k);
        }
        Walk((AsDisplayObject)h.Entity);
        var ours = KeySheet.Caps.Where(k => KeySheet.CapWord(k.Key, mouse) != null).ToDictionary(k => k.Key, k => "[" + KeySheet.CapWord(k.Key, mouse) + "]");
        Assert.That(ours, Has.Count.EqualTo(mouse ? 14 : 15));
        Assert.That(ours, Is.EquivalentTo(theirs));
    }

    /// <summary>Escape opens the menu whatever the key table holds, so its key never goes dark.</summary>
    [Test, GameData]
    public void EscapeKeepsItsKey()
    {
        var b = new Bench("mouse");
        Assert.That(b.W.Model.Caps, Is.Not.Empty, "keyboard keys on the mouse sheet");
        Assert.That(b.Change(KeySheet.Escape), Is.Null);
    }

    [Test, GameData]
    public void AKeyBoundOtherwiseIsShownAndFollowsWhileTheGuideIsOpen()
    {
        var b = new Bench();
        Assert.That(b.Model.Keys.TryGetBinding(KeyI, out var bag), Is.True);
        b.Model.Keys.SetKeyBindingAndSync(KeyG, bag.Type, bag.Code, 0, 1);
        Assert.That(b.W.Dirty, Is.True, "the open guide follows");
        var g = b.Change(KeyG);
        Assert.That(g?.Group, Is.EqualTo(KeyGroup.Menu), b.Of(KeyG));
        Assert.That(g?.Label, Is.Not.Empty);
        b.W.TakeMarks();
        Assert.That(b.Model.Keys.TryGetBinding(KeyQ, out var slot), Is.True);
        b.Model.Keys.SetKeyBindingAndSync(KeyZ, slot.Type, slot.Code, 0, 1);
        Assert.That(b.Change(KeyZ), Is.EqualTo((KeyGroup.Slot, "")), "a quick slot has its letter only");
    }

    /// <summary>The key of the photo mode that the player chose is one of theirs, although the key files know nothing of it.</summary>
    [Test, GameData]
    public void AChosenPhotoModeKeyIsNotTheFiles()
    {
        var keys = new Bench().Model.Keys;
        Assert.That(keys.IsAsInFile(KeyTable.DefaultPhotoModeKey, KeyTable.DefaultKeyPath), Is.True, "the default one is free in the file");
        keys.SetPhotoModeKeys(KeyTable.DefaultPhotoModeKey, 0);
        Assert.That(keys.IsAsInFile(KeyTable.DefaultPhotoModeKey, KeyTable.DefaultKeyPath), Is.False);
    }

    /// <summary>The number of a skill and that of an action can be the same: the kind counts too.</summary>
    [Test, GameData]
    public void TheSameNumberOfAnotherKindIsAnotherKey()
    {
        var keys = new Bench().Model.Keys;
        Assert.That(keys.TryGetBinding(KeyI, out var bag), Is.True);
        keys.SetBinding(KeyI, bag.Type + 1, bag.Code, 0, 0);
        Assert.That(keys.IsAsInFile(KeyI, KeyTable.DefaultKeyPath), Is.False);
    }

    /// <summary>Of the keys that are there twice only the right Shift has a colour of its own, and only on the sheet with the mouse.</summary>
    [Test, GameData]
    public void TheRightShiftIsShownOnTheSheetWithTheMouse()
    {
        foreach (var (device, file) in new[] { ("mouse", KeyTable.DefaultMouseControlKeyPath), ("keyboard", KeyTable.DefaultKeyPath) })
        {
            var b = new Bench(device, file);
            Assert.That(b.Model.Keys.TryGetBinding(KeyI, out var bag), Is.True);
            b.Model.Keys.SetKeyBindingAndSync(KeySheet.RightShift, bag.Type, bag.Code, 0, 1);
            Assert.That(b.Change(KeySheet.RightShift) != null, Is.EqualTo(device == "mouse"), device);
        }
    }

    [Test, GameData]
    public void AfterItIsGoneTheGuideNoLongerListens()
    {
        var b = new Bench();
        var model = b.W.Model;
        b.C.Host.Unload();
        b.W.TakeMarks();
        b.Model.Keys.LoadDefaultKeys(KeyTable.DefaultMouseControlKeyPath);
        Assert.That(b.W.Dirty, Is.False);
        Assert.That(model.Caps, Is.Empty);
    }

    [Test, GameData]
    public void EveryKeyHasOnePlaceOnTheDrawnKeyboard()
    {
        var keys = new Bench().Model.Keys;
        Assert.That(KeySheet.Caps.Select(c => c.Key), Is.Unique);
        for (int i = 0; i < KeySheet.Caps.Length; i++)
        {
            var c = KeySheet.Caps[i];
            Assert.That(keys.TryGetBinding(c.Key, out _), Is.True, $"key {c.Key}");
            for (int j = 0; j < i; j++)
            {
                var o = KeySheet.Caps[j];
                Assert.That(c.X < o.X + o.W && o.X < c.X + c.W && Math.Abs(c.Y - o.Y) < KeySheet.CapSize, Is.False, $"{c.Key} on {o.Key}");
            }
        }
    }

    [Test, GameData]
    public void TheCloseButtonAndThePadCloseIt([Values] bool pad)
    {
        var b = new Bench();
        if (pad)
        {
            var f = PadWalk.On(b.Host);
            PadWalk.ReachesAll(f);
            PadWalk.Rest(f);
            f.Act(PadAct.Confirm);
        }
        else
        {
            var at = KeyboardGuideWindow.Close;
            b.W.MouseDown(at.X + 5, at.Y + 5);
            b.W.MouseUp(400, 200, false);
            b.Settle();
            Assert.That(b.C.IsClosed, Is.False, "let go beside the button");
            b.W.MouseDown(at.X + 5, at.Y + 5);
            b.W.MouseUp(at.X + 5, at.Y + 5, false);
        }
        b.Settle();
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void AtRestNothingIsDrawnAndNoMemoryIsUsed()
    {
        var b = new Bench();
        void Frames() { for (int i = 0; i < 200; i++) b.Host.Advance(0.016); }
        Frames();
        Assert.That(b.W.Dirty, Is.False);
        Assert.That(Alloc.Least(Frames), Is.Zero);
    }
}
