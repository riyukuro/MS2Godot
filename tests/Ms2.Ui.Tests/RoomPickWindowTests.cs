using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using SettingBench = PlainBench<DungeonSearchSettingController, RoomPickWindow, PhoneRoomPickWindow, RoomPickModel>;
using SelectBench = PlainBench<DungeonSearchSelectController, RoomPickWindow, PhoneRoomPickWindow, RoomPickModel>;

/// <summary>The two pickers of dungeon rooms in the engine's own window, on the desktop and on a phone: the rooms and their colours, the
/// ticks, the groups, the "recommended" button and what OK gives. No test asserts a language-specific string.</summary>
[DataFixture]
public class RoomPickWindowTests
{
    static readonly bool[] Forms = { false, true };

    static GameTables Tables => GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");
    static List<uint> Group(params int[] groups) => groups.SelectMany(static g => Tables.DungeonRooms.GetGroupRooms(g)).Select(static r => r.Id).ToList();

    HashSet<uint> enterable;
    bool player;
    List<(int Page, uint[] Ids)> applied;

    [SetUp]
    public void SetUp() => (enterable, player, applied) = ([], true, []);

    SettingBench Setting(bool phone, IEnumerable<uint> picked = null, double text = 1, PhoneScreen? screen = null)
    {
        var tables = Tables;
        var c = new DungeonSearchSettingController
        {
            RoomTable = () => tables.DungeonRooms, CanEnterRoom = id => enterable.Contains(id), HasLocalPlayer = () => player,
            ApplyBookmarks = ids => applied.Add((0, ids.ToArray())),
        };
        c.SetSelected(picked ?? []);
        return new(c, new UiModel(tables), static c => new RoomPickWindowHost(c), static kit => new PhoneRoomPickWindow(kit), phone, text, screen);
    }

    SelectBench Select(bool phone, int page, IReadOnlyCollection<uint> picked = null, double text = 1, PhoneScreen? screen = null)
    {
        var tables = Tables;
        var c = new DungeonSearchSelectController
        {
            RoomTable = () => tables.DungeonRooms, CanEnterRoom = id => enterable.Contains(id), HasLocalPlayer = () => player,
            ApplyRooms = (n, ids) => { applied.Add((n, ids.ToArray())); return true; },
        };
        c.InitSelection(page, Group(page), picked);
        return new(c, new UiModel(tables), static c => new RoomPickWindowHost(c), static kit => new PhoneRoomPickWindow(kit), phone, text, screen);
    }

    static void Tick<C>(PlainBench<C, RoomPickWindow, PhoneRoomPickWindow, RoomPickModel> b, int row, int times = 1) where C : UiController, IPlainOwner<RoomPickModel>
    {
        if (b.Phone != null) { b.Tap("room " + b.Model.Rows[row].Id, times); return; }
        b.Pc.List.Show(row, (int)RoomPickWindow.RowHeight);
        b.Press(RoomPickWindow.Rows.X + 40, b.Pc.List.YOf(row) + 15, times);
    }

    static void Ok<C>(PlainBench<C, RoomPickWindow, PhoneRoomPickWindow, RoomPickModel> b, int times = 1) where C : UiController, IPlainOwner<RoomPickModel>
    {
        if (b.Phone != null) b.Tap("ok", times); else b.Press(RoomPickWindow.OkButton, times);
    }

    static void PickGroup(SettingBench b, int group)
    {
        if (b.Phone != null) { b.Tap("group " + group); return; }
        b.Press(RoomPickWindow.GroupBox);
        Assert.That(b.Pc.GroupsOpen, Is.True, "the box opens");
        b.Press(RoomPickWindow.GroupBox.X + 40, RoomPickWindow.ChoicesY + 1 + (group + 0.5) * RoomPickWindow.ChoiceHeight);
        Assert.That(b.Pc.GroupsOpen, Is.False, "and closes with the choice");
    }

    [Test, GameData]
    public void TheRoomsOfBothGroupsStandInTheTablesOrder()
    {
        foreach (bool phone in Forms)
        {
            var ids = Group(1, 2);
            enterable.Add(ids[0]);
            var b = Setting(phone);
            Assert.That(b.Model.Rows.Select(static r => r.Id), Is.EqualTo(ids));
            Assert.That(b.Model.Rows.Select(static r => r.Open), Is.EqualTo(ids.Select(id => id == ids[0])), "only the first can be entered");
            Assert.That(b.Model.Rows.All(static r => r.Text.Length > 0));
            Assert.That(b.Model.Groups, Has.Count.EqualTo(DungeonSearchSettingController.GroupRows));
        }
    }

    [Test, GameData]
    public void ATickIsTurnedOnceByEveryPressAndOutlivesTheGroup()
    {
        foreach (bool phone in Forms)
        {
            var (one, two) = (Group(1), Group(2));
            var other = two.Take(1).ToList();   // a data set may have no room in the second group
            var b = Setting(phone, other);
            Tick(b, 0);
            Assert.That(b.C.Selected, Is.EquivalentTo(other.Prepend(one[0])));
            Tick(b, 0);
            Assert.That(b.C.Selected, Is.EquivalentTo(other), "off again");
            Tick(b, 0);
            Assert.That(b.C.Selected, Is.EquivalentTo(other.Prepend(one[0])), "and on");
            PickGroup(b, 2);
            Assert.That((b.C.Group, b.Model.Group), Is.EqualTo((2, 2)));
            Assert.That(b.Model.Rows.Select(static r => r.Id), Is.EqualTo(two));
            if (two.Count > 0)
            {
                Assert.That(b.Model.IsTicked(0), Is.True);
                Tick(b, 0);
            }
            PickGroup(b, 1);
            Assert.That(b.Model.Rows.Select(static r => r.Id), Is.EqualTo(one));
            Assert.That(b.C.Selected, Is.EqualTo(new[] { one[0] }));
        }
    }

    [Test, GameData]
    public void OkGivesTheTicksOnceHoweverOftenItIsPressed()
    {
        foreach (bool phone in Forms)
        {
            applied.Clear();
            var ids = Group(1, 2);
            var b = Setting(phone, [ids[1]]);
            Tick(b, 0);
            Ok(b, 2);
            Assert.That(applied, Has.Count.EqualTo(1));
            Assert.That(applied[0].Ids, Is.EquivalentTo(new[] { ids[0], ids[1] }));
            Assert.That(b.C.IsClosed || b.C.CloseRuns, Is.True);
        }
    }

    [Test, GameData]
    public void ClosingGivesNothing()
    {
        foreach (bool phone in Forms)
        {
            var b = Setting(phone, Group(1));
            if (phone) b.Tap("cancel"); else b.Press(RoomPickWindow.CancelButton);
            b.Settle();
            Assert.That((b.C.IsClosed, applied.Count), Is.EqualTo((true, 0)));
            var s = Select(phone, 1);
            if (phone) s.Tap("cancel"); else s.Press(RoomPickWindow.CancelButton);
            s.Settle();
            Assert.That((s.C.IsClosed, applied.Count), Is.EqualTo((true, 0)));
        }
    }

    [Test, GameData]
    public void WithoutALocalPlayerTheListIsEmpty()
    {
        foreach (bool phone in Forms)
        {
            player = false;
            Assert.That(Setting(phone).Model.Rows, Is.Empty);
            Assert.That(Select(phone, 1).Model.Rows, Is.Empty);
        }
    }

    [Test, GameData]
    public void EscapeClosesTheOpenGroupListFirst()
    {
        var b = Setting(false);
        b.Press(RoomPickWindow.GroupBox);
        Assert.That(b.C.EscapeKey(), Is.True);
        Assert.That((b.Pc.GroupsOpen, b.C.IsClosed), Is.EqualTo((false, false)));
        b.Press(RoomPickWindow.GroupBox);
        b.Press(RoomPickWindow.Rows.X + 40, RoomPickWindow.Rows.Y + 9 * RoomPickWindow.RowHeight);
        Assert.That((b.Pc.GroupsOpen, b.C.Selected.Count), Is.EqualTo((false, 0)), "a press beside the list only closes it");
        Assert.That(b.Pc.Back(), Is.False, "nothing of its own is open any more");
        b.C.EscapeKey();
        b.Settle();
        Assert.That((b.C.IsClosed, applied.Count), Is.EqualTo((true, 0)), "the next one closes the window");
    }

    [Test, GameData]
    public void RecommendedMeansEveryRoomAndATickEndsIt([Values(1, 2)] int page)
    {
        foreach (bool phone in Forms)
        {
            applied.Clear();
            var ids = Group(page);
            if (ids.Count == 0) Assert.Pass("no room of this data set is in the group");
            var b = Select(phone, page);
            Assert.That((b.Model.All, b.Model.HasGroups), Is.EqualTo((true, false)));
            Assert.That(b.Model.Rows.Select(static r => r.Id), Is.EqualTo(ids));
            Assert.That(Enumerable.Range(0, ids.Count).All(b.Model.IsTicked), "every room is ticked at first");
            Tick(b, 0);
            Assert.That((b.Model.All, b.Model.IsTicked(0)), Is.EqualTo((false, false)));
            Assert.That(b.C.Selected, Is.EquivalentTo(ids.Skip(1)));
            if (phone) b.Tap("recommended"); else b.Press(RoomPickWindow.AllBox);
            Assert.That((b.Model.All, b.C.Selected.Count), Is.EqualTo((true, ids.Count)));
            if (phone) b.Tap("recommended"); else b.Press(RoomPickWindow.AllBox);
            Assert.That((b.Model.All, b.C.Selected.Count), Is.EqualTo((true, ids.Count)), "a second press changes nothing");
            Ok(b, 2);
            Assert.That(applied, Has.Count.EqualTo(1));
            Assert.That((applied[0].Page, applied[0].Ids.Length), Is.EqualTo((page, 0)), "no list: every room");
        }
    }

    [Test, GameData]
    public void PickedRoomsComeBackAndAreGiven()
    {
        foreach (bool phone in Forms)
        {
            applied.Clear();
            var ids = Group(1);
            var b = Select(phone, 1, [ids[^1]]);
            Assert.That((b.Model.All, b.Model.IsTicked(ids.Count - 1), b.Model.IsTicked(0)), Is.EqualTo((false, true, false)));
            Ok(b);
            Assert.That(applied.Single().Ids, Is.EqualTo(new[] { ids[^1] }));
        }
    }

    [Test, GameData]
    public void ThePadReachesTheRoomsAndTheButtons()
    {
        Select(false, 1).Pad();
        var b = Setting(false);
        b.Pad();
        Assert.That((RoomPickPart)PadWalk.On(b.Host).At.Kind, Is.EqualTo(RoomPickPart.Row));
    }

    [Test, GameData]
    public void EverythingFitsThePhone([Values(1, 2)] double text)
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
        {
            var b = Setting(true, null, text, screen);
            b.FitsFingers();
            var s = Select(true, 1, null, text, screen);
            s.FitsFingers();
        }
    }

    [Test, GameData]
    public void TheWindowsStayWholeOnEveryStage()
    {
        Setting(false).StaysWhole();
        Select(false, 1).StaysWhole();
    }

    [Test, GameData]
    public void AWindowDrawnAnewKeepsTheTicksAndTheGroup()
    {
        var two = Group(2);
        var b = Setting(false, two.Take(1));
        PickGroup(b, 2);
        Assert.That(b.C.Group, Is.EqualTo(2));
        b = new(b.C, new UiModel(Tables), static c => new RoomPickWindowHost(c), static kit => new PhoneRoomPickWindow(kit), phone: true);
        Assert.That((b.Model.Group, b.Model.IsTicked(0), b.Model.Rows.Count), Is.EqualTo((2, two.Count > 0, two.Count)));
    }
}
