using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The character list as the engine draws it, the window of the desktop and the phone's page, over the real controller
/// (needs MS2_DATA).</summary>
[NonParallelizable]
[DataFixture]
public class CharacterListNativeTests
{
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static GameTables Tables => tablesBySet.Value ??= GameTables.Shared(TestData.Packs(DataSets.Dir()), "en");

    Func<string, string> savedCommon;
    // the times and refusals are common texts
    [SetUp] public void CommonTexts() { savedCommon = MessageBoxData.CommonByKey; MessageBoxData.CommonByKey = key => Tables.Common(key); }
    [TearDown] public void OldCommonTexts() => MessageBoxData.CommonByKey = savedCommon;

    static LobbyCharacterRow Row(string name, string sn, long delete = 0) => new(name, 1, 10, "Lv. 1", "", "2026/11/18", "Tria", sn, delete);
    static readonly LobbyCharacterRow[] three = [Row("A", "11"), Row("B", "12"), Row("C", "13")];

    /// <summary>The list with what it asks the scene for, and a scene that answers a picked character at once.</summary>
    sealed class Rig
    {
        public readonly CharacterListController C = new();
        public readonly List<string> Told = [];
        public readonly WindowHand<PhoneCharacterListWindow, PhoneCharacterListHost> Hand;
        public readonly bool Phone;
        public long Now = 1_000_000;
        public bool Answers = true;

        public Rig(bool phone, LobbyCharacterRow[] rows, Action<CharacterListController> setup = null, PhoneScreen? screen = null, double text = 1)
        {
            Phone = phone;
            C.Characters.AddRange(rows);
            C.ServerNow = () => Now;
            C.ServerTick = () => Now * 1000;
            C.SelectCharacter += sn =>
            {
                Told.Add("select " + sn);
                if (Answers) { C.Previewed(sn.Length > 0 ? sn : null); C.FadeInComplete(); }
            };
            C.GameStart += sn => Told.Add("start " + sn);
            C.CreateCharacter += () => Told.Add("create");
            C.CharacterLimitReached += (id, limit) => Told.Add($"limit {id} {limit}");
            C.DeleteCharacter += () => Told.Add("delete?");
            C.DeleteRequest += sn => Told.Add("delete " + sn);
            C.CancelDeleteRequest += sn => Told.Add("cancel " + sn);
            C.FinalDeleteRequest += sn => Told.Add("final " + sn);
            C.ServerList += () => Told.Add("servers");
            C.ExitToServerList += () => Told.Add("to servers");
            C.QuitToLogin += () => Told.Add("to login");
            C.GameExit += () => Told.Add("exit");
            C.GameOption += () => Told.Add("options");
            C.Swapped += (a, b) => Told.Add($"swap {a} {b}");
            C.ListEmptied += () => Told.Add("empty");
            C.ShowBox = (_, type, tag) => Told.Add($"box {type} {tag}");
            setup?.Invoke(C);
            Hand = new(C, new UiModel(Tables), phone,
                () => { var h = new CharacterListWindowHost(C); return (h, h.Window); },
                kit => { var (h, p) = PhoneCharacterListWindow.For(C, kit); return ((PhoneCharacterListWindow)p, (PhoneCharacterListHost)h); },
                screen, text, PhoneCharacterListWindow.LayoutWidth);
            if (View.Character is { } first) C.Previewed(first.Sn);     // the scene shows the saved one before the list stands
            C.FadeInComplete();
        }

        public CharacterListView View => C.Native;
        /// <summary>What was asked for since the last time.</summary>
        public string Since() { var s = string.Join(", ", Told); Told.Clear(); return s; }

        public void Press(CharacterListSpot spot, string part, int index = 0)
        {
            if (Phone) Hand.Tap(part);
            else Hand.Click(spot, index);
        }
        public void PickRow(int row) => Press(CharacterListSpot.Row, "row " + row, row);
        public void Start() => Press(CharacterListSpot.Start, "start");
        public void Run(double seconds) { Hand.Run(seconds); C.Tick(); }
    }

    static string Names(CharacterListView v) => string.Concat(v.Rows.Select(r => r.Name));

    [Test]
    [GameData]
    public void APickedCharacterIsAskedForOnce([Values] bool phone)
    {
        var r = new Rig(phone, three);
        Assert.That((Names(r.View), r.View.Picked), Is.EqualTo(("ABC", 0)));
        r.Since();
        r.Answers = false;
        r.PickRow(1);
        Assert.That(r.Since(), Is.EqualTo("select 12"));
        r.PickRow(2);
        r.Run(0.5);
        Assert.That((r.Since(), r.View.Picked), Is.EqualTo(("", 1)), "no second one before the first stands there");
        r.C.Previewed("12");
        r.C.FadeInComplete();
        r.Run(0.5);
        r.PickRow(2);
        Assert.That((r.Since(), r.View.Picked), Is.EqualTo(("select 13", 2)));
    }

    [Test]
    [GameData]
    public void StartEntersOnce([Values] bool phone)
    {
        var r = new Rig(phone, three);
        r.PickRow(1);
        r.Run(0.5);
        r.Since();
        r.Start();
        for (int i = 0; i < 3; i++) r.View.Start();
        r.Run(1);
        r.View.Start();
        r.C.EnterKey();
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo("start 12"));
        // the server refused, or is gone: the list is there again and takes a press
        r.C.ShowPopup();
        r.Run(1);
        r.Start();
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo("start 12"));
    }

    [Test]
    [GameData]
    public void TwoClicksOnACharacterStartAndTwoTapsDoNot([Values] bool phone)
    {
        var r = new Rig(phone, three);
        r.Since();
        r.PickRow(1);
        r.PickRow(1);
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo(phone ? "select 12" : "select 12, start 12"));
    }

    [Test]
    [GameData]
    public void TwoClicksOnAFreePlaceMakeACharacterAndTwoTapsDoNot([Values] bool phone)
    {
        var r = new Rig(phone, three, c => c.CharacterLimit = 4);
        r.Since();
        r.PickRow(3);
        r.PickRow(3);
        Assert.That(r.Since(), Is.EqualTo(phone ? "select " : "select , create"));
    }

    [Test]
    [GameData]
    public void AFreePlaceMakesACharacterAndALockedOneNothing([Values] bool phone)
    {
        var r = new Rig(phone, three, c => c.CharacterLimit = 4);
        int locked = 4;
        Assert.That((r.View.IsFree(3), r.View.IsLocked(locked), r.View.Count > locked), Is.EqualTo((true, true, true)));
        r.Since();
        r.View.Pick(locked);
        if (phone) Assert.That(r.Hand.Part("row " + locked).Off, Is.True);
        Assert.That((r.Since(), r.View.Picked), Is.EqualTo(("", 0)));
        r.PickRow(3);
        r.Run(0.5);
        Assert.That(r.View.Creates, Is.True);
        r.Since();
        r.Start();
        Assert.That(r.Since(), Is.EqualTo("create"));
        Assert.That(phone ? r.Hand.Part("delete").Off : !r.Hand.Lit(CharacterListSpot.Delete), Is.True, "nothing to delete on a free place");
    }

    [Test]
    [GameData]
    public void ADeletionWaitsAndIsTakenBackOrFinished([Values] bool phone)
    {
        var r = new Rig(phone, three);
        r.Since();
        r.Press(CharacterListSpot.Delete, "delete");
        Assert.That(r.Since(), Is.EqualTo("delete?"), "it only asks");
        r.C.OnMessageBox(null, 0, "deletePC,wrong");
        Assert.That(r.Since(), Is.EqualTo("box 0 "));
        r.C.OnMessageBox(null, 0, "deletePC,a");
        r.C.OnMessageBox(null, 0, "deletePC,a");
        Assert.That(r.Since(), Is.EqualTo("delete 11"));

        r.C.OnBeginDelete("11", 0, r.Now + 90);
        r.Run(0.5);
        Assert.That((r.View.Rows[0].Delete, r.View.Picked, r.Since()), Is.EqualTo((CharacterDelete.Waiting, 1, "select 12")), "the next one is picked");
        r.View.Pick(0);
        Assert.That(r.View.Picked, Is.EqualTo(1), "a waiting one cannot be picked");
        string wait = r.View.Rows[0].Wait;
        r.Now += 30;
        r.Run(0.1);
        Assert.That(r.View.Rows[0].Wait, Is.Not.EqualTo(wait), "the time goes down");
        if (phone) Assert.That(r.Hand.Says(), Does.Contain(r.View.Rows[0].Wait));

        r.Press(CharacterListSpot.CancelDelete, "cancel 11");
        Assert.That(r.Since(), Is.EqualTo("cancel 11"));
        r.C.OnCancelDelete("11", 0);
        Assert.That(r.View.Rows[0].Delete, Is.EqualTo(CharacterDelete.None));

        r.C.OnBeginDelete("11", 0, r.Now + 5);
        r.Now += 6;
        r.Run(0.1);
        Assert.That(r.View.Rows[0].Delete, Is.EqualTo(CharacterDelete.Ready));
        r.Since();
        r.Press(CharacterListSpot.Restore, "restore 11");
        r.Run(0.5);
        r.Press(CharacterListSpot.FinalDelete, "delete 11");
        Assert.That(r.Since(), Is.EqualTo("box 1 revivalChar,11, box 1 finalDelete,11"));
        r.C.OnMessageBox(null, 0, "finalDelete,11");
        r.C.OnMessageBox(null, 0, "finalDelete,11");
        Assert.That(r.Since(), Is.EqualTo("final 11"));
        r.C.OnDeleteEntry(1, "11");
        Assert.That((r.Since(), Names(r.View)), Is.EqualTo(("box 0 ", "ABC")), "refused: it says why and the character stays");
        r.C.OnMessageBox(null, 0, "finalDelete,11");
        r.C.OnDeleteEntry(0, "11");
        r.Run(0.2);
        Assert.That((Names(r.View), r.View.Character.Name), Is.EqualTo(("BC", "B")), "the picked one stays picked");
        r.Since();
        r.Start();
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo("start 12"));
    }

    [Test]
    [GameData]
    public void ADeletionAnsweredForAListBuiltWithoutTheCharacterSaysNothing([Values] bool phone)
    {
        var r = new Rig(phone, three);
        var folders = new List<string>();
        r.C.RemoveCharacterFolder += folders.Add;
        r.C.OnMessageBox(null, 0, "deletePC,a");
        r.Since();
        r.C.OnDeleteEntry(0, "99");
        Assert.That((r.Since(), Names(r.View), string.Join(",", folders)), Is.EqualTo(("", "ABC", "99")));
        r.C.OnMessageBox(null, 0, "deletePC,a");
        Assert.That(r.Since(), Is.EqualTo("delete 11"), "the next deletion can be asked for");
    }

    [Test]
    [GameData]
    public void ACharacterThatWaitsForItsDeletionNeitherStartsNorIsDeletedAgain([Values] bool phone)
    {
        // every character waits and no place is free, so none can be picked in its place
        var r = new Rig(phone, [Row("A", "11"), Row("B", "12", 1_000_000 + 900)], c => c.CharacterLimit = 2);
        r.C.OnBeginDelete("11", 0, r.Now + 90);
        r.Run(0.5);
        Assert.That((r.View.Character, r.View.CanStart, r.View.CanDelete), Is.EqualTo(((CharacterRow)null, false, false)));
        r.Since();
        r.View.Start();
        r.View.Delete();
        r.Run(1);
        Assert.That(r.Since(), Does.StartWith("limit ").And.Not.Contains("start").And.Not.Contains("delete"), "the button makes a new one, for which there is no place");
    }

    [Test]
    [GameData]
    public void NothingElseIsTakenWhileACharacterIsBroughtIn([Values] bool phone)
    {
        var r = new Rig(phone, three) { Answers = false };
        r.Since();
        r.PickRow(1);
        Assert.That(r.Since(), Is.EqualTo("select 12"));
        r.View.Pick(2);
        r.View.Step(1);
        r.View.Delete();
        r.View.Move(1);
        r.View.Exit();
        r.View.Options();
        r.Run(0.5);
        Assert.That((r.Since(), r.View.Picked, Names(r.View)), Is.EqualTo(("", 1, "ABC")));
        r.C.Previewed("12");
        r.C.FadeInComplete();
        r.View.Delete();
        Assert.That(r.Since(), Is.EqualTo("delete?"), "and all of it again once the character stands");
    }

    [Test]
    [GameData]
    public void InStreamerModeNoNameIsDrawn([Values] bool phone)
    {
        var r = new Rig(phone, [Row("Ara", "11"), Row("Bra", "12", 1_000_000 + 90_000), Row("Cra", "13")]);
        r.C.Model.StreamerMode = () => true;
        r.C.RefreshLobby();
        r.C.OnNameChanged(1, "13", "Dra");
        r.Run(0.5);
        Assert.That(r.View.Rows.Take(3).Select(x => x.Name), Is.EqualTo(new[] { "Player 1", "Player 2", "Player 4" }).Or.EqualTo(new[] { "Player 1", "Player 2", "Player 3" }));
        Assert.That(r.View.Character?.Name, Does.StartWith("Player "));
        if (phone)
            Assert.That(r.Hand.Page.Areas.SelectMany(a => a.List == null ? a.Parts : a.Parts.Concat(a.List.Parts)).SelectMany(p => p.Texts).Select(t => t.Text),
                Has.None.Contains("Ara").And.None.Contains("Bra").And.None.Contains("Dra").And.Some.Contains("Player 1"));
        Assert.That(r.C.Characters.Select(c => c.CharName), Is.EqualTo(new[] { "Ara", "Bra", "Dra" }), "what is typed and saved is the real name");
    }

    [Test]
    [GameData]
    public void TheDeletionIsAboutTheCharacterThatStandsThere([Values] bool phone)
    {
        var r = new Rig(phone, [Row("A", "11", 999_000), Row("B", "12"), Row("C", "13")], c => c.SavedSn = "12");
        Assert.That((r.View.Picked, r.C.PreviewSn), Is.EqualTo((1, "12")));
        r.C.OnDeleteEntry(0, "11");
        Assert.That((r.View.Picked, r.C.PreviewSn), Is.EqualTo((0, "12")), "one above it is gone");
    }

    [Test]
    [GameData]
    public void TheLastCharacterGoneLeavesAPlaceForANewOne([Values] bool phone)
    {
        var r = new Rig(phone, [Row("A", "11")]);
        r.C.OnDeleteEntry(0, "11");
        r.Run(0.5);
        Assert.That(r.Since(), Does.Contain("empty"));
        Assert.That((r.View.Rows.Count, r.View.Creates), Is.EqualTo((0, true)));
        r.Start();
        Assert.That(r.Since(), Does.Contain("create"));
    }

    [Test]
    [GameData]
    public void ADeletedCharacterSavedAsTheLastPlayedIsNotShown([Values] bool phone)
    {
        var r = new Rig(phone, [Row("A", "11", 1_000_500), Row("B", "12")], c => c.SavedSn = "11");
        Assert.That((r.View.Picked, r.View.Rows[0].Delete), Is.EqualTo((1, CharacterDelete.Waiting)));
        Assert.That(r.Since(), Does.EndWith("select 12"));
    }

    [Test]
    [GameData]
    public void TheOrderChangesAndThePickedCharacterStaysPicked([Values] bool phone)
    {
        var r = new Rig(phone, three);
        r.Since();
        r.Press(CharacterListSpot.MoveDown, "down");
        Assert.That((r.Since(), Names(r.View), r.View.Picked), Is.EqualTo(("swap 0 1", "BAC", 1)));
        r.Press(CharacterListSpot.MoveUp, "up");
        Assert.That((r.Since(), Names(r.View), r.View.Picked), Is.EqualTo(("swap 1 0", "ABC", 0)));
        r.View.Move(-1);
        r.PickRow(2);
        r.Run(0.5);
        r.Since();
        r.View.Move(1);
        Assert.That((r.Since(), Names(r.View)), Is.EqualTo(("", "ABC")), "not past the last character");
    }

    [Test]
    [GameData]
    public void TheOtherButtonsLeaveOnce([Values] bool phone)
    {
        var r = new Rig(phone, three, c => c.ServerListEnabled = true);
        r.Since();
        r.Press(CharacterListSpot.Option, "options");
        r.Press(CharacterListSpot.Exit, "exit");
        Assert.That(r.Since(), Is.EqualTo("options, exit"));
        r.Press(CharacterListSpot.ServerList, "servers");
        r.View.PickServers();
        r.Run(1);
        r.View.PickServers();
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo("servers, to servers").Or.EqualTo("servers, to login"));
    }

    [Test]
    [GameData]
    public void TheOtherFormGoesOnWhereThisOneWas([Values] bool phone)
    {
        var r = new Rig(phone, three);
        r.PickRow(2);
        r.Run(0.5);
        r.C.OnBeginDelete("11", 0, r.Now + 500);
        var before = r.View;
        r.Hand.Switch(!phone);
        r.C.FadeInComplete();
        Assert.That(r.View, Is.Not.SameAs(before));
        Assert.That((r.View.Character?.Name, r.View.Rows[0].Delete), Is.EqualTo(("C", CharacterDelete.Waiting)));
        r.Since();
        r.View.Start();
        r.Run(1);
        Assert.That(r.Since(), Is.EqualTo("start 13"));
    }

    [Test]
    [GameData]
    public void ManyCharactersCostNoMoreThanWhatIsShown()
    {
        var r = new Rig(false, [.. Enumerable.Range(0, 60).Select(i => Row("N" + i, (100 + i).ToString()))]);
        var list = r.Hand.Pc.Lists[0];
        Assert.That(list.End - list.First, Is.LessThan(12), "only the rows in sight are drawn");
        for (int i = 0; i < 59; i++) Assert.That(r.View.Step(1), Is.True);
        Assert.That((r.View.Picked, list.End), Is.EqualTo((59, 60)), "the last one is reached with the keys and in sight");
    }

    [Test]
    [GameData]
    public void AGamepadReachesEveryPlace()
    {
        var r = new Rig(false, three, c => { c.CharacterLimit = 5; c.ServerListEnabled = true; });
        r.C.OnBeginDelete("12", 0, r.Now + 500);
        r.C.OnBeginDelete("13", 0, r.Now);
        r.Hand.PadReachesAll();
    }

    [Test]
    [GameData]
    public void ThePageFitsEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        var r = new Rig(true, three, c => c.ServerListEnabled = true, BoardHand.Screens[screen], text);
        r.Hand.PartsFit("at the opening");
        r.C.OnBeginDelete("12", 0, r.Now + 500_000);
        r.C.OnBeginDelete("13", 0, r.Now);
        r.View.ShowBurning();
        r.Hand.PartsFit("with deletions and the event");
    }

    [Test]
    [GameData]
    public void AtRestItCostsNothing([Values] bool phone) => new Rig(phone, three).Hand.RestsForNothing();
}
