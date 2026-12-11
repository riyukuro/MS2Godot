using System.Text.RegularExpressions;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GitHub issue #27: a guide / tutorial text's key tokens ([[keyAction:..]], [[keyActionSub:..]], [[keyText:..]],
/// [[keyDirection:..]], uiguideeventarrow.cpp:389-460) each draw their key (an arrow clip or the key's name) on the cap.
/// Needs MS2_DATA; the restore data and the GMS2 data both run it.
/// </summary>
[DataFixture]
public class GuideKeyPromptTests
{
    static readonly Regex KeyTag = new(@"\[\[(keyText|keyAction|keyActionSub|keyDirection):([^\]]*)\]\]", RegexOptions.Compiled);

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static KeyTable keys { get => keysBySet.Value; set => keysBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static readonly PerDataSet<GameTables> tablesBySet = new();
    static readonly PerDataSet<KeyTable> keysBySet = new();

    static UiModel Model()
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
            keys = new KeyTable(packs, "en");
        }
        return new UiModel(tables) { Keys = keys };
    }

    static (GuideEventController c, UiHost h, object tutorial) Open()
    {
        var model = Model();
        var c = new GuideEventController { Strings = GuideStrings.Parse(packs, "en") };
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return (c, h, h.Child("guideTutorial"));
    }

    static List<object> KeyCaps(UiHost h, object tutorial)
    {
        var container = h.Get(h.Get(h.Get(tutorial, "m_text"), "container"), "instance");
        int n = (int)Rt.ToNumber(h.Get(container, "numChildren"));
        var caps = new List<object>();
        for (int i = 0; i < n; i++)
        {
            var kid = h.Invoke(container, "getChildAt", i);
            if ((kid as AsObject)?.Class?.LocalName == "guide_key") caps.Add(kid);
        }
        return caps;
    }

    /// <summary>What the cap shows: the arrow clip's frame label for an arrow key, else the key's name; "" when it draws nothing.</summary>
    static string Drawn(UiHost h, object cap)
    {
        if (Rt.ToBoolean(h.Get(h.Get(cap, "arrow"), "visible"))) return "arrow:" + Rt.ToString(h.Get(h.Get(cap, "arrow"), "currentLabel"));
        var tf = h.Get(cap, "textField");
        return Rt.ToBoolean(h.Get(tf, "visible")) ? Rt.ToString(h.Get(tf, "text")) : "";
    }

    /// <summary>The first text id of each distinct token (name and value) of the guide table.</summary>
    static SortedDictionary<string, uint> Tokens()
    {
        Model();
        var strings = GuideStrings.Shared(packs, "en");
        var first = new SortedDictionary<string, uint>(StringComparer.Ordinal);
        foreach (uint id in strings.Ids)
            foreach (Match m in KeyTag.Matches(strings.Text(id)))
                first.TryAdd(m.Groups[1].Value + ":" + m.Groups[2].Value, id);
        return first;
    }

    [Test]
    [GameData]
    public void EveryKeyTokenOfTheGuideTableDrawsItsKeyOnTheCap()
    {
        var tokens = Tokens();
        Assert.That(tokens.Count, Is.GreaterThan(5), "the guide table has key tokens");
        var (c, h, tutorial) = Open();
        var blank = new List<string>();
        int guide = 100;
        foreach (var (token, textId) in tokens)
        {
            c.ShowTutorial(guide, (int)textId, true);
            var caps = KeyCaps(h, tutorial);
            int want = 0;
            var parts = new List<(string name, string value)>();
            foreach (Match m in KeyTag.Matches(GuideStrings.Shared(packs, "en").Text(textId)))
            {
                string name = m.Groups[1].Value;
                if (name == "keyDirection") { want += 4; parts.Add((name, m.Groups[2].Value)); continue; }
                want++; parts.Add((name, m.Groups[2].Value));
            }
            Assert.That(caps.Count, Is.EqualTo(want), $"{token} (text {textId}): a cap for each key tag");
            int cap = 0;
            foreach (var (name, value) in parts)
            {
                if (name == "keyDirection") { for (int i = 0; i < 4; i++) Assert.That(Drawn(h, caps[cap++]), Does.StartWith("arrow:"), $"{token}: direction key {i}"); continue; }
                string drawn = Drawn(h, caps[cap++]);
                int priority = name == "keyActionSub" ? 1 : 0;
                string expect = name == "keyText" ? value
                    : keys.GetKeyName(keys.FindKeyByActionAndPriority(GuideNames.ActionId(value), priority));
                // the arrow keys (Up, Down, Left, Right) draw as an arrow clip frame, every other key as its name
                string want1 = expect is "Up" or "Down" or "Left" or "Right" ? "arrow:" + expect : expect;
                Assert.That(drawn, Is.EqualTo(want1), $"{token} (text {textId}) draws the key the table names");
                if (drawn == "") blank.Add(token);
            }
            c.HideTutorial(guide);
        }
        TestContext.WriteLine($"{tokens.Count} distinct key tokens; drawn blank (no binding): [{string.Join(", ", blank.Distinct())}]");
    }

    [Test]
    [GameData]
    public void TheMoveInventoryAndActionKeysAreBoundAndDrawn()
    {
        // the tutorial prompts of the report: the arrow keys of a diagonal move and the inventory key
        var (c, h, tutorial) = Open();
        var strings = GuideStrings.Shared(packs, "en");
        foreach (string token in new[] { "keyAction:moveUp", "keyAction:moveLeft", "keyAction:moveRight", "keyAction:moveDown", "keyAction:dialogInventory", "keyAction:totalAction", "keyAction:jump", "keyAction:attack", "keyText:Tab" })
        {
            uint id = strings.Ids.FirstOrDefault(i => strings.Text(i).Contains("[[" + token + "]]"));
            if (id == 0) continue;      // a data set whose guide table never names it
            c.ShowTutorial(200, (int)id, true);
            var caps = KeyCaps(h, tutorial);
            Assert.That(caps, Is.Not.Empty, token);
            Assert.That(caps.Select(k => Drawn(h, k)), Has.All.Not.Empty, $"{token} (text {id}): every cap draws its key");
            c.HideTutorial(200);
        }
    }

    [Test]
    [GameData]
    public void TheGuidePaneRunsOnTheHudModelWithTheKeyTable()
    {
        // the pane reads the bindings from its model (CKeyTable::GetActionKeyName): the field's HUD gives it the HUD model, whose
        // key table holds the bindings; a model of its own has the empty table and every keyAction key drew a blank cap
        string path = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && path == null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "game/ui/HudScene.cs"))) path = Path.Combine(d.FullName, "game/ui/HudScene.cs");
        Assert.That(path, Is.Not.Null, "HudScene.cs above the test directory");
        string s = Regex.Replace(File.ReadAllText(path), @"\s+", " ");
        Assert.That(s.Contains("guideEvent = new MovieDialog(assets, GuideEvent, hudModel,"), Is.True, "the guide pane takes the HUD model");
        Assert.That(s.Contains("guideEvent = new MovieDialog(assets, GuideEvent, NewModel(),"), Is.False, "and not a model of its own");
    }
}
