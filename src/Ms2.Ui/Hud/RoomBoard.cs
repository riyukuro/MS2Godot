using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>What the drawn window can have asked of the server; the same is not asked again before the answer.</summary>
[System.Flags]
public enum RoomAsk { None, Enter = 1, Search = 2, Favourite = 4, Help = 8, Expert = 16, Extra = 32 }

/// <summary>One line under the entry conditions: its text (the client's own markup), its colour and its tooltip.</summary>
public readonly record struct RoomLimit(string Text, int Color, string Tip);

/// <summary>The achievement or premium membership a room asks for. Met is null while the client does not know.</summary>
public readonly record struct RoomCondition(string Text, bool? Met, string Icon);

/// <summary>A mission line of the room; a mission the tables do not know has no name and no score.</summary>
public readonly record struct RoomMission(string Name, string Score);

/// <summary>A weekly season reward: its item, the item's rank and whether it was reached.</summary>
public readonly record struct RoomSeasonReward(int ItemId, int Rank, bool Done);

/// <summary>
/// What the dungeon room window shows, as <see cref="DungeonRoomInfoPanel"/> works it out. The Flash movie and the window the engine
/// draws are both filled from it. A field keeps its value where the client leaves the movie's own part as it was.
/// </summary>
public sealed class RoomBoard
{
    public string SubTitle = "", Banner = "", Title = "", Description = "";
    public bool Cooldown, Favourite;

    /// <summary>The five sections of the text below the banner: shown at all, and folded by a press on their bar.</summary>
    public readonly bool[] Tabs = { true, true, true, false, false }, Folded = new bool[DungeonRoomInfoPanel.SubCount];
    public string MissionTip = "", SeasonTip = "";

    public string Limits = "";
    public readonly List<RoomLimit> Labels = new();
    public RoomCondition? Condition;

    /// <summary>The number of clears of a room with one round, else null.</summary>
    public string ClearCount;
    public string HelpStatus = "", HelpCoins = "", FindHelperLabel, FindHelperTip = "", FindMemberTip = "";
    public bool FindHelper, FindMember, HelpCoin, HelpEvent, ChangeExpert;

    public string EnterStatus = "";
    /// <summary>The colour of each party member's mark (a frame of the mark), null for none.</summary>
    public readonly string[] Marks = new string[DungeonRoomInfoPanel.PartyMemberCount];
    public string MarksTip = "";

    public bool Reset, Solo, SoloOn, Search, Searching, PartyOn;
    /// <summary>The searching sign is shown apart from the button: only for a room with a random party.</summary>
    public bool SearchSign;
    internal const string PartyEnter = "$s_dungeon_room_party_enter";
    public string PartyLabel = PartyEnter;

    public string Reward1 = "", Reward2 = "", RewardTip1 = "", RewardTip2 = "";
    public bool SecondReward = true;
    /// <summary>The label of the button for extra rewards, null without the button.</summary>
    public string Extra;

    /// <summary>The slot of each previewed item, empty for an empty cell.</summary>
    public readonly string[] Preview = Filled(DungeonRoomInfoPanel.RewardItemCount);

    public readonly List<RoomMission> Missions = new();
    /// <summary>The line of a room whose missions are not set, else null.</summary>
    public string NoMissions;
    /// <summary>The rank as the movie's frame and as a word (null: none reached yet).</summary>
    public string RankFrame = "rank_unknown", RankName;
    public string Best = "0", Season = "0";

    public readonly List<RoomSeasonReward> SeasonRewards = new();

    /// <summary>The season's sum of points over the window's list (the global version only).</summary>
    public bool Summary;
    public int SummaryValue, SummaryMost;

    /// <summary>Another room: what the refresh writes only for some rooms is as empty as in a new window. The folded sections stay.</summary>
    public void ClearRoom()
    {
        MissionTip = Reward1 = Reward2 = RewardTip1 = RewardTip2 = "";
        Extra = NoMissions = RankName = null;
        (RankFrame, Best, Season) = ("rank_unknown", "0", "0");
        PartyLabel = PartyEnter;
        Missions.Clear();
        SeasonRewards.Clear();
    }

    static string[] Filled(int count)
    {
        var s = new string[count];
        System.Array.Fill(s, "");
        return s;
    }
}
