using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// The least and the most a dungeon window can have to show, for its pictures: nothing in its lists and a party of one, or the longest names
/// of the data, a full party and the greatest counts. The words are the data's own, put together as the dialogs put them together.
/// </summary>
sealed class DungeonWindowsStates(bool most, UiModel ui, Func<string, UiController> controller)
{
    const uint Count = 99;
    const string Amount = "9,999,999,999";

    string Common(string key) => ui.Tables.Common(key) ?? "";
    IEnumerable<DungeonRoomData> Rooms => ui.Tables.DungeonRooms.RoomList;
    int LineLength(DungeonRoomData r) => DungeonRoomDialogController.RoomListText(ui.Tables, r, false).Length;

    public void Fill(string window)
    {
        switch (window)
        {
            case "boss": Boss(((BossRewardPreviewDialogController)controller("bossRewardPreview")).Native); break;
            case "popup": Popup(((DungeonPopupRewardController)controller("dungeonPopupReward")).Native); break;
            case "finder": Finder(((DungeonControlCenterController)controller("dungeonControlCenter")).Native); break;
            case "room": Room((DungeonRoomDialogController)controller("dungeonRoom")); break;
        }
    }

    /// <summary>The sign of the coins' event over the room's movie, which only a running event shows.</summary>
    public static void EventOfMovie(MovieDialog movie, DungeonRoomDialogController c) => movie.Host.SetVisible(
        typeof(DungeonRoomInfoPanel).GetField("helpEvent", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(c.Panel), true);

    void Boss(BossRewardModel m)
    {
        if (most) m.SetTitle(ClientFormat.Format(Common("s_worldmap_search_map_title"), ui.Tables.RewardPreviews.BossIds.Select(ui.Tables.NpcNameWithTitle).MaxBy(static n => n?.Length ?? 0) ?? "", (ushort)90));
        else { m.SetTitle(""); m.SetPortrait(""); m.SetSlots(Array.Empty<string>()); }
    }

    void Popup(PopupRewardModel m)
    {
        uint n = most ? Count : 0;
        var steps = m.Steps.Select(s => s with { Reached = most, Count = most ? Count.ToString() : s.Count }).ToArray();
        m.Set(ClientFormat.Format(Common("s_dungeonSearch_reward_weekly"), n, most ? Count : 30u),
            ClientFormat.Format(Common("s_dungeonSearch_reward_daily"), n, most ? Count : 10u), true,
            most && steps.Length > 0 ? steps[^1].X : 1, most ? steps : Array.Empty<PopupRewardStep>());
        m.SetReset(most, most);
    }

    void Finder(FinderModel m)
    {
        if (!most)
        {
            m.SetList(m.Tab, m.Level, m.Levels, Array.Empty<FinderGroup>());
            m.SetReward(new());
            m.SetFind(false, false, false, false, false);
            return;
        }
        var longest = Rooms.Where(static r => !string.IsNullOrEmpty(r.DungeonBanner)).OrderByDescending(LineLength).Take(24).Select(r => new FinderRoom(r.Id, r.DungeonBanner ?? "", DungeonRoomDialogController.RoomListText(ui.Tables, r, false))).ToArray();
        var groups = m.Groups.Where(static g => !g.Recommended).ToArray();
        m.SetList(m.Tab, m.Level, m.Levels, groups.Select((g, i) => g with { HasLobby = true, Rooms = longest.Skip(i * 7).Concat(longest).Take(7).ToArray() })
            .Prepend(new(true, m.Groups.FirstOrDefault(static g => g.Recommended)?.Name ?? groups[0].Name, 0, false, longest.Take(4).ToArray())).ToArray());
        m.SetReward(m.Reward with
        {
            Weekly = ClientFormat.Format(Common("s_dungeon_control_center_reward_weekly"), Count, Count),
            Daily = ClientFormat.Format(Common("s_dungeon_control_center_reward_daily"), Count, Count),
            Count = Common("s_dungeon_control_center_require_reward_complete"), Complete = true,
            Meso = Amount, Exp = ClientFormat.Format(Common("s_number_string_exp"), Amount),
        });
        m.SetFind(true, true, true, false, false);
    }

    void Room(DungeonRoomDialogController c)
    {
        if (most && Rooms.Where(static r => !string.IsNullOrEmpty(r.DungeonBanner)).MaxBy(r => (ui.Tables.StringTableText(0x15, r.Id) ?? "").Length + LineLength(r)) is { } full)
            c.OpenRoom(full.Id);
        var (m, b) = (c.Native, c.Panel.Board);
        if (!most)
        {
            b.ClearRoom();
            (b.Title, b.Description, b.Banner, b.Limits, b.EnterStatus, b.HelpStatus, b.HelpCoins) = ("", "", "", "", "", "", "");
            (b.FindHelper, b.FindMember, b.HelpCoin, b.ChangeExpert, b.ClearCount, b.Condition, b.SoloOn, b.PartyOn) = (false, false, false, false, null, null, false, false);
            b.Labels.Clear();
            Array.Clear(b.Marks);
            Array.Fill(b.Preview, "");
            b.Marks[0] = "green";
            m.SetGroups(Array.Empty<string>());
            m.SetGroup(-1);
            m.SetRooms(Array.Empty<string>(), -1);
            m.Changed(PlainDirty.All);
            return;
        }
        string F(string key, params object[] args) => ClientFormat.Format(Common(key), args);
        Array.Fill(b.Tabs, true);
        for (int i = 0; i < b.Marks.Length; i++) b.Marks[i] = (i % 3) switch { 0 => "green", 1 => "blue", _ => "red" };
        string days = string.Join(", ", Enumerable.Range(0x55c, 7).Select(id => ui.Tables.Common(id)));
        b.Limits = string.Join("\n", F("s_dungeonRoom_limit_Level", 999), F("s_dungeonRoom_limit_GearScore", 99999), F("s_dungeonRoom_limit_DayOfWeeks", days),
            F("s_dungeonRoom_limit_minUserCount", 10), Common("s_dungeonRoom_limit_recommendJobs_weapon")) + "\n";
        b.Labels.Clear();
        b.Labels.Add(new(Common("s_dungeonRoom_limit_open_period_closed"), 0xff0000, ""));
        b.Labels.Add(new(F("s_dungeonRoom_limit_open_period", "2026/12/26", "2027/12/26"), 0xffffff, ""));
        b.Condition = new(Common("s_dungeonRoom_limit_VIP"), false, "VIP");
        (b.Cooldown, b.Favourite, b.FindMember, b.HelpCoin, b.HelpEvent, b.ChangeExpert) = (true, true, true, true, true, true);
        (b.FindHelper, b.HelpStatus) = (false, "");
        (b.Reset, b.Solo, b.SoloOn, b.PartyOn, b.Search, b.SecondReward) = (true, true, true, true, true, true);
        string counts = "99 / 99 " + F("s_dungeonRoom_event_reward_count", 99, 99);
        b.HelpCoins = F("s_dungeonRoom_helper_reward_count", counts);
        b.PartyLabel = Common("s_dungeonRoom_enterButton_already_enter");
        b.Reward1 = Common("s_dungeonRoom_reward_daily") + Common("s_dungeonRoom_reward_account") + " " + counts;
        b.Reward2 = Common("s_dungeonRoom_reward_weekly") + Common("s_dungeonRoom_reward_account") + " " + counts;
        b.NoMissions = null;
        b.Missions.Clear();
        foreach (var name in Rooms.SelectMany(static r => r.Missions()).Distinct().Select(id => ui.Tables.DungeonMissionInfo(id)?.Name ?? "").OrderByDescending(static n => n.Length).Take(8))
            b.Missions.Add(new(name, "9999"));
        (b.RankFrame, b.RankName, b.Best, b.Season) = (DungeonRewardDialogController.RankName(5), Common("s_dungeon_rank_reward_sp"), "32,767", "32,767");
        b.SeasonRewards.Clear();
        var season = Rooms.Where(static r => r.SeasonRankRewardId != 0).Select(r => ui.Tables.DungeonRooms.GetRankReward(r.SeasonRankRewardId)).Where(static r => r != null).MaxBy(static r => r.MaxRank);
        for (int n = 1; n <= Math.Min(5, season?.MaxRank ?? 0); n++)
            b.SeasonRewards.Add(new((int)season.GetItemId(n), Ms2.Ui.Items.ItemTooltip.ItemRank(ui.Tables.Items, (int)season.GetItemId(n)), n < 3));
        (b.Summary, b.SummaryValue, b.SummaryMost) = (true, 999999, 999999);
        m.SetAsked(RoomAsk.None);
        m.Changed(PlainDirty.All);
    }
}
