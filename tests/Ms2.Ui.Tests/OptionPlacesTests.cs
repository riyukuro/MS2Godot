using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What belongs together stands together: a row of ours directly under the client's one it belongs to, in both windows
/// (needs MS2_DATA).</summary>
[DataFixture]
public class OptionPlacesTests
{
    static readonly (string Under, string[] Ours)[] Places =
    {
        ("m_enableBgTransparency", new[] { "m_quickPropFade" }),
        ("m_cameraFovStep", new[] { "m_cameraFov", "m_cameraZoomMax" }),
        ("m_sliderUI", new[] { "m_uiScale" }),
        ("m_hdr", new[] { "m_hdrOutput" }),
        ("m_shadow", new[] { "m_roundShadows" }),
        ("m_multisampling", new[] { "m_screenAa" }),
        ("m_vsync", new[] { "m_showFrameRate", "m_frameRateLoss", "m_frameLimit", "m_bgFrameLimit", "m_idleFrameCap" }),
        ("m_bPlayAll", new[] { "m_bgVolume" }),
        ("m_effectSoundStep", new[] { "m_combatVolume" }),
        ("m_bVibration", new[] { "m_padRumbleStrength" }),
    };

    static bool IsRow(OptionControl c) => c.Shown && c.Name.StartsWith("m_")
        && c.Kind is OptionKind.Check or OptionKind.Radio or OptionKind.Slider or OptionKind.Drop or OptionKind.Button;

    static double Y(AsObject o, UiHost h) => Rt.ToNumber(h.Get(o, "y"));

    [Test, GameData]
    public void OurRowsStandUnderTheirClientRowInBothWindows()
    {
        var p = OptionFormTests.Open(features: true);
        var found = new List<string>();
        foreach (int tab in p.Tabs.Keys)
        {
            p.Show(tab);
            var rows = p.Form.Current.Rows.Where(IsRow).ToList();
            var native = rows.OrderBy(c => c.Y).Select(c => c.Name).ToList();
            Assert.That(rows.Where(c => c.Kind != OptionKind.Radio).Select(c => c.Y), Is.Ordered, $"page {tab}: the keys go through the rows from the top down");
            var movie = rows.OrderBy(c => p.Control(c.Name) is { } o ? Y(o, p.H) : double.NaN).Select(c => c.Name).ToList();
            foreach (var (under, ours) in Places)
            {
                if (!native.Contains(under)) continue;
                found.Add(under);
                Assert.That(native.Skip(native.IndexOf(under) + 1).Take(ours.Length), Is.EqualTo(ours), $"under {under}");
                Assert.That(movie.Skip(movie.IndexOf(under) + 1).Take(ours.Length), Is.EqualTo(ours), $"under {under} in the original window");
            }
        }
        Assert.That(found, Is.EquivalentTo(Places.Select(q => q.Under)));
    }

    /// <summary>The Gamepad page of the data without a vibration row: our strength slider stands after the client's last row, with a line
    /// before the rows that follow, in both windows.</summary>
    [Test, GameData]
    public void WithoutItsClientRowOursStandsAfterTheLastOne()
    {
        var p = OptionFormTests.Open(features: true, setup: h => h.Features.Remove(0xc3));
        p.Show(p.Tabs.Keys.First(t => { p.Show(t); return p.Row("m_padRumbleStrength") != null && p.Row("m_bGamePadUse") != null; }));
        Assert.That(p.Row("m_bVibration"), Is.Null);
        var rows = p.Form.Current.Rows.Where(c => IsRow(c) || c.Shown && c.Kind == OptionKind.Line).ToList();
        int at = rows.IndexOf(p.Row("m_padRumbleStrength"));
        Assert.That(rows[at + 1].Kind, Is.EqualTo(OptionKind.Line));
        foreach (var c in rows.Where(c => c.Own && c.Name.Length > 0 && p.Control(c.Name) != null))
            Assert.That(Y(p.Control(c.Name), p.H), Is.EqualTo(c.Y).Within(1), c.Name);
    }

    /// <summary>With more than one monitor, the list of them stands under the resolution.</summary>
    [Test, GameData]
    public void TheMonitorStandsUnderTheResolution()
    {
        var p = OptionFormTests.Open(own: false, setup: h => h.Dialog.AddOwnPages(new GameOptionTests.MonitorStore()));
        p.Show(p.Movie.Dialog.MovieIndex(6));
        var rows = p.Form.Current.Rows.Where(IsRow).ToList();
        string After(Func<OptionControl, double> y) => rows.OrderBy(y).SkipWhile(c => c.Name != "m_resolution").Skip(1).First().Name;
        Assert.That(After(c => c.Y), Is.EqualTo("m_monitor"));
        Assert.That(After(c => Y(p.Control(c.Name), p.H)), Is.EqualTo("m_monitor"), "in the original window");
    }

    /// <summary>A list of ours right under one of the client's stands in its column and is as wide; under the anti-aliasing list, which
    /// has no name beside it, ours has none either and says in its entries what it is.</summary>
    [TestCase(100)]
    [TestCase(150)]
    [GameData]
    [NonParallelizable]   // sets DrawnText.Percent, which every controller reads
    public void AListStandsInTheColumnOfTheOneAboveIt(int percent)
    {
        var (was, height, ascent) = (Accessibility.DrawnText.Percent, TextMeasure.HeightRatio, TextMeasure.AscentRatio);
        // without the heights of a font a line of larger letters is taken for too tall and measured as at 100 %
        (TextMeasure.HeightRatio, TextMeasure.AscentRatio) = (_ => 1.0, _ => 0.8);
        // a name that has just room beside the column at 100 %, so none for larger letters
        string key = OwnWords.Key("Monitor"), name = "";
        try
        {
            var plain = OptionFormTests.Open();
            plain.Show(plain.Movie.Dialog.MovieIndex(6));
            while (16 + Math.Ceiling(OptionFormTests.Width(plain.H, name + "n")) + 10 < plain.Row("m_resolution").X) name += "n";
            Assert.That(name.Length, Is.GreaterThan(5));
            Accessibility.DrawnText.Percent = () => percent;
            OwnWords.Tables = k => k == key ? name : OwnTexts.English.GetValueOrDefault(k);
            ListsStandInTheColumn(name);
        }
        finally { (Accessibility.DrawnText.Percent, TextMeasure.HeightRatio, TextMeasure.AscentRatio, OwnWords.Tables) = (was, height, ascent, null); }
    }

    static void ListsStandInTheColumn(string named)
    {
        var p = OptionFormTests.Open(own: false, setup: h => { h.Words = OwnWords.Tables; h.Dialog.AddOwnPages(new GameOptionTests.MonitorStore()); });
        p.Show(p.Movie.Dialog.MovieIndex(6));
        Assert.That(p.Form.Read(p.Row(ExperimentalOptionPage.LabelName("m_monitor")).Label), Is.EqualTo(named));
        double Num(string name, string what) => Rt.ToNumber(p.H.Get(p.Control(name), what));
        foreach (var (ours, above) in new[] { ("m_monitor", "m_resolution"), ("m_screenAa", "m_multisampling"), ("m_multisampling", "m_shadow") })
        {
            Assert.That((p.Row(ours).X, p.Row(ours).Width), Is.EqualTo((p.Row(above).X, p.Row(above).Width)), ours);
            Assert.That(Num(ours, "x"), Is.EqualTo(Num(above, "x")).Within(.5), ours + " in the original window");
            Assert.That(Num(ours, "width"), Is.EqualTo(Num(above, "width")).Within(.5), ours + " in the original window");
        }
        // larger letters take the room there is up to the list, no more
        var words = p.Control(ExperimentalOptionPage.LabelName("m_monitor"));
        Assert.That(Rt.ToNumber(p.H.Get(words, "x")) + Accessibility.DrawnText.Width(p.H, words), Is.LessThanOrEqualTo(Num("m_monitor", "x")), "the name ends before its list");
        if (Accessibility.DrawnText.Percent() > 100) Assert.That(Rt.ToNumber(p.H.Get(words, "width")), Is.LessThan(100), "the name has only the room up to the list");
        Assert.That(Accessibility.DrawnText.Width(p.H, words), Is.LessThanOrEqualTo(Rt.ToNumber(p.H.Get(words, "width")) - 3.9), "the name is cut");
        const double step = 37.25;     // from one list of the client's to the next: the shadows and the anti-aliasing had nothing between them
        Assert.That(p.Row("m_screenAa").Y - p.Row("m_multisampling").Y, Is.EqualTo(step).Within(.5));
        Assert.That(Y(p.Control("m_screenAa"), p.H) - Y(p.Control("m_multisampling"), p.H), Is.EqualTo(step).Within(.5), "in the original window");
        string name = ExperimentalOptionPage.LabelName("m_screenAa");
        Assert.That(p.Row(name).Shown, Is.False);
        Assert.That(Rt.ToBoolean(p.H.Get(p.Control(name), "visible")), Is.False);
        Assert.That(p.Form.Read(p.Row(name).Label), Is.Not.Empty, "the search has its name");
        Assert.That(p.Form.Read(p.Row("m_screenAa").Items[0]), Does.Contain("SMAA"));
    }

    /// <summary>The shadow list has our four entries in both windows and the phone's page, and a hover text; the switch under it is a check box
    /// of its own that is never grey. What is chosen reaches the client's shadowLevel and our quality with Apply.</summary>
    [Test, GameData]
    public void TheShadowListAndItsSwitchWorkInEveryWindow()
    {
        var store = new ShadowStore();
        var p = OptionFormTests.Open(own: false, setup: h => { h.Opt.GraphicOption.ShadowLevel = 2; h.Dialog.AddOwnPages(store); });
        p.Show(p.Movie.Dialog.MovieIndex(6));
        var list = p.Row(ShadowOptions.List);
        var round = p.Row(ShadowOptions.RoundControl);
        Assert.That(list.Items, Is.EqualTo(ShadowOptions.Labels));
        Assert.That((list.Items.Count, list.Index, round.Selected, round.Enabled, round.Label), Is.EqualTo((4, 3, true, true, ShadowOptions.RoundLabel)));
        Assert.That(list.Tip, Is.EqualTo(ShadowOptions.ListTip));
        var movie = p.Control(ShadowOptions.List);
        var provider = p.H.Get(movie, "dataProvider");
        Assert.That(Enumerable.Range(0, 4).Select(i => Rt.ToString(p.H.Get(p.H.Invoke(provider, "requestItemAt", (double)i), "label"))), Is.EqualTo(list.Items));
        Assert.That((Rt.ToInt32(p.H.Get(movie, "selectedIndex")), p.Movie.Movie.IsSelected(ShadowOptions.RoundControl)), Is.EqualTo((3, true)));
        Assert.That(Rt.ToString(p.H.Get(p.H.Get(movie, "_tooltipData"), "text")), Is.EqualTo(ShadowOptions.ListTip), "the hover text of the original window");
        foreach (var (_, folder) in OwnTexts.Languages)
        {
            var own = OwnTexts.Of(folder);
            foreach (string item in list.Items.Skip(1))
            {
                string word = own.GetValueOrDefault(OwnWords.Key(item));
                Assert.That(word, Is.Not.Null.And.Not.Empty, $"{item} has a text in {folder}");
                Assert.That(OptionFormTests.Width(p.H, word), Is.LessThan(list.Width - 40), $"{word} ({folder}) fits its list");
            }
        }
        var packs = StringKeysTests.Packs();
        string locale = LobbyFeatures.LocaleOf(packs);
        foreach (string language in StringKeysTests.Languages(packs))      // the first entry is the client's: this form has no table of its own
        {
            string word = GameStrings.FlashTable(packs, language, locale).GetValueOrDefault(list.Items[0]);
            Assert.That(word, Is.Not.Null.And.Not.Empty, language + " has the first entry's word");
            Assert.That(OptionFormTests.Width(p.H, word), Is.LessThan(list.Width - 40), $"{word} ({language}) fits its list");
        }

        Assert.That(p.Form.Choose(list, 0), Is.True);
        Assert.That((round.Enabled, round.Selected), Is.EqualTo((true, true)), "round shadows go without the sun's");
        Assert.That(p.Form.Choose(list, ShadowOptions.Low), Is.True);
        Assert.That(p.Form.Press(round), Is.True);
        p.Form.Apply();
        Assert.That((p.Native.Opt.GraphicOption.ShadowLevel, store.Quality), Is.EqualTo((3, ShadowOptions.Low)));
        p.Movie.Movie.SetSelectedIndex(ShadowOptions.List, 0);
        p.Movie.Dialog.Call("OnSave");
        Assert.That((p.Movie.Opt.GraphicOption.ShadowLevel, store.Quality), Is.EqualTo((1, ShadowOptions.Low)), "in the original window");
    }

    sealed class ShadowStore : IExperimentalStore
    {
        public int Quality = ShadowOptions.High;
        public bool Get(string key) => false;
        public string Lock(string key) => null;
        public void Save(IReadOnlyList<KeyValuePair<string, bool>> values) { }
        public int GetChoice(string key) => key == ShadowOptions.Key ? Quality : 0;
        public void SaveChoices(IReadOnlyList<KeyValuePair<string, int>> values)
        {
            foreach (var (k, v) in values) if (k == ShadowOptions.Key) Quality = v;
        }
    }

    /// <summary>The two brightness sliders are there while the picture goes to an HDR screen: what is below moves down for them and
    /// back, also while the page is open.</summary>
    [Test, GameData]
    public void TheBrightnessSlidersComeWithTheHdrOutput()
    {
        var p = OptionFormTests.Open();
        int tab = p.Movie.Dialog.MovieIndexOf(p.Movie.Dialog.PageOf(OwnOptionTab.Graphics));
        p.Show(tab);
        var below = new[] { "m_multisampling", "m_screenAa", "m_vsync", "m_idleFrameCap", "m_effectStep" };
        (double[] Native, double[] Movie, double Height) Read() => (below.Select(n => p.Row(n).Y).ToArray(),
            below.Select(n => Y(p.Control(n), p.H)).ToArray(), p.Form.Current.Height);
        void Press(bool on)
        {
            Assert.That(p.Form.Press(p.Row("m_hdrOutput")), Is.True);
            p.Movie.Movie.SetSelected("m_hdrOutput", on);
            p.Native.Dialog.Update();
            p.Settle();
        }
        var sliders = new[] { "m_hdrPeakNits", "m_hdrPaperWhiteNits" };
        var off = Read();
        foreach (var s in sliders) Assert.That(p.Row(s).Shown, Is.False, s);
        Press(true);
        var on = Read();
        foreach (var s in sliders)
        {
            Assert.That(p.Row(s).Shown, Is.True, s);
            Assert.That(p.Row(s).Y, Is.GreaterThan(p.Row("m_hdrOutput").Y).And.LessThan(p.Row("m_multisampling").Y), s);
            // from the row above: the page of one server's data has one more row further up
            Assert.That(Y(p.Control(s), p.H) - Y(p.Control("m_hdrOutput"), p.H), Is.EqualTo(p.Row(s).Y - p.Row("m_hdrOutput").Y).Within(1), s + " in the original window");
        }
        double by = on.Native[0] - off.Native[0];
        Assert.That(by, Is.GreaterThan(40));
        Assert.That(on.Native.Zip(off.Native, (a, b) => a - b), Is.All.EqualTo(by).Within(.001));
        Assert.That(on.Movie.Zip(off.Movie, (a, b) => a - b), Is.All.EqualTo(by).Within(1));
        Assert.That(on.Height - off.Height, Is.EqualTo(by).Within(.001));
        Press(false);
        var again = Read();
        Assert.That(again.Native, Is.EqualTo(off.Native).Within(.001));
        Assert.That(again.Movie, Is.EqualTo(off.Movie).Within(.001));
        Assert.That(again.Height, Is.EqualTo(off.Height).Within(.001));
    }

    /// <summary>A page that is left and opened again, and a page with nothing of ours, keep their places.</summary>
    [Test, GameData]
    public void PlacesStayWhenAPageIsOpenedAgain()
    {
        var p = OptionFormTests.Open(features: true);
        Dictionary<string, double> Movie(int tab)
        {
            p.Show(tab);
            return p.Form.Current.Rows.Where(c => IsRow(c) && p.Control(c.Name) != null).GroupBy(c => c.Name).ToDictionary(g => g.Key, g => Y(p.Control(g.Key), p.H));
        }
        var first = p.Tabs.Keys.ToDictionary(t => t, Movie);
        foreach (int tab in p.Tabs.Keys) Assert.That(Movie(tab), Is.EquivalentTo(first[tab]), $"page {tab}");
    }

    /// <summary>What a page does not show stays away when the page is left and opened again, and when its button is pressed once more:
    /// the data of one server shows every row of the Graphics page each time it puts the page up.</summary>
    [Test, GameData]
    public void WhatIsHiddenStaysHidden()
    {
        var p = OptionFormTests.Open();
        int graphics = p.Movie.Dialog.MovieIndexOf(p.Movie.Dialog.PageOf(OwnOptionTab.Graphics));
        List<string> Seen() => ((AsContainer)p.H.Invoke(p.H.Entity, "getTabComponent", graphics)).Children
            .Where(c => Rt.ToBoolean(p.H.Get(c, "visible"))).Select(c => Rt.ToString(p.H.Get(c, "name"))).OrderBy(n => n, StringComparer.Ordinal).ToList();
        p.Show(graphics);
        var first = Seen();
        Assert.That(first, Does.Contain("m_hdrOutput").And.Not.Contain("m_hdrPeakNits").And.Not.Contain("m_frameLimitCustom"));
        p.Show(p.Tabs.Keys.First(t => t != graphics));
        p.Show(graphics);
        Assert.That(Seen(), Is.EqualTo(first), "opened again");
        p.H.Invoke(p.H.Entity, "updateTab");
        p.Settle();
        Assert.That(Seen(), Is.EqualTo(first), "its button pressed again");
    }

    /// <summary>A damage size set outside the window: the slider is grey, and the reason stands under it as under a grey row of ours.</summary>
    [Test, GameData]
    public void TheGreyDamageSizeSaysWhy()
    {
        const string why = "Set outside the window";
        var store = new GameOptionTests.Store { Locks = { [ReadabilityOptions.DamageTextScaleKey] = why } };
        var p = OptionFormTests.Open(own: false, setup: h => h.Dialog.AddOwnPages(store));
        p.Show(p.Movie.Dialog.MovieIndex(2));
        var slider = p.Row(ExperimentalOptionPage.DamageTextSlider);
        Assert.That(slider.Enabled, Is.False);
        var note = p.Row(ExperimentalOptionPage.NoteName(slider.Name));
        Assert.That(note, Is.Not.Null);
        Assert.That(p.Form.Read(note.Label), Is.EqualTo(why));
        Assert.That(note.Y - slider.Y, Is.InRange(18, 30));
        var below = p.Form.Current.Rows.Where(c => c.Shown && c.Y > slider.Y && c != note).MinBy(c => c.Y);
        Assert.That(below.Y - note.Y, Is.GreaterThan(15), below.Kind + " " + below.Name);
        var there = p.Control(note.Name);
        Assert.That(Rt.ToString(p.H.Get(there, "text")), Is.EqualTo(why));
        Assert.That(Y(there, p.H), Is.EqualTo(note.Y).Within(2), "in the original window");
    }

    /// <summary>The marks of the damage size slider end with its track, also where the data asks for one for each 1%.</summary>
    [Test, GameData]
    public void TheMarksOfTheDamageSizeFitTheTrack()
    {
        const string name = "m_damageTextScaleStep";
        var p = OptionFormTests.Open();
        p.Show(p.Movie.Dialog.MovieIndex(2));
        var slider = p.Control(name);
        foreach (double snap in new[] { Rt.ToNumber(p.H.Get(slider, "snapInterval")), 1.0 })
        {
            p.H.Set(slider, "snapInterval", snap);
            p.Movie.Tab.SetRange(name, GameOption.Interface.MinDamageTextScaleStep, GameOption.Interface.MaxDamageTextScaleStep);
            var marks = (AsDisplayObject)p.H.Get(slider, "m_gaps");
            Assert.That(Rt.ToNumber(p.H.Get(marks, "numChildren")), Is.EqualTo(16), $"a mark each 10%, snap {snap}");
            Assert.That(Rt.ToNumber(p.H.Get(marks, "width")), Is.LessThan(Rt.ToNumber(p.H.Get(p.H.Get(slider, "track"), "width"))));
        }
    }

    /// <summary>The names the merged rows had are still found, by the row that does their work now.</summary>
    [TestCase("limit frame rate in background", "m_bgFrameLimit")]
    [TestCase("damage text size", "m_damageTextScaleStep")]
    [TestCase("max zoom-out", "m_cameraZoomMax")]
    [TestCase("hdr monitor", "m_hdrOutput")]
    [TestCase("screen-space aa", "m_screenAa")]
    [GameData]
    public void TheOldNamesAreStillFound(string words, string control)
    {
        var p = OptionFormTests.Open();
        p.Form.Search(words);
        Assert.That(p.Form.Hits.Select(h => h.Control), Does.Contain(control));
    }
}
