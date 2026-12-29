using System.Collections.Generic;
using System.Linq;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The graphics page's shadow list and the switch under it (<see cref="ShadowOptions"/>), filled and read by the client's page.</summary>
public class ShadowRowsTests
{
    sealed class Store : IExperimentalStore
    {
        public int Quality = ShadowOptions.High;
        public string Locked;
        public readonly List<string> Saved = new();
        public bool Get(string key) => false;
        public string Lock(string key) => key == ShadowOptions.Key ? Locked : null;
        public void Save(IReadOnlyList<KeyValuePair<string, bool>> values) { foreach (var (k, v) in values) Saved.Add($"{k}={v}"); }
        public int GetChoice(string key) => key == ShadowOptions.Key ? Quality : 0;
        public void SaveChoices(IReadOnlyList<KeyValuePair<string, int>> values)
        {
            foreach (var (k, v) in values) { if (k == ShadowOptions.Key) Quality = v; Saved.Add($"{k}={v}"); }
        }
    }

    const string List = ShadowOptions.List, Round = ShadowOptions.RoundControl;

    static (GameOptionDialog D, GameOptionDialogTests.FakeHost H, Store S) Open(int level, int quality = ShadowOptions.High, string locked = null)
    {
        var store = new Store { Quality = quality, Locked = locked };
        var host = new GameOptionDialogTests.FakeHost { OwnTabIndex = 13 };
        host.Opt.GraphicOption.ShadowLevel = level;
        var d = new GameOptionDialog(host);
        d.AddOwnPages(store);
        d.OnLoadComplete();
        d.Call("OnOpenTab", 6);
        d.Call("OnTabInit", 6);
        return (d, host, store);
    }

    static (int Entry, bool Round) Shown(GameOptionDialogTests.FakeHost h) => (h.T.GetSelectedItemIndex(List) ?? -1, h.T.Selected[Round]);

    /// <summary>Every stored value shows as what it looks like, and OK with nothing touched changes neither value.</summary>
    [TestCase(0, 0, false), TestCase(1, 0, true), TestCase(2, 3, true), TestCase(3, 3, false), TestCase(4, 3, false)]
    public void TheStoredValueShowsAndStays(int level, int entry, bool round)
    {
        var (d, h, s) = Open(level);
        Assert.That(Shown(h), Is.EqualTo((entry, round)));
        Assert.That(h.T.Items[List].Select(r => r.Label), Is.EqualTo(new[] { "$s_gameoption_shadow_none", "Shadows: Low", "Shadows: Medium", "Shadows: High" }), "none is the client's word");
        Assert.That(h.T.Enabled.GetValueOrDefault(Round, true), Is.True, "round shadows go without the sun's too");
        Assert.That(d.IsNoPageChanged(), Is.True);
        d.Call("OnSave");
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((level, ShadowOptions.High)));
        Assert.That(s.Saved, Is.Empty);
        Assert.That(h.Log.Any(l => l.StartsWith("shadow ")), Is.False);
    }

    /// <summary>What the two rows are set to, and the client's value and ours after OK.</summary>
    [TestCase(3, 0, false, 0, 3), TestCase(3, 0, true, 1, 3), TestCase(3, 1, false, 3, 1), TestCase(3, 2, true, 2, 2), TestCase(2, 3, false, 3, 3)]
    [TestCase(0, 1, false, 3, 1), TestCase(1, 3, true, 2, 3), TestCase(4, 2, false, 4, 2)]
    public void TheRowsSetTheTwoValues(int from, int entry, bool round, int level, int quality)
    {
        var (d, h, s) = Open(from);
        h.T.Index[List] = entry;
        h.T.Selected[Round] = round;
        d.Call("OnCloseTab");
        Assert.That(d.IsNoPageChanged(), Is.False);
        d.Call("OnOpenTab", 6);
        Assert.That(Shown(h), Is.EqualTo((entry, round)), "the page shown again keeps the edit");
        d.Call("OnSave");
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((level, quality)));
        Assert.That(h.Log.Count(l => l.StartsWith("shadow ")), Is.EqualTo(level == from ? 0 : 1), "applied at once, once");
        Assert.That(h.Log, Does.Not.Contain("notice 84e"), "no restart");
        Assert.That(d.IsNoPageChanged(), Is.True);
    }

    /// <summary>"No shadows" keeps the quality for when they are on again.</summary>
    [Test]
    public void NoneKeepsTheQuality()
    {
        var (d, h, s) = Open(3, ShadowOptions.Low);
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.Low, false)));
        h.T.Index[List] = 0;
        d.Call("OnSave");
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((0, ShadowOptions.Low)));
    }

    /// <summary>The quality slider sets the rows as it set the client's list: real, round with the sun's, none.</summary>
    [TestCase(3, 3, false), TestCase(2, 3, true), TestCase(1, 0, false), TestCase(0, 0, false)]
    public void TheQualitySliderSetsBoth(int quality, int entry, bool round)
    {
        var (d, h, _) = Open(quality == 3 ? 0 : 3, ShadowOptions.Low);
        d.Call("onDisplayQuality", quality);
        Assert.That(Shown(h), Is.EqualTo((entry, round)));
    }

    [Test]
    public void CancelDropsAndDefaultsGiveHigh()
    {
        var (d, h, s) = Open(2, ShadowOptions.Low);
        h.T.Index[List] = 2;
        h.T.Selected[Round] = false;
        d.Call("OnCloseTab");
        d.DropAllChanges();
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((2, ShadowOptions.Low)));
        h.Benchmark = 3;
        d.Call("OnOpenTab", 6);
        d.ResetPages(1);
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.High, false)));
        d.Call("OnSave");
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((3, ShadowOptions.High)));
    }

    /// <summary>Each row goes back alone; the other keeps what it stands on.</summary>
    [Test]
    public void EachRowResetsAlone()
    {
        var (d, h, _) = Open(2, ShadowOptions.Low);
        h.Benchmark = 3;     // the default is real shadows: High, no round ones
        Assert.That(d.Call("OnOwnRowReset", Round), Is.True);
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.Low, false)));
        h.T.Selected[Round] = true;
        Assert.That(d.Call("OnClientRowReset", List), Is.True);
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.High, true)));
        Assert.That(d.IsNoPageChanged(), Is.False);
    }

    /// <summary>A quality set outside the dialog: none and that one can be chosen, and the reason stands under the list.</summary>
    [Test]
    public void ALockedQualityLeavesNoneAndItself()
    {
        const string why = "Set in local.cfg.";
        var (d, h, s) = Open(3, ShadowOptions.Medium, why);
        Assert.That(h.T.Items[List].Select(r => r.Index), Is.EqualTo(new[] { 0, ShadowOptions.Medium }));
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.Medium, false)));
        Assert.That(h.T.Text[ExperimentalOptionPage.NoteName(List)], Is.EqualTo(why));
        var rows = d.ExtrasOf(OwnOptionTab.Graphics).Rows;
        Assert.That(rows.Where(r => r.Under == List).Select(r => (r.Kind, r.Name)), Is.EqualTo(new[] { (OwnRowKind.Note, ExperimentalOptionPage.NoteName(List)), (OwnRowKind.Check, Round) }));
        d.Call("onDisplayQuality", 2);
        Assert.That(Shown(h), Is.EqualTo((ShadowOptions.Medium, true)));
        h.T.Index[List] = 0;
        d.Call("OnSave");
        Assert.That((h.Opt.GraphicOption.ShadowLevel, s.Quality), Is.EqualTo((1, ShadowOptions.Medium)));
        Assert.That(s.Saved, Is.Empty);
    }

    /// <summary>One check box under the client's list, with its hover text; the quality has no row of its own.</summary>
    [Test]
    public void OneRowOfOursUnderTheList()
    {
        var (d, _, _) = Open(3);
        var under = d.ExtrasOf(OwnOptionTab.Graphics).Rows.Where(r => r.Under == List).ToArray();
        Assert.That(under.Select(r => (r.Kind, r.Name)), Is.EqualTo(new[] { (OwnRowKind.Check, Round) }));
        Assert.That(under[0].Tip, Is.EqualTo(OptionTooltips.Of(ShadowOptions.RoundKey)).And.Not.Null);
        Assert.That(ShadowOptions.ListTip, Is.Not.Null.And.Not.Contains("fps").IgnoreCase);
        Assert.That(ExperimentalOptionPage.TabOf(ShadowOptions.Key), Is.EqualTo(OwnOptionTab.Graphics));
    }

    /// <summary>The search finds the list by its name, which stands nowhere on the page, and the switch by its label.</summary>
    [Test]
    public void TheSearchFindsBoth()
    {
        var (d, _, _) = Open(3);
        var list = new ClientOptionRow(6, "Graphics", null, "Shadows: High", null, new[] { List });
        Assert.That(OptionSearch.Find(d, "shadow quality", new[] { list }).Select(x => x.Control), Has.Member(List));
        Assert.That(OptionSearch.Find(d, "round shadows").Select(x => x.Control), Has.Member(Round));
    }
}
