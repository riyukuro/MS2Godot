using System.Xml.Linq;
using Maple2.PacketLib.Tools;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class HudTests
{
    static RoomStageDungeonCli DungeonStage(out Action<Action<ByteWriter>> send)
    {
        var missions = new DungeonMissionTable(XElement.Parse(
            "<ms2><DungeonMission id='1' type='PlayTime' maxScore='30'/><DungeonMission id='2' type='KillNpc' maxScore='20' applyCount='3'/>" +
            "<DungeonMission id='3' type='Trigger' maxScore='15' applyCount='2' isPenaltyType='true'/></ms2>"), null);
        var rooms = new DungeonRoomTable(f => f switch
        {
            "DungeonConfig.xml" => XElement.Parse("<ms2><DungeonConfig><MissionRank><group id='3' maxScore='100'><rank score='10'/></group></MissionRank></DungeonConfig></ms2>"),
            "DungeonRoom.xml" => XElement.Parse("<ms2><dungeonRoom dungeonRoomID='21001001' groupType='3'/></ms2>"),
            _ => null,
        }, null, null, null);
        var stage = new RoomStageDungeonCli(21001001, 0, true, rooms, missions);
        send = f =>
        {
            var w = new ByteWriter();
            f(w);
            stage.OnPacket(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
        };
        return stage;
    }

    static ByteReader Body(Action<ByteWriter> f) { var w = new ByteWriter(); f(w); return new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()); }

    [Test, GameData]
    public void QuestGuideListsTheStagesMissionsInADungeonSection()
    {
        // AddMission (uiquesteventlistener.cpp:759): a stage with feature 0x71 gives addMission(obj, "dungeon") with FillDungeonMissionEntity's
        // goal text and one row per mission (DungeonMissionCli::vfunc_4); FUN_141aab700 redraws it on a mode 1 packet, and the field mission
        // panel is not shown while a stage exists (vfunc_o178_9)
        var model = Model();
        var (t, fieldMissions) = FieldMissionData();
        var state = new ChangingQuests();
        RoomStageDungeonCli stage = null;
        var features = new HashSet<int> { 0x71 };
        var c = new QuestGuideController
        {
            Table = t, State = state, Missions = fieldMissions, FieldId = 100,
            Stage = () => stage,
            FeatureOn = id => features.Contains(id),
            MissionName = id => "M" + id,
            DungeonGoal = id => id == 21001001 ? "Goal" : "",
            CommonText = key => key switch
            {
                "s_dungeonMission_ingame_misison_normal" => "{0} {1}",
                "s_dungeonMission_ingame_misison_success" => "OK {0} {1}",
                "s_dungeonMission_ingame_misison_fail" => "NO {0} {1}",
                _ => "",
            },
        };
        var h = Load(c, model);
        var top = (AsContainer)h.Get(h.Entity, "m_topContainer");
        Assert.That(top.Children, Has.Count.EqualTo(1), "no stage: the field mission entity");

        // the stage appears with its missions, and the tracker is built again (a field enter)
        stage = DungeonStage(out var send);
        send(w => { w.WriteByte(0); w.WriteInt(3); w.WriteInt(1); w.WriteShort(0); w.WriteLong(0); w.WriteLong(0); w.WriteInt(2); w.WriteShort(0); w.WriteShort(1); w.WriteInt(3); w.WriteShort(0); w.WriteShort(0); });
        c.BuildAll();
        top = (AsContainer)h.Get(h.Entity, "m_topContainer");
        Assert.That(top.Children, Has.Count.EqualTo(1), "one entity: the dungeon section replaces the field missions");
        var all = AllTexts(top).Select(s => s[(s.IndexOf('=') + 1)..]).ToList();
        TestContext.WriteLine("dungeon section: " + string.Join(" | ", all));
        Assert.That(all, Does.Contain("Goal"));
        Assert.That(all, Does.Contain("M1 "));
        Assert.That(all, Does.Contain("M2 (1/3)"));
        Assert.That(all, Does.Contain("M3 (2/2)"));
        Assert.That(all, Has.None.Contains("Run"), "no field mission rows");

        // a mode 1 packet changes the counts. The tracker is built before any stage, so its handler runs first, before the
        // stage's own handler has applied the counts; the next frame redraws with the new counts.
        var update = Body(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(2); w.WriteShort(0); w.WriteShort(3); });
        c.OnDungeonMissionPacket(update);
        update = Body(w => { w.WriteByte(1); w.WriteInt(1); w.WriteInt(2); w.WriteShort(0); w.WriteShort(3); });
        stage.OnPacket(update);
        c.Tick();
        all = AllTexts((AsContainer)h.Get(h.Entity, "m_topContainer")).Select(s => s[(s.IndexOf('=') + 1)..]).ToList();
        Assert.That(all, Does.Contain("OK M2 (3/3)"));
        Assert.That(all, Does.Contain("M3 (2/2)"));

        // a mode other than 1 changes nothing on the tracker
        var topBefore = h.Get(h.Entity, "m_topContainer");
        c.OnDungeonMissionPacket(Body(w => { w.WriteByte(3); w.WriteByte(1); }));
        c.Tick();
        Assert.That(h.Get(h.Entity, "m_topContainer"), Is.SameAs(topBefore));

        // a field mission quest's event leaves the dungeon section alone (vfunc_o178_9 returns with a stage)
        var textsBefore = AllTexts((AsContainer)h.Get(h.Entity, "m_topContainer")).ToList();
        state.Set(new QuestRecord(9001, 1, 10, 0, 0, false, false, new long[] { 2 }));
        c.OnQuestProgress(9001);
        Assert.That(AllTexts((AsContainer)h.Get(h.Entity, "m_topContainer")), Is.EqualTo(textsBefore));
    }
}
