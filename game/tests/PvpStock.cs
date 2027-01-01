using System;
using System.Linq;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;

namespace Ms2Godot.Tests;

/// <summary>Battles of the checks' own: who fights, and how each of them stands.</summary>
static class PvpStock
{
    /// <summary>The own character, and the first of the others.</summary>
    public const long Me = 21, Other = 100, WideName = Other + 14;
    static readonly string[] names = ["Al", "Somebody else", "Wendelin", "Mira", "Longest Name Here", "Ten", "Ivo", "Quintessence", "Bo", "Harriet", "Lil", "Marmalade", "Otto", "Zed", "WWWWWWWWWWWW"];

    static string NameOf(long id) => id == Me ? "Player" : id >= Other && id < Other + names.Length ? names[id - Other] : null;
    static int? JobOf(long id) => id == Me ? PvpJobs.All[0] : NameOf(id) == null ? null : PvpJobs.All[(int)(id - Other + 1) % PvpJobs.All.Length];

    /// <summary>A free for all of the own character and <paramref name="others"/> more; the last of them is no longer in the field.</summary>
    public static PvpRankingList Ranking(int others, int mode = PvPResultDialogController.FfaMode)
    {
        var list = new PvpRankingList { FieldPcName = NameOf, OwnMode = () => mode };
        Fight(list, others);
        return list;
    }
    static void Fight(PvpRankingList list, int others)
    {
        for (int i = 0; i < others; i++) Hit(list, Other + i, 100 - 7 * i, 20 - i, i, (ulong)(98_765_432 / (i + 1)));
        Hit(list, Me, 68, 12, 3, 1_234_567);
        if (others > 3) list.SetScore(999, 5, 1, 9, 0);     // somebody who left before the name was known
    }
    /// <summary>A character's new numbers, as the two packets bring them.</summary>
    public static (int From, int To) Hit(PvpRankingList list, long id, int score, int kill, int death, ulong damage)
    {
        list.SetDamage(id, damage);
        return list.SetScore(id, score, kill, death, 0);
    }

    public static PvPRankingDialogController RankingOf(PvpRankingList list) => new(list) { OwnCharacterId = static () => Me, FieldPcSubJob = JobOf };
    public static PvPResultDialogController ResultOf(PvpRankingList list, UiModel model, Action<Ms2.Net.Wire.IOutPacket> send = null)
        => new(list, model.Tables) { OwnCharacterId = static () => Me, FieldPcSubJob = JobOf, OwnPvpMode = static () => PvPResultDialogController.FfaMode, Send = send ?? (static _ => { }) };

    /// <summary>A team battle, the own character on the red side; one of the blue side left.</summary>
    public static PvpTeamTables Teams(int each)
    {
        var t = new PvpTeamTables { FieldPc = static id => NameOf(id) is { } name ? (name, JobOf(id) ?? 0, 0) : null };
        t.AddOrUpdate(PvpTeamTables.RedTeam, Me, 7, 2, 1);
        for (int i = 0; i < 2 * each - 1; i++) t.AddOrUpdate(i % 2 == 0 ? PvpTeamTables.BlueTeam : PvpTeamTables.RedTeam, Other + i, 12 - i, i, i % 3);
        t.MarkOffline(Other + 2);
        t.SetScores(34, 128);
        return t;
    }
    public static PvPTeamScoreDialogController ScoreOf(PvpTeamTables teams) => new(teams);
    public static PvPTeamResultDialogController TeamResultOf(PvpTeamTables teams, UiModel model, Action<Ms2.Net.Wire.IOutPacket> send = null)
        => new(teams, model.Tables) { OwnCharacterId = static () => Me, OwnPvpPoint = static () => PvpTeamTables.RedTeam, Send = send ?? (static _ => { }) };

    /// <summary>The own guild and the other one.</summary>
    public const long OwnGuild = 100, OtherGuild = 200;
    public static PvPGuildTeamResultDialogController GuildResultOf(UiModel model, Action<Ms2.Net.Wire.IOutPacket> send = null)
        => new() { Tables = model.Tables, OwnGuildId = static () => OwnGuild, Send = send ?? (static _ => { }) };
    /// <summary>The end of a guild battle: the first of the two won it.</summary>
    public static Ms2.Net.Packets.PvpGuildBattleResult Battle(bool ownWon, int reward, string own = "Golden Hounds", string other = "Somebody else's")
    {
        Ms2.Net.Packets.PvpResultGuild Of(bool isOwn, int score, int minutes, int seconds) => new(isOwn ? own : other, isOwn ? OwnGuild : OtherGuild, score, minutes, seconds, "");
        return new(Of(ownWon, 3, 4, 27), Of(!ownWon, 1, 12, ownWon ? 5 : -30), reward);
    }
    public static (long GuildId, string Name, string Mark, int Score)[] Game(int own, int other) => [(OwnGuild, "Golden Hounds", "", own), (OtherGuild, "Somebody else's", "", other)];

    /// <summary>A guild battle over the fight: three a side, the clock standing where the test puts it.</summary>
    public sealed class Battlefield
    {
        public uint Now = 1_000_000;
        public bool Playing;
        /// <summary>The own character's sub job.</summary>
        public int Job = 10;
        public readonly System.Collections.Generic.List<string> Said = new();
        readonly System.Collections.Generic.Dictionary<long, (long Hp, long Max)> hp = new();
        public PvPGuildTeamDialogController C { get; private set; }
        public const long First = Other + 40;

        public Battlefield()
        {
            for (int i = 0; i < 6; i++) hp[First + i] = (100_000 - 15_000 * i, 100_000);
            hp[Me] = (80_000, 100_000);
            C = new PvPGuildTeamDialogController
            {
                OwnGuildId = static () => OwnGuild, OwnGuildName = static () => "Golden Hounds", OwnCharacterId = static () => Me,
                FieldPc = Pc, ServerTick = () => Now,
                StartObserving = n => { Said.Add("watch " + n); return true; }, StopObservingPc = () => Said.Add("stop"),
                MemberPopup = (x, y, n) => Said.Add(System.FormattableString.Invariant($"menu {n} {x:0} {y:0}")),
            };
            C.SetGuilds(new(new(OwnGuild, "Golden Hounds", ""), new(OtherGuild, "Somebody else's", "")));
        }
        static string Fighter(long id) => id == Me ? "Myself" : id == First + 5 ? "WWWWWWWWWWWW" : "Fighter" + (id - First + 1);
        GuildBattlePc? Pc(long id) => hp.TryGetValue(id, out var h)
            ? new GuildBattlePc(id, Fighter(id), id == Me || id < First + 3 ? "Golden Hounds" : "Somebody else's", id == Me ? Job : 100 * (int)(id - First + 2), h.Hp, h.Max) : null;

        /// <summary>The round the server tells: <paramref name="seconds"/> to go, none without a time.</summary>
        public void Round(int round, int seconds, int own = 0, int other = 0, int fighters = 6)
        {
            var ids = new System.Collections.Generic.List<long>();
            for (int i = 0; i < 6; i++) if (i % 3 < (fighters + 1) / 2) ids.Add(Playing && i == 0 ? Me : First + i);
            C.OnTeamPvp(new Ms2.Net.Packets.TeamPvpRound(round, seconds == 0 ? 0 : (int)(Now + (uint)seconds * 1000), 0, ids.ToArray(), new(OwnGuild, own), new(OtherGuild, other)));
        }
        public void Hit(int fighter, long now) { long id = First + fighter; hp[id] = (now, hp[id].Max); C.SetHp(id, now, hp[id].Max); }
        /// <summary>A light runs over this one's bar.</summary>
        public bool Low(int fighter) => hp[First + fighter] is var (now, max) && now <= max * GuildHpBar.LowShare;
        /// <summary>The clock put so that this many seconds stand.</summary>
        public void Left(int seconds) => Now = C.EndTime - (uint)seconds * 1000;
    }

    /// <summary>A season of the world champion at a step, each of its steps with a reward this data has.</summary>
    public static Ms2.Net.Packets.WorldChampionSeason Season(UiModel model, byte maxStep, byte step)
    {
        var good = new System.Collections.Generic.List<uint>();
        if (model.Tables.RewardContents is { } table)
            foreach (uint id in System.Linq.Enumerable.Concat(System.Linq.Enumerable.Range(20000001, 16).Select(x => (uint)x), table.RewardIds.OrderBy(x => x)))
            {
                var r = new Ms2.Quest.QuestRewards.RewardResult();
                if (table.GetReward(id, 50, r) && r.Items.Count is > 0 and < 8 && r.Items.TrueForAll(x => x.Prob == 0)) good.Add(id);
                if (good.Count == 6) break;
            }
        var rewards = new uint[maxStep];
        for (int i = 0; i < rewards.Length && good.Count > 0; i++) rewards[i] = good[i % good.Count];
        return new(3, 1_700_000_000, 1_700_600_000, maxStep, step, 2000062, rewards);
    }
}
