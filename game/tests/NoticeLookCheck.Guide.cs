using System.Reflection;
using Godot;
using Ms2.Formats.Text;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The guide's lines, tips and arrows, in both forms, with the texts the guide itself says.</summary>
public partial class NoticeLookDriver
{
    readonly HashSet<int> guideArrows = [];
    int guideArrow = 9000;

    async Task Guides(string how, bool all)
    {
        var c = hud.GuideEvent;
        if (c is not { Loaded: true }) { Fail("no guide"); return; }
        var assets = (UiAssets)Get(hud, "assets");
        c.NowMs = () => (uint)tick;
        c.ProjectWorld = static v => (v.X, v.Y);
        c.SystemSound = static _ => { };
        c.PlayVoiceAt = null;
        c.TipsWait = static () => false;
        var slot = hud.GetType().GetField("guideEvent", Private);
        var make = hud.GetType().GetMethod("NewGuideEvent", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("guide", "guideEvent", "ShowGuideEvent", () => c.PartHost != null, c.Process, () =>
        {
            foreach (int id in guideArrows) c.ReleaseArrow(id);
            guideArrows.Clear();
            c.Hide();
            slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make));
        });
        var said = TextsOf(assets);
        int[] Of(string kind) => [.. said[kind].OrderBy(i => c.GetGuideText((uint)i).Length).ThenBy(i => i)];
        bool Has(int id, string what) => c.GetGuideText((uint)id).Contains(what, StringComparison.OrdinalIgnoreCase);
        int[] lines = Of("uiTutorial"), sums = Of("uiSummary"), tips = Of("uiTextTip"), words = Of("uiArrowDialog");
        int keyed = lines.LastOrDefault(i => Has(i, "keyAction"), lines[^1]), marked = sums.LastOrDefault(i => Has(i, "<font"), sums[^1]);
        Say($"texts: line {keyed} {lines[^1]}, summary {sums[0]} {marked} {sums[^1]}, tip {tips[0]} {tips[^1]}, balloon {words[0]} {words[^1]}");

        await Case(part, "guide-line" + how, n =>
        {
            if (n == 0) c.ShowTutorial(1, keyed, true);
            if (n == 60) c.ShowTutorial(1, lines[0], false);
            if (n == 100) c.HideTutorial(1);
        }, all ? [2, 8, 14, 18, 22, 26, 40, 64, 68, 80, 102, 108, 114, 120, 124] : [40, 80]);
        await Case(part, "guide-line-long" + how, Once(() => c.ShowTutorial(1, lines[^1], true)), 40);
        // with a larger text the movie's plate and balloons keep the plain size and the words leave them: nothing to compare with
        bool larger = how.Contains("-text");
        if (!larger) await Case(part, "guide-sum" + how, n =>
        {
            if (n == 0) c.ShowSummary(1, marked);
            if (n == 60) c.HideSummary(1);
        }, all ? [2, 5, 8, 11, 14, 18, 22, 26, 40, 62, 66, 70, 75, 80, 84] : [40]);
        if (!larger) await Case(part, "guide-sum-long" + how, Once(() => c.ShowSummary(1, sums[^1])), 40);
        await Case(part, "guide-tip" + how, n =>
        {
            if (n == 0) c.QueueOrShowTextTip(1, tips[tips.Length / 2]);
            if (n == 80) c.AdvanceTextTip(0);
        }, all ? [2, 6, 10, 13, 16, 20, 24, 28, 32, 36, 45, 60, 82, 86, 90, 95, 100, 104] : [60]);
        await Case(part, "guide-tip-long" + how, Once(() => c.QueueOrShowTextTip(1, tips[^1])), 60);
        double w = ((MovieDialog)slot.GetValue(hud)).Player.StageW, h = ((MovieDialog)slot.GetValue(hud)).Player.StageH;
        if (larger) return;
        Action<int> Point(double x, double y, int side, int align, int text) => Once(() =>
        {
            guideArrows.Add(++guideArrow);
            c.AddArrow(new GuideArrow(guideArrow, new System.Numerics.Vector3((float)Math.Round(w * x), (float)Math.Round(h * y), 0), side, align, text));
        });
        Action<int> Four(int align, int text) => n =>
        {
            // (not where the last one just fits: the movie measures its words a little wider and turns it there)
            for (int side = 0; side < 4; side++) Point(.2 + .19 * side, side == 0 ? .3 : .6, side, align, text)(n);
        };
        int own = words.LastOrDefault(i => Has(i, "keyText") || Has(i, "keyAction"), 0);
        await Case(part, "guide-arrows" + how, Four(1, words[words.Length / 2]), all ? [1, 5, 11, 20, 30, 39, 45] : [20]);
        await Case(part, "guide-arrows-long" + how, Four(1, words[^1]), 20);
        if (!all) return;
        await Case(part, "guide-arrows-first", Four(0, words[words.Length / 3]), 20);
        await Case(part, "guide-arrows-last", Four(2, words[words.Length / 3]), 20);
        // the second one comes while the first is on its way, and goes before it
        await Case(part, "guide-arrows-two", n =>
        {
            Point(.3, .3, 0, 1, words[words.Length / 3])(n);
            Point(.6, .6, 2, 1, words[words.Length / 3])(n - 12);
            if (n == 34) { guideArrows.Remove(guideArrow); c.ReleaseArrow(guideArrow); }
        }, 11, 14, 20, 30, 40);
        await Case(part, "guide-arrows-plain", Four(1, 0), 1, 11, 20, 30);
        if (own != 0) await Case(part, "guide-arrows-key", Four(1, own), 20); else Say("no balloon with a key in this data");
        await Case(part, "guide-arrows-edge", n =>
        {
            Point(.01, .5, 0, 1, words[words.Length / 2])(n);
            Point(.99, .2, 3, 1, words[words.Length / 2])(n);
            Point(.5, .98, 0, 1, words[words.Length / 2])(n);
            Point(.4, .02, 2, 1, words[words.Length / 2])(n);
        }, 20);
    }

    /// <summary>The texts of the guide's events by what shows them.</summary>
    internal static Dictionary<string, SortedSet<int>> TextsOf(UiAssets assets)
    {
        var all = new Dictionary<string, SortedSet<int>>();
        var strings = GuideStrings.Shared(assets.Packs, assets.Language);
        foreach (var e in GuideTable.Load(assets.Packs).Events) Walk(e);
        return all;

        void Walk(TableXml.Node node)
        {
            foreach (var n in node.Elements())
            {
                if (n["textId"] is { } t && uint.TryParse(t, out uint id) && (n["type"] ?? node["type"] ?? n.Name) is var kind && strings.Text(id) is { Length: > 0 })
                {
                    if (!all.TryGetValue(kind, out var set)) all[kind] = set = new();
                    set.Add((int)id);
                }
                Walk(n);
            }
        }
    }
}
