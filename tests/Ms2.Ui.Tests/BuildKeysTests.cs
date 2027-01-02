using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The keys of undo and redo while building: listed with the client's own keys, changed in the same way, a key with Ctrl, Shift or
/// Alt allowed, and never told to the server, whose table does not know them.</summary>
[DataFixture]
public sealed class BuildKeysTests
{
    const long Undo = KeyTable.BuildUndoAction, Redo = KeyTable.BuildRedoAction;
    static readonly int CtrlZ = KeyCombo.Of(true, false, false, 0x2c), CtrlY = KeyCombo.Of(true, false, false, 0x15),
        CtrlShiftZ = KeyCombo.Of(true, true, false, 0x2c), AltU = KeyCombo.Of(false, false, true, 0x16);
    const int ScrollLock = 0x46;

    static readonly PerDataSet<PackSet> packs = new();

    sealed class Rig
    {
        public KeyTable Keys;
        public List<IReadOnlyList<KeyBinding>> Sent = new();
        public List<(long Action, int Primary, int Secondary)> Saved = new();
        public (int, int) Of(long action) => (Keys.FindKeyByActionAndPriority(action, 0), Keys.FindKeyByActionAndPriority(action, 1));
    }

    static Rig Open()
    {
        var r = new Rig { Keys = new KeyTable(packs.Value ??= TestData.Packs(DataSets.Dir()), "en") };
        r.Keys.SendKeysToServer();
        r.Keys.BackupKeys();
        r.Keys.KeysSentToServer += r.Sent.Add;
        r.Keys.BuildKeysSaved += (a, p, s) => r.Saved.Add((a, p, s));
        return r;
    }

    [Test]
    [GameData]
    public void TheyAreListedOnceWithTheirKeysAndNotInTheServersTable()
    {
        var r = Open();
        var rows = r.Keys.GetSettingList(KeyTable.PhotoModeCategory);
        foreach (long action in new[] { Undo, Redo, KeyTable.ServerHideAction })
        {
            var row = rows.Single(x => x.Action == action);
            Assert.That((row.PrimaryLocked, row.SecondaryLocked, row.ThirdlyLocked), Is.EqualTo((0, 0, 1)));
            Assert.That(r.Keys.FindSettingParam(action), Is.SameAs(row), "no row of the game's own has this number");
            Assert.That(r.Keys.ActionName(action), Is.Not.Empty);
            Assert.That(r.Keys.SnapshotBindings().Any(b => b.Code == action), Is.False);
        }
        Assert.That(r.Keys.ActionName(Undo), Is.Not.EqualTo(r.Keys.ActionName(Redo)));
        Assert.That((r.Of(Undo), r.Of(Redo)), Is.EqualTo(((CtrlZ, 0), (CtrlY, CtrlShiftZ))));
        Assert.That((r.Keys.GetKeyAction(CtrlZ), r.Keys.GetKeyAction(CtrlY), r.Keys.GetKeyAction(CtrlShiftZ)), Is.EqualTo((Undo, Redo, Redo)));
        Assert.That(r.Keys.GetKeyAction(0x2c), Is.Not.EqualTo(Undo), "Z alone is what it was");
        int ctrlH = KeyCombo.Of(true, false, false, 0x23);
        Assert.That((r.Of(KeyTable.ServerHideAction), r.Keys.GetKeyAction(ctrlH)), Is.EqualTo(((ctrlH, 0), KeyTable.ServerHideAction)));
        Assert.That(r.Keys.GetKeyName(CtrlShiftZ), Is.EqualTo("Ctrl+Shift+" + r.Keys.GetKeyName(0x2c)));
    }

    [Test]
    [GameData]
    public void TheSettingsPageBindsACombinationAndSavesItOnThisComputerOnly()
    {
        var r = Open();
        var host = new PhotoModeTests.KeyPageHost(r.Keys);
        var dialog = new GameOptionDialog(host);
        dialog.OnLoadComplete();
        var page = (InputOptionPage)dialog.Page(KeyTable.PhotoModeCategory);
        dialog.Call("OnOpenTab", page.Type);
        dialog.Call("OnTabInit", page.Type);
        var row = host.LastRows.Single(x => Equals(x.KeyGuid, Undo.ToString()));
        Assert.That(row.PrimaryKey, Is.EqualTo("Ctrl+" + r.Keys.GetKeyName(0x2c)));
        Assert.That(dialog.EditTakesCombo, Is.False, "nothing is edited");

        dialog.Call("onFocusInPrimary", KeyTable.PhotoModeAction.ToString());
        Assert.That((dialog.IsEditingKey, dialog.EditTakesCombo), Is.EqualTo((true, false)), "every other action keeps to single keys");
        Assert.That(dialog.OnKeyId(ScrollLock), Is.True);

        dialog.Call("onFocusInPrimary", Undo.ToString());
        Assert.That((dialog.IsEditingKey, dialog.EditTakesCombo), Is.EqualTo((true, true)));
        dialog.OnKeyId(0x38);                              // the held Alt comes first and waits
        Assert.That(dialog.IsEditingKey, Is.True);
        Assert.That(dialog.OnKeyId(AltU), Is.True);
        Assert.That((dialog.IsEditingKey, r.Of(Undo)), Is.EqualTo((false, (AltU, 0))));
        dialog.Call("OnSave");
        Assert.That(r.Saved, Is.EqualTo(new[] { (Undo, AltU, 0) }));
        Assert.That(r.Sent, Is.Empty);
        Assert.That(r.Keys.GetKeyAction(CtrlZ), Is.Zero);
    }

    [Test]
    [GameData]
    public void ACombinationIsNoKeyOfAnotherAction()
    {
        var r = Open();
        Assert.That(r.Keys.BindEdited(AltU, 2, KeyTable.PhotoModeAction, 0, 0), Is.False);
        Assert.That(r.Keys.BindEdited(AltU, 2, 0x61a81, 0, 0), Is.False);
        Assert.That(r.Keys.SnapshotBindings().Any(b => b.Key > 0xff && KeyCombo.IsCombo((int)b.Key)), Is.False);
        Assert.That(KeyTable.IsKeyRebindable(KeyCombo.Of(true, false, false, 0x01)), Is.False, "Ctrl+Esc");
        Assert.That(KeyTable.IsKeyRebindable(CtrlZ), Is.True);
    }

    [Test]
    [GameData]
    public void ASingleKeyIsTakenFromTheActionThatHadIt()
    {
        var r = Open();
        int bag = r.Keys.FindKeyByActionAndPriority(0x61a81, 0);
        Assert.That(r.Keys.BindEdited(bag, 2, Undo, 0, CtrlZ), Is.True);
        Assert.That((r.Of(Undo).Item1, r.Keys.FindKeyByActionAndPriority(0x61a81, 0)), Is.EqualTo((bag, 0)));
        r.Keys.SendKeysToServer();
        Assert.That(r.Sent.Single().Any(b => b.Code == Undo), Is.False);
        // and back: the action that takes the key again leaves undo without one
        Assert.That(r.Keys.BindEdited(bag, 2, 0x61a81, 0, 0), Is.True);
        Assert.That(r.Of(Undo).Item1, Is.Zero);
    }

    [Test]
    [GameData]
    public void RedoTakesTheKeyOfUndo()
    {
        var r = Open();
        Assert.That(r.Keys.BindEdited(CtrlZ, 2, Redo, 0, CtrlY), Is.True);
        Assert.That((r.Of(Undo), r.Of(Redo)), Is.EqualTo(((0, 0), (CtrlZ, CtrlShiftZ))));
        r.Keys.SendKeysToServer();
        Assert.That(r.Saved, Is.EquivalentTo(new[] { (Undo, 0, 0), (Redo, CtrlZ, CtrlShiftZ) }), "both are saved, or undo had it again next time");
    }

    [Test]
    [GameData]
    public void CancelBringsTheKeysBackAndResetTheFirstOnes()
    {
        var r = Open();
        r.Keys.BindEdited(AltU, 2, Undo, 0, CtrlZ);
        r.Keys.RestoreKeysFromBackup();
        Assert.That(r.Of(Undo), Is.EqualTo((CtrlZ, 0)));
        r.Keys.SendKeysToServer();
        Assert.That(r.Saved, Is.Empty);

        r.Keys.BindEdited(AltU, 2, Undo, 0, CtrlZ);
        r.Keys.BindEdited(ScrollLock, 2, Redo, 1, CtrlShiftZ);
        r.Keys.LoadDefaultKeyboardKeys();
        Assert.That((r.Of(Undo), r.Of(Redo)), Is.EqualTo(((CtrlZ, 0), (CtrlY, CtrlShiftZ))));
    }

    [Test]
    [GameData]
    public void SavedKeysAreReadBackInAnyOrder()
    {
        var r = Open();
        // the two swapped: neither order of reading loses one
        foreach (bool undoFirst in new[] { true, false })
        {
            var k = Open();
            if (undoFirst) k.Keys.SetLocalKeys(Undo, CtrlY, 0);
            k.Keys.SetLocalKeys(Redo, CtrlZ, 0);
            if (!undoFirst) k.Keys.SetLocalKeys(Undo, CtrlY, 0);
            Assert.That((k.Of(Undo), k.Of(Redo)), Is.EqualTo(((CtrlY, 0), (CtrlZ, 0))), undoFirst.ToString());
        }
        r.Keys.SetLocalKeys(Undo, 0, 0);
        Assert.That(r.Of(Undo), Is.EqualTo((0, 0)), "left without a key on purpose");
        r.Keys.SetLocalKeys(Undo, 0x900, 0x01);
        Assert.That(r.Of(Undo), Is.EqualTo((0, 0)), "a broken file binds nothing");
        r.Keys.SetLocalKeys(0x61a81, AltU, 0);
        Assert.That(r.Keys.GetKeyAction(AltU), Is.Zero, "no action of the server's table");
        r.Keys.SendKeysToServer();
        Assert.That((r.Saved.Count, r.Sent.Count), Is.EqualTo((0, 0)));
    }
}
