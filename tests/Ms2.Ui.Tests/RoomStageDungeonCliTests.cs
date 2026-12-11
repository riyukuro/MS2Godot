using System.Xml.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>RoomStageDungeonCli (roomstagedungeoncli.cpp) and DungeonMissionCli (dungeonmissioncli.cpp): the packet modes and the stage's questions. No test needs data and none asserts a language-specific string.</summary>
[DataFixture]
public class RoomStageDungeonCliTests
{
    static DungeonMissionTable Missions() => new(XElement.Parse(
        "<ms2><DungeonMission id='1' type='PlayTime' maxScore='30'/><DungeonMission id='2' type='DeathCount' maxScore='20' applyCount='2'/>" +
        "<DungeonMission id='3' type='LimitUserCount' maxScore='10'/><DungeonMission id='4' type='NoSuchClass' maxScore='5'/>" +
        "<DungeonMission id='5' type='Trigger' maxScore='15' applyCount='3' isPenaltyType='true'/></ms2>"), null);

    static DungeonRoomTable Rooms() => new(f => f switch
    {
        "DungeonConfig.xml" => XElement.Parse("<ms2><DungeonConfig><MissionRank><group id='3' maxScore='100'><rank score='10'/><rank score='20'/><rank score='30'/></group></MissionRank></DungeonConfig></ms2>"),
        "DungeonRoom.xml" => XElement.Parse("<ms2><dungeonRoom dungeonRoomID='21001001' groupType='3'/></ms2>"),
        _ => null,
    }, null, null, null);

    static RoomStageDungeonCli Stage(int stage = 0, bool flag = true) => new(21001001, stage, flag, Rooms(), Missions());

    static ByteReader R(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    static void Init(RoomStageDungeonCli s, params (int id, short score)[] m)
    {
        s.OnPacket(R(w =>
        {
            w.WriteByte(0); w.WriteInt(m.Length);
            foreach (var (id, score) in m)
            {
                w.WriteInt(id); w.WriteShort(score);
                if (id == 1) { w.WriteLong(111); w.WriteLong(222); }
                else if (id == 2 || id == 5) w.WriteShort(1);
            }
        }));
    }

    [Test]
    public void TheStageKnowsItsRoomStageAndFlag()
    {
        var s = Stage(0, true);
        Assert.That((s.Room?.Id, s.Stage, s.Flag, s.IsStageFlagSet), Is.EqualTo((21001001u, 0, true, true)));
        Assert.That(Stage(1, true).IsStageFlagSet, Is.False, "only stage 0");
        Assert.That(Stage(0, false).IsStageFlagSet, Is.False);
        Assert.That(new RoomStageDungeonCli(7, 0, true, Rooms(), Missions()).Room, Is.Null, "a room the table lacks");
    }

    [Test]
    public void ModeZeroCreatesTheMissionsAndReadsEachBodyByItsClass()
    {
        var s = Stage();
        Init(s, (1, 5), (2, 7), (3, 4));
        Assert.That(s.Missions.Select(m => m.Id), Is.EqualTo(new uint[] { 1, 2, 3 }));
        var play = s.FindMission(1);
        Assert.That((play.Score, play.Time1, play.Time2), Is.EqualTo(((short)5, 111UL, 222UL)));
        Assert.That((s.FindMission(2).Score, s.FindMission(2).Count), Is.EqualTo(((short)7, (short)1)));
        Assert.That((s.FindMission(3).Score, s.FindMission(3).Count), Is.EqualTo(((short)4, (short)0)), "LimitUserCount reads the score only");
        Assert.That((s.Score, s.MaxScore), Is.EqualTo((16, 60)));
    }

    [Test]
    public void ModeZeroDropsTheOldMissionsAndStopsAtAMissionTheClientCannotCreate()
    {
        var s = Stage();
        Init(s, (1, 5));
        s.OnPacket(R(w => { w.WriteByte(0); w.WriteInt(3); w.WriteInt(3); w.WriteShort(2); w.WriteInt(4); w.WriteShort(9); w.WriteInt(9); w.WriteShort(1); }));
        Assert.That(s.Missions.Select(m => m.Id), Is.EqualTo(new uint[] { 3 }), "id 4 has no class: the list ends there; id 1 is gone");
        s.OnPacket(R(w => { w.WriteByte(0); w.WriteInt(1); w.WriteInt(99); }));
        Assert.That(s.Missions, Is.Empty, "an unknown id ends the list too");
    }

    [Test]
    public void ModeOneUpdatesTheNamedMissionsAndStopsAtAnUnknownId()
    {
        var s = Stage();
        Init(s, (2, 1), (3, 1));
        s.OnPacket(R(w => { w.WriteByte(1); w.WriteInt(3); w.WriteInt(2); w.WriteShort(8); w.WriteShort(2); w.WriteInt(99); w.WriteInt(3); w.WriteShort(9); }));
        Assert.That((s.FindMission(2).Score, s.FindMission(2).Count), Is.EqualTo(((short)8, (short)2)));
        Assert.That(s.FindMission(3).Score, Is.EqualTo(1), "the packet stopped at the unknown id (the count said 3)");
    }

    [Test]
    public void ModeTwoSyncsAllInOrderAndStopsAtADifferentCountOrId()
    {
        var s = Stage();
        Init(s, (2, 1), (3, 1));
        s.OnPacket(R(w => { w.WriteByte(2); w.WriteInt(2); w.WriteInt(2); w.WriteShort(5); w.WriteShort(1); w.WriteInt(3); w.WriteShort(6); }));
        Assert.That((s.FindMission(2).Score, s.FindMission(3).Score), Is.EqualTo(((short)5, (short)6)));
        s.OnPacket(R(w => { w.WriteByte(2); w.WriteInt(3); w.WriteInt(2); w.WriteShort(9); w.WriteShort(1); }));
        Assert.That(s.FindMission(2).Score, Is.EqualTo(5), "a different count: nothing read");
        s.OnPacket(R(w => { w.WriteByte(2); w.WriteInt(2); w.WriteInt(2); w.WriteShort(7); w.WriteShort(1); w.WriteInt(9); w.WriteShort(1); }));
        Assert.That((s.FindMission(2).Score, s.FindMission(3).Score), Is.EqualTo(((short)7, (short)6)), "the first mission was updated before the id mismatch");
    }

    [Test]
    public void ModesThreeAndFourSetTheStageAndTheFlagAndModeFiveGivesUp()
    {
        var s = Stage(0, false);
        s.OnPacket(R(w => { w.WriteByte(3); w.WriteByte(2); }));
        s.OnPacket(R(w => { w.WriteByte(4); w.WriteBool(true); }));
        Assert.That((s.Stage, s.Flag), Is.EqualTo((2, true)));
        int gaveUp = 0; s.GaveUp += () => gaveUp++;
        s.OnPacket(R(w => w.WriteByte(5)));
        s.OnPacket(R(w => w.WriteByte(6)));
        Assert.That(gaveUp, Is.EqualTo(1), "mode 6 and above do nothing");
    }

    [Test]
    public void TheRankIsTheRoomsRankOfTheScoreAndZeroWithoutTheRoom()
    {
        var s = Stage();
        Init(s, (1, 25), (3, 5));
        Assert.That(s.Score, Is.EqualTo(30));
        Assert.That(s.Rank, Is.EqualTo(3), "DungeonRoomTable.GetRank of 30");
        Assert.That(new RoomStageDungeonCli(7, 0, true, Rooms(), Missions()).Rank, Is.Zero);
    }

    [Test]
    public void TheMissionAnswersMaxScoreAndPenaltyClearedByTheClientsRules()
    {
        var s = Stage();
        Init(s, (3, 10), (5, 15), (2, 20));
        Assert.That(s.FindMission(3).IsMaxScore, Is.True);
        Assert.That(s.FindMission(5).IsMaxScore, Is.False, "never for a penalty mission");
        Assert.That(s.FindMission(2).IsMaxScore, Is.True);
        Assert.That(s.FindMission(2).IsPenaltyCleared, Is.False, "the client's test needs a step count below 0");
    }

    [Test]
    [GameData]
    public void EveryMissionOfEveryRoomHasAClientClass()
    {
        // The whole list: DungeonMissionCli.Create (@0x140b1dd30) gives null for a type the client has no class of, and the stage's packet list stops there.
        var d = DataSets.Dir();
        using var packs = new Ms2.Formats.Pack.PackSet(d);
        var missions = new DungeonMissionTable(packs);
        var rooms = new DungeonRoomTable(packs, new Ms2.Formats.World.ClientConstants(System.Array.Empty<KeyValuePair<string, string>>()));
        var used = new SortedSet<uint>();
        foreach (var room in rooms.RoomList)
            foreach (uint id in room.Missions()) used.Add(id);
        Assert.That(used, Is.Not.Empty);
        Assert.That(used.Where(id => DungeonMissionCli.Create(missions, id) == null).ToList(), Is.Empty, "missions a room names that the client cannot create");
    }

    // The common strings the row text formats: the client's s_dungeonMission_ingame_misison_normal / success / fail, with markers instead of the languages' markup.
    static string Common(string key) => key switch
    {
        "s_dungeonMission_ingame_misison_normal" => "N[{0}|{1}]",
        "s_dungeonMission_ingame_misison_success" => "S[{0}|{1}]",
        "s_dungeonMission_ingame_misison_fail" => "F[{0}|{1}]",
        _ => "",
    };

    [Test]
    public void ARowOfAMissionWithoutStepsShowsOnlyItsName()
    {
        // DungeonMissionCli::vfunc_4 (@0x140b1df70): the normal string with the name and an empty count (PlayTime, LimitUserCount)
        var s = Stage();
        Init(s, (1, 5), (3, 10));
        Assert.That(s.FindMission(1).Text("Time", Common), Is.EqualTo("N[Time|]"));
        Assert.That(s.FindMission(3).Text("Party", Common), Is.EqualTo("N[Party|]"), "also at the max score: no colour");
    }

    [Test]
    public void ACountedRowShowsItsStepsAndTurnsSuccessAtTheTotal()
    {
        // DungeonMissionEvent::vfunc_4 (@0x140b1e560): (count/total); success once the count reaches the total. Mission 2: applyCount 2.
        var s = Stage();
        Init(s, (2, 0));
        var m = s.FindMission(2);
        Assert.That(m.Text("Kill", Common), Is.EqualTo("N[Kill|(1/2)]"), "the packet's count is 1");
        s.OnPacket(R(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(2); w.WriteShort(0); w.WriteShort(2); }));
        Assert.That(m.Text("Kill", Common), Is.EqualTo("S[Kill|(2/2)]"));
        s.OnPacket(R(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(2); w.WriteShort(0); w.WriteShort(5); }));
        Assert.That(m.Text("Kill", Common), Is.EqualTo("S[Kill|(5/2)]"), "past the total stays a success");
    }

    [Test]
    public void APenaltyRowCountsDownAndTurnsFailAtTheTotal()
    {
        // the penalty branch: (left/total) with left = total - count, fail once the count reaches the total. Mission 5: applyCount 3, penalty.
        var s = Stage();
        Init(s, (5, 0));
        var m = s.FindMission(5);
        Assert.That(m.Text("Trap", Common), Is.EqualTo("N[Trap|(2/3)]"), "count 1");
        s.OnPacket(R(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(5); w.WriteShort(0); w.WriteShort(3); }));
        Assert.That(m.Text("Trap", Common), Is.EqualTo("F[Trap|(0/3)]"));
        s.OnPacket(R(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(5); w.WriteShort(0); w.WriteShort(0); }));
        Assert.That(m.Text("Trap", Common), Is.EqualTo("N[Trap|(3/3)]"), "nothing lost yet");
    }

    [Test]
    [GameData]
    public void EveryMissionRowOfTheDataSetReadsWithItsNameAndCountText()
    {
        // The whole list, with the data set's own strings: every mission a client class exists for gives a row that holds its name and, for an
        // Event class, the count text of a fresh mission ((0/total), a penalty mission (total/total)); the rows with no name text are counted.
        var d = DataSets.Dir();
        using var packs = new Ms2.Formats.Pack.PackSet(d);
        var tables = GameTables.Shared(packs, "en");
        var missions = tables.DungeonMissions;
        int rows = 0, noName = 0, counted = 0, penalty = 0;
        var wrong = new List<string>();
        foreach (var data in missions.All)
        {
            var m = DungeonMissionCli.Create(missions, data.Id);
            if (m == null) continue;
            m.Read(R(w => { w.WriteShort(0); if (m.Body == DungeonMissionCli.BodyKind.PlayTime) { w.WriteLong(0); w.WriteLong(0); } else if (m.Body == DungeonMissionCli.BodyKind.Event) w.WriteShort(0); }));
            string name = tables.DungeonMissionName(data.Id);
            string text = m.Text(name, tables.Common);
            rows++;
            if (name == "") noName++;
            if (!text.Contains(name)) wrong.Add($"{data.Id}: name missing in '{text}'");
            if (m.Body == DungeonMissionCli.BodyKind.Event)
            {
                counted++;
                if (data.IsPenaltyType) penalty++;
                string want = data.IsPenaltyType ? $"({data.ApplyCount}/{data.ApplyCount})" : $"(0/{data.ApplyCount})";
                if (!text.Contains(want)) wrong.Add($"{data.Id}: '{want}' missing in '{text}'");
            }
            else if (text != Ms2.Quest.ClientFormat.Format(tables.Common("s_dungeonMission_ingame_misison_normal"), name, "")) wrong.Add($"{data.Id}: a count in '{text}'");
        }
        TestContext.WriteLine($"{rows} mission rows with a client class, {counted} counted ({penalty} penalty), {noName} without a name text");
        Assert.That(rows, Is.GreaterThan(0));
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>LiveSession.DungeonSweep stands in the lobby's type-9 enter portal and uses it through PortalAction
    /// (actionkeyobject.cpp:853, mypc.cpp:2772) instead of sending a bare RoomDungeonPortalRequest from lobby spawn.</summary>
    [Test]
    public void DungeonSweepWalksIntoLobbyEnterPortal()
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "game", "net", "LiveSession.DungeonSweep.cs")))
            dir = Path.GetDirectoryName(dir);
        Assert.That(dir, Is.Not.Null, "repo root containing game/net/LiveSession.DungeonSweep.cs");
        string src = File.ReadAllText(Path.Combine(dir!, "game", "net", "LiveSession.DungeonSweep.cs"));
        int start = src.IndexOf("if (FieldId is int lf && !row.Fields.Contains(lf))", StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0));
        int end = src.IndexOf("if (FieldId is not int fid", start, StringComparison.Ordinal);
        string step = src.Substring(start, end - start);
        Assert.That(step, Does.Contain("p.Type == 9"));
        Assert.That(step, Does.Contain("StandInPortal("));
        Assert.That(step, Does.Contain("LivePortalUse()"));
    }
}
