using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;
using static Ms2.Ui.Hud.RoomErrorKind;

namespace Ms2.Ui.Tests;

/// <summary>DungeonRecordManagerCli::OnError (dungeonrecordcli.cpp:323-441): every error code of the room dungeon packet shows its notice.</summary>
[DataFixture]
public class DungeonRoomErrorNoticeTests
{
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables() => tables ??= new GameTables(new PackSet(DataSets.Dir()), "en");

    static RoomErrorNotice Of(int code, int arg = 0, long? expire = null)
    {
        var t = Tables();
        return DungeonRoomErrorNotice.Of(code, arg, k => t.Common(k) ?? "", _ => expire);
    }

    // The plain boxes (FUN_140d73ff0(key)): the key, a box, and a text both data sets carry.
    [TestCase(1, "s_room_party_err_not_chief")]
    [TestCase(2, "s_room_party_err_full_room")]
    [TestCase(3, "s_room_dungeon_error_invalidPartyOID")]
    [TestCase(5, "s_room_dungeon_reward_CantUseExtraReward")]
    [TestCase(7, "s_room_dungeon_max_reward_count")]
    [TestCase(8, "s_room_dungeon_expired")]
    [TestCase(9, "s_room_dungeon_commingSoon")]
    [TestCase(0xa, "s_room_dungeon_canEnterOnDungeonMatch")]
    [TestCase(0xb, "s_room_dungeon_canEnterTutorialField")]
    [TestCase(0xc, "s_room_dungeon_canEnterDayOfWeeks")]
    [TestCase(0xd, "s_room_dungeon_AlreadyChaosHall")]
    [TestCase(0xe, "s_room_dungeon_AlreadyLapentaHall")]
    [TestCase(0xf, "s_room_dungeon_AlreadyColosseumHall")]
    [TestCase(0x10, "s_room_dungeon_CantEnterInDungeon")]
    [TestCase(0x14, "s_room_dungeon_HasNotLimitItem")]
    [TestCase(0x15, "s_room_dungeon_NotAllowTime")]
    [TestCase(0x16, "s_room_dungeon_CantUseAtDungeonRoom")]
    [TestCase(0x17, "s_room_dungeon_notOpenTimeDungeon")]
    [TestCase(0x18, "s_room_dungeon_cannot_giveup_yet")]
    [TestCase(0x19, "s_room_dungeon_require_guild_partry")]
    [TestCase(0x1a, "s_room_dungeon_require_guild_join_date")]
    [TestCase(0x1b, "s_room_dungeon_shutdown_find_dungeon_helper")]
    [TestCase(0x1c, "s_room_dungeon_is_not_open_period_date")]
    [TestCase(0x1d, "s_room_dungeon_is_not_open_period")]
    [TestCase(0x1e, "s_room_dungeon_cant_enter_in_partymember")]
    [GameData]
    public void ACodeOfThePlainListShowsItsKeysTextInABox(int code, string key)
    {
        var n = Of(code, 5);
        Assert.That(n.Kind, Is.EqualTo(Box));
        Assert.That(n.Key, Is.EqualTo(key));
        Assert.That(n.Text, Is.Not.Empty, "the text of " + key);
        Assert.That(n.Text, Is.EqualTo(Tables().Common(key)));
    }

    // 0x11 and 0x12 format the room's user count into a box with a callback.
    [TestCase(0x11, "s_room_dungeon_OverMaxUserCount")]
    [TestCase(0x12, "s_room_dungeon_UnderMinUserCount")]
    [GameData]
    public void TheUserCountCodesFormatTheCountIntoTheirBox(int code, string key)
    {
        var n = Of(code, 4);
        Assert.That(n.Kind, Is.EqualTo(CallbackBox));
        Assert.That(n.Key, Is.EqualTo(key));
        Assert.That(Tables().Common(key), Does.Contain("{0}"), "the format of " + key);
        Assert.That(n.Text, Does.Contain("4").And.Not.Contain("{0}"));
    }

    // 0x13 is a notice line (FUN_1412752d0(key, 1)).
    [Test]
    [GameData]
    public void TheNoRewardDayCodeIsANotice()
    {
        var n = Of(0x13);
        Assert.That(n.Kind, Is.EqualTo(Notice));
        Assert.That(n.Key, Is.EqualTo("s_room_dungeon_noRewardDayOfWeeks"));
        Assert.That(n.Text, Is.Not.Empty);
    }

    // 4 shows the record's expire date in common string 0x9a2.
    [Test]
    [GameData]
    public void TheCooldownCodeShowsTheRecordsExpireDateAndWeekday()
    {
        // Tuesday 2023-11-14 in the local time (UTC until the server sends a zone).
        var n = Of(4, 5, 1_700_000_000);
        Assert.That(n.Kind, Is.EqualTo(DateBox));
        Assert.That(n.Key, Is.EqualTo("s_room_party_err_cooldown"));
        Assert.That(n.Text, Is.Not.Empty.And.Not.Contain("{"));
        // The date text itself: month, day and the Tuesday name.
        var date = DungeonRoomErrorNotice.MonthDayWeekday(1_700_000_000, k => Tables().Common(k) ?? "");
        Assert.That(date, Does.Contain("11").And.Contain("14").And.Contain(Tables().Common("s_word_week_tue2")));
        Assert.That(Tables().Common("s_word_week_tue2"), Is.Not.Empty);
    }

    [Test]
    [GameData]
    public void TheCooldownCodeOfARoomTheTableLacksShowsNothing()
    {
        var t = Tables();
        var n = DungeonRoomErrorNotice.Of(4, 99999999, k => t.Common(k) ?? "", _ => null);
        Assert.That(n.Kind, Is.EqualTo(None));
    }

    // 6 is the extra ticket purchase prompt: not applied.
    [Test]
    [GameData]
    public void TheLackExtraTicketCodeIsAPurchasePromptNotShownHere()
    {
        Assert.That(Of(6, 30000001).Kind, Is.EqualTo(Purchase));
    }

    [TestCase(0x1f, "s_room_dungeon_error_used_reset_united_reward")]
    [TestCase(0x20, "s_room_dungeon_error_still_have_united_reawrd")]
    [TestCase(0x21, "s_room_dungeon_error_shutdown_united_reawrd_reset")]
    [GameData]
    public void TheUnitedRewardCodesAreSystemNotices(int code, string key)
    {
        var n = Of(code);
        Assert.That(n.Kind, Is.EqualTo(SystemNotice));
        Assert.That(n.Text, Is.EqualTo(Tables().Common(key) ?? ""));   // a data set without the key shows an empty line
    }

    [TestCase(0)]
    [TestCase(0x22)]
    [TestCase(-1)]
    [GameData]
    public void ACodeTheClientsSwitchDoesNotListShowsNothing(int code)
    {
        Assert.That(Of(code).Kind, Is.EqualTo(None));
    }

    // The party notices show each kind the way the client does.
    [TestCase(1, "box")]
    [TestCase(0x11, "box")]
    [TestCase(0x13, "notice")]
    [TestCase(4, "box")]
    [TestCase(6, "")]
    [GameData]
    public void ThePartyNoticesRouteEachKind(int code, string where)
    {
        var shown = new List<string>(); var notices = new List<string>();
        var n = new PartyNotices { Tables = Tables(), ShowBox = b => shown.Add(b.Msg), Notice = notices.Add, RoomExpire = _ => 1_700_000_000 };
        n.OnRoomDungeonError(code, 3);
        Assert.That(shown.Count, Is.EqualTo(where == "box" ? 1 : 0));
        Assert.That(notices.Count, Is.EqualTo(where == "notice" ? 1 : 0));
        if (where == "box") Assert.That(shown[0], Is.Not.Empty);
    }
}
