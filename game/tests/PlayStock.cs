using System.Collections.Generic;
using System.Linq;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Skills;

namespace Ms2Godot.Tests;

/// <summary>What the windows of fishing and playing hold in a check without a server.</summary>
static class PlayStock
{
    const int BaitTag = 100;

    /// <summary>The fishing baits of the data.</summary>
    public static IEnumerable<int> Baits(GameTables tables) =>
        tables.Items.Ids().Where(id => tables.Items.Get(id) is { StringTag: { Length: > 0 } tag } && ItemTags.ByName(tag) == BaitTag && !string.IsNullOrEmpty(tables.ItemName(id))).Order();

    public static Item Bait(GameTables tables, int id)
    {
        var item = InventoryController.ToItem(new EquipItem { Id = id, Uid = 8000000 + id, Rarity = 1, Amount = 12 }, tables.Items);
        return item;
    }

    // ---- the fights between players, without the server

    public static IndividualPvPDialogController Arena(UiModel model, PvpManager pvp) => new(pvp)
    {
        Common = model.Tables.Common, HasOwnPc = static () => true, OwnLevel = static () => 60, OwnDead = static () => false, FieldId = static () => 2000062,
    };

    /// <summary>How long is waited in the arenas: not at all, some minutes, and more than the window counts.</summary>
    public static void Waits(PvpManager pvp, int first, int third) => pvp.Apply(new PvpWaitTimes([new(1, first * 60000), new(3, third * 60000)]));

    public static RankPvPDialogController RankDuel(UiModel model, Ms2.Formats.Pack.PackSet packs, PvpManager pvp, System.Action sent = null)
    {
        var duel = pvp.RankDuel;
        var grades = new Ms2.Formats.World.RankingArenaDataTable(packs);
        duel.Grades = () => grades;
        uint now = 0;
        duel.TickMs = () => now += 5000;
        duel.Send = _ => sent?.Invoke();
        return new(pvp)
        {
            Common = model.Tables.Common, CommonByKey = model.Tables.Common, HasOwnPc = static () => true, OwnLevel = static () => 60, OwnDead = static () => false, FeatureEnabled = model.IsFeatureEnabled,
            Locale = () => model.Tables.Locale,
        };
    }

    public static void Record(PvpManager pvp, int rating, int best, int gauge) => pvp.Apply(new PvpRankDuelOwnRecord(1, rating, best, gauge));
    public static void History(PvpManager pvp) => pvp.Apply(new PvpRankDuelRecords([new(10, 12, 3), new(20, 4, 9), new(30, 0, 7), new(50, 5, 5), new(80, 123, 45)]));

    // ---- the survival round, without the server

    /// <summary>A manager that knows a season, and this version's rules: the global one looks its season up by the clock, so the check names one.</summary>
    public static void Season(MapleSurvivalManager survival, UiModel model, int rating) => survival.Apply(new SurvivalPacket(SurvivalPacket.SeasonMode)
    {
        Season = new(SeasonOf(model)?.Id ?? model.Tables.MapleSurvival.Periods.Keys.DefaultIfEmpty(1).Max(), 1, 0, "Season", rating, new int[6]),
    });
    public static Ms2.Formats.World.SeasonDataTable.Season SeasonOf(UiModel model) => model.Tables.Global ? model.Tables.SeasonTable("MapleSurvival")?.All.LastOrDefault() : null;
    public static void Level(MapleSurvivalManager survival, int level, long exp, int taken) =>
        survival.Apply(new SurvivalPacket(SurvivalPacket.ProgressMode) { Level = level, Exp = exp, RewardLevel = taken });
    /// <summary>The level whose reward was taken last, the <paramref name="n"/>th of those with the most of the next one's items in the data (the Korean set lacks some); 0 in a version without such rewards.</summary>
    public static int Taken(UiModel model, int n)
    {
        bool Has(int id) => id != 0 && model.Tables.Items.Get(id) != null;
        var rows = model.Tables.MapleSurvival.LevelRewards.Values.Where(static r => r.Items.Any(static i => i.Id != 0))
            .OrderBy(r => r.Items.Count > 0 && Has(r.Items[0].Id) ? 0 : 1).ThenBy(r => r.Items.Count(i => i.Id != 0 && !Has(i.Id))).ThenBy(static r => r.Number).ToList();
        return rows.Count > n ? rows[n].Number - 1 : 0;
    }
    public static void Waits(MapleSurvivalManager survival, bool on) => survival.Apply(new SurvivalPacket(on ? SurvivalPacket.MatchStartedMode : SurvivalPacket.MatchCancelledMode));

    /// <summary>The end of a round: the place among so many, whether it counts, the level it brought (0: none), so many of the data's rewards, and whether a bonus was added.</summary>
    public static void Ends(MapleSurvivalManager survival, UiModel model, int place, int of, bool counts, bool rose, int items, bool bonus, int level = 12)
    {
        var values = new int[16];
        values[SurvivalGameResultDialogController.Result0] = counts ? 1 : 0;
        (values[SurvivalGameResultDialogController.RatingBefore], values[SurvivalGameResultDialogController.RatingAfter]) = (1510, place == 1 ? 1534 : 1498);
        (values[SurvivalGameResultDialogController.Record4], values[SurvivalGameResultDialogController.Rank]) = (of, place);
        (values[SurvivalGameResultDialogController.Level0], values[SurvivalGameResultDialogController.LevelBefore]) = (level, rose ? level - 1 : level);
        values[SurvivalGameResultDialogController.Level0 + 2] = 345;
        values[SurvivalGameResultDialogController.LevelNow] = level;
        (values[SurvivalGameResultDialogController.CharLevel], values[SurvivalGameResultDialogController.HeroLevel]) = (1234567, 4321);
        (values[SurvivalGameResultDialogController.Seconds], values[SurvivalGameResultDialogController.Record15]) = (754, 1005);
        var rewards = model.Tables.MapleSurvival.LevelRewards.Values.SelectMany(static r => r.Items)
            .Concat(Enumerable.Range(35100001, 400).Select(static id => (Id: id, Rank: 1, Count: 2))).Where(i => i.Id != 0 && model.Tables.Items.Get(i.Id) != null).DistinctBy(static i => i.Id);
        survival.Apply(new SurvivalPacket(SurvivalPacket.ResultMode)
        {
            ResultValues = values, ResultFloats = bonus ? [10f, 0f, 0f, 25f] : [0f, 0f, 0f, 0f],
            ResultItems = [.. rewards.Take(items).Select(static i => new SurvivalResultItem(i.Id, (short)i.Rank, i.Count, []))],
        });
    }

    public const long Me = 21, Other = 22;
    public static PvPRankDuelResultDialogController DuelResult(UiModel model) => new(model.Tables) { OwnCharacterId = static () => Me };
    public static PvpRankDuelResult Won => new(Me, new("Player", Me, 3, 1210, 15, 40), new("Somebody else", Other, 1, 1180, -15, 0));
    public static PvpRankDuelResult Lost => new(Other, new("Somebody else", Other, 3, 990, 22, 0), new("Player", Me, 2, 1033, -22, 15));
    public static PvpRankDuelResult Even => new(Me, new("Player", Me, 2, 1000, 0, 0), new("Al", Other, 2, 1000, 0, 0));
}
