using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The field's action keys go through the key table (UISceneGame::vfunc_13 uiscenegame.cpp:1385-1587, then
/// ExecuteActionKey keytable.cpp:727-900), on the restore (KMS) and the GMS2 default table.</summary>
[DataFixture]
public class FieldShortcutsTests
{
    static KeyTable Table(string variable)
    {
        var d = DataSets.DirOf(variable);
        if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) Assert.Ignore($"{variable} is not set");
        return new KeyTable(TestData.Packs(d), "en");
    }

    static bool AllFeatures(int _) => true;

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryDialogActionOfTheDefaultTableOpensItsDialogFromItsKey(string variable)
    {
        var keys = Table(variable);
        int checkedRows = 0;
        foreach (long action in FieldShortcuts.DialogActions)
        {
            int expected = FieldShortcuts.DialogOfAction(action, AllFeatures);
            Assert.That(expected, Is.Not.Zero, $"action {action} names a dialog");
            foreach (int key in keys.KeysOfAction(action))
            {
                Assert.That(FieldShortcuts.DialogOfKey(keys, key, AllFeatures, out long got), Is.EqualTo(expected), $"key {key}");
                Assert.That(got, Is.EqualTo(action));
                checkedRows++;
            }
        }
        Assert.That(checkedRows, Is.GreaterThan(10), "the default table binds the dialog actions");
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheMinimapActionIsBoundInTheDefaultTable(string variable)
    {
        var keys = Table(variable);
        Assert.That(keys.KeysOfAction(FieldShortcuts.MinimapExtendViewAction), Is.Not.Empty);
        foreach (int key in keys.KeysOfAction(FieldShortcuts.MinimapExtendViewAction))
        {
            Assert.That(keys.IsKeyBoundToAction(key, FieldShortcuts.MinimapExtendViewAction), Is.True);
            Assert.That(FieldShortcuts.DialogOfKey(keys, key, AllFeatures, out _), Is.Zero, "it is polled by the minimap, not a dialog toggle");
        }
    }

    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void ARebindMovesTheShortcutAndTheOldKeyOpensNothing(string variable)
    {
        var keys = Table(variable);
        long action = 400001;                                   // inventory
        int old = keys.KeysOfAction(action).First();
        keys.SetBinding(old, 0, 0, 0, 0);
        int free = 0;                                           // the first named key the default table leaves unbound
        for (int k = 1; k < 0xd0 && free == 0; k++)
            if (k != old && keys.GetKeyAction(k) == 0 && keys.SetBinding(k, 2, action, 0, 0)) free = k;
        Assert.That(free, Is.Not.Zero);
        Assert.That(FieldShortcuts.DialogOfKey(keys, free, AllFeatures, out _), Is.EqualTo(FieldShortcuts.Inventory));
        Assert.That(FieldShortcuts.DialogOfKey(keys, old, AllFeatures, out _), Is.Zero, "the old key no longer opens it");
    }

    [Test]
    public void FeatureGatedRowsOpenOnlyWithTheirFeature()
    {
        Assert.That(FieldShortcuts.DialogOfAction(400018, f => f == FieldShortcuts.FinderFeature), Is.EqualTo(FieldShortcuts.DungeonFinder));
        Assert.That(FieldShortcuts.DialogOfAction(400018, _ => false), Is.EqualTo(FieldShortcuts.DungeonSearch));
        Assert.That(FieldShortcuts.DialogOfAction(400020, _ => false), Is.Zero);
        Assert.That(FieldShortcuts.DialogOfAction(400020, f => f == FieldShortcuts.PvpArenaFeature), Is.EqualTo(FieldShortcuts.PvpArena));
        Assert.That(FieldShortcuts.DialogOfAction(400038, _ => false), Is.Zero);
        Assert.That(FieldShortcuts.DialogOfAction(400038, f => f == FieldShortcuts.LapenshardFeature), Is.EqualTo(FieldShortcuts.Lapenshard));
        Assert.That(FieldShortcuts.DialogOfAction(300001, AllFeatures), Is.Zero, "a movement action opens nothing");
    }

    [Test]
    public void NoKeyTableNoShortcut()
    {
        Assert.That(FieldShortcuts.DialogOfKey(null, 1, AllFeatures, out _), Is.Zero);
        Assert.That(FieldShortcuts.DialogOfKey(KeyTable.Empty, 1, AllFeatures, out _), Is.Zero);
    }
}
