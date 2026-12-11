using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The hide and seek result window 0x4f92 (UIHideAndSeekResultDialog, uihideandseekresultdialog.cpp) on its movie (needs
/// MS2_DATA): the setData call, the own row's winner reward, the close.</summary>
[DataFixture]
public class HideAndSeekResultDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
    }

    static (UiHost Host, Runtime Run, UiModel Model) Load(UiController c)
    {
        Setup();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var model = new UiModel(tables);
        var h = new UiHost(p, c, model) { ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, rt, model);
    }

    static readonly HideAndSeekResultRow[] Players =
    {
        new(1, 10, "Hider", 0, true, 120, false),
        new(2, 20, "Seeker", 4, false, 900, true),
        new(0, 30, "Skipped", 9, false, 1, false),
    };

    static int KnownItem()
    {
        foreach (int id in new[] { 20000001, 20000002, 20000003, 20300001, 30000001, 11000001, 10000001, 40100001 })
            if (tables.Items.Get(id) != null) return id;
        Assert.Fail("no known item in this data");
        return 0;
    }

    static HideAndSeekResultDialogController Make(List<string> sounds) => new()
    {
        Rows = () => Players,
        Sound = sounds.Add,
    };

    /// <summary>The movie has setData and the close button's callback; the load fills it with the rows (a team of 0 is skipped) and
    /// plays the result sound.</summary>
    [Test, GameData]
    public void TheLoadFillsTheRowsAndPlaysTheResultSound()
    {
        Setup();
        var sounds = new List<string>();
        var c = Make(sounds);
        c.SetResult(3, KnownItem(), 0, 5);
        var (h, rt, _) = Load(c);
        Assert.That(h.Has(h.Entity, "setData"), Is.True);
        Assert.That(c.Shown.Select(r => r.Name), Is.EqualTo(new[] { "Hider", "Seeker" }), "the team 0 row is skipped");
        Assert.That(sounds, Is.EqualTo(new[] { "System_HideNSeek_Result_01" }));
        Assert.That(rt.Errors, Is.Empty);
    }

    /// <summary>The own row carries the winner reward: a bound item icon of the count and the formatted line; no count, no reward.</summary>
    [Test, GameData]
    public void TheOwnRowCarriesTheWinnerReward()
    {
        Setup();
        int item = KnownItem();
        var c = Make(new List<string>());
        c.SetResult(2, item, 0, 5);
        var (_, rt, model) = Load(c);
        Assert.That(c.RewardBinding, Is.EqualTo("HideAndSeekResultDialog_" + item));
        Assert.That(model.ItemSlots[c.RewardBinding].Item.Count, Is.EqualTo(System.Math.Min(5u, tables.Items.Get(item).SlotMax)), "SetCountClamped");
        Assert.That(c.RewardText, Is.Not.Empty);
        Assert.That(rt.Errors, Is.Empty);

        var none = Make(new List<string>());
        none.SetResult(2, item, 0, 0);
        var (_, rt2, _) = Load(none);
        Assert.That((none.RewardBinding, none.RewardText), Is.EqualTo(("", "")));
        Assert.That(rt2.Errors, Is.Empty);
    }

    /// <summary>OnClose closes the dialog; the close zeroes the result and destroys the bound icon.</summary>
    [Test, GameData]
    public void TheCloseZeroesTheResultAndDestroysTheIcon()
    {
        Setup();
        var c = Make(new List<string>());
        c.SetResult(2, KnownItem(), 0, 5);
        var (_, rt, model) = Load(c);
        Assert.That(model.ItemSlots.ContainsKey(c.RewardBinding), Is.True);
        Assert.That(c.OnCallback("OnClose", System.Array.Empty<object>()), Is.True);
        Assert.That((c.Round, c.ItemId, c.Unused, c.Count), Is.EqualTo((0, 0, 0, 0)));
        Assert.That(model.ItemSlots.ContainsKey("HideAndSeekResultDialog_" + c.ItemId), Is.False);
        Assert.That(model.ItemSlots.Keys.Where(k => k.StartsWith("HideAndSeekResultDialog_")), Is.Empty);
        Assert.That(rt.Errors, Is.Empty);
    }
}
