using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>ShowEnterLimitMessage (uidungeonroomdialog.cpp:2226): the notice of FieldEntrance result 2. Ids and keys only, no language text.</summary>
public class EnterLimitNoticeTests {
    static DungeonRoomData Room(Action<DungeonRoomData> with = null) { var r = new DungeonRoomData { Id = 21020001, MaxUserCount = 4, LimitPlayerLevel = 55 }; with?.Invoke(r); return r; }
    static string Common(int id) => "c" + id.ToString("x");
    static string Key(string k) => "k:" + k;
    static string Text(int reason, DungeonRoomData room) => EnterLimitNotice.Text(reason, room, Common, Key);

    [Test] public void AMissingRoomIsTheSameNoticeForEveryReason() {
        for (int reason = 0; reason < 25; reason++) Assert.That(Text(reason, null), Is.EqualTo("c99a"), "reason " + reason);
    }

    [Test] public void TheKeyedReasons() {
        Assert.That(Text(14, Room()), Is.EqualTo("k:s_field_limit_disable_vip"));
        Assert.That(Text(15, Room()), Is.EqualTo("k:s_field_limit_gearScore"));
        Assert.That(Text(16, Room()), Is.EqualTo("k:s_field_limit_clear_dungeon"));
        Assert.That(Text(18, Room()), Is.EqualTo("k:s_dungeon_enter_limit_recommend_weapon"));
    }

    [Test] public void TheLevelLimitFormatsTheRoomsLevel() {
        var text = EnterLimitNotice.Text(12, Room(), id => id == 0x99b ? "level {0}" : "", Key);
        Assert.That(text, Is.EqualTo("level 55"));
    }

    [Test] public void TheAchievementLimitNamesTheRoomsAchievement() {
        // case 13 (uidungeonroomdialog.cpp:2240): common 0x99c with FUN_14093b970(m_limitAchieveID)
        var room = Room(r => r.LimitAchieveId = 40001);
        var text = EnterLimitNotice.Text(13, room, id => id == 0x99c ? "needs {0}" : "", Key, id => "ach" + id);
        Assert.That(text, Is.EqualTo("needs ach40001"));
        Assert.That(EnterLimitNotice.Text(13, room, id => id == 0x99c ? "needs {0}" : "", Key), Is.EqualTo("needs "), "no trophy texts: an empty name");
    }

    [Test] public void TheEffectLimitListsEachEffectsNameInBrackets() {
        // case 17 (:2246-2257): "[name] " per limit effect, then s_field_limit_additionalEffect over the list
        var room = Room(r => r.LimitAdditionalEffects.AddRange(new uint[] { 70000101, 70000102 }));
        var text = EnterLimitNotice.Text(17, room, Common, k => k == "s_field_limit_additionalEffect" ? "effects: {0}" : "", effectName: id => "e" + id);
        Assert.That(text, Is.EqualTo("effects: [e70000101] [e70000102] "));
        Assert.That(EnterLimitNotice.Text(17, Room(), Common, k => "effects: {0}!"), Is.EqualTo("effects: !"), "a room without limit effects");
    }

    [Test] public void OtherReasonsShowNothing() {
        foreach (var reason in new[] { 0, 1, 11, 19, 255 }) Assert.That(Text(reason, Room()), Is.EqualTo(""), "reason " + reason);
    }
}
