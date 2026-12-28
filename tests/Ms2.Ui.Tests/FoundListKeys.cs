using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The arrow keys in the list of names under the search field of the bag and the bank, played on the movie and on the native window.</summary>
static class FoundListKeys
{
    /// <summary>The names shown under the field, the marked one in brackets, after each key and at last the text Enter takes.</summary>
    /// <param name="shown">The native window's list; null reads the movie's texts, whose marked name has another colour.</param>
    public static List<string> Walk(Player p, Action process, IItemSearchField field, Func<int, bool> step, Func<string> shown, int names)
    {
        void Pass(int n) { for (int i = 0; i < n; i++) { p.Tick(); process(); } }
        IEnumerable<(AsTextField Text, double Y)> Texts(AsDisplayObject o, double y)
        {
            if (!o.visible) yield break;
            y += o.y;
            if (o is AsTextField t) yield return (t, y);
            if (o is AsContainer box) foreach (var child in box.Children.ToArray()) foreach (var z in Texts(child, y)) yield return z;
        }
        string Rows() => shown != null ? shown() : string.Join(" ", Texts((AsDisplayObject)p.Stage, 0).Where(z => (z.Text.text ?? "").StartsWith("name") && z.Text.type != "input")
            .OrderBy(z => z.Y).Select(z => z.Text.textColor == 0xffffff ? z.Text.text : $"[{z.Text.text}]"));
        var steps = new List<string>();
        void Key(int by)
        {
            if (shown != null) { Assert.That(step(by), Is.True, "the key is the list's"); Pass(1); }
            else { uint code = by < 0 ? 38u : 40u; p.Key(code, 0, true); Pass(2); p.Key(code, 0, false); Pass(6); }
            steps.Add($"{(by < 0 ? "up" : "down")}: {Rows()}");
        }
        void Open()
        {
            field.FocusSearch(false); Pass(5);
            field.ClearSearch();
            field.FocusSearch(true); Pass(5);
            p.TypeText("n");
            field.SetCandidates(Enumerable.Range(0, names).Select(i => "name" + i).ToArray()); Pass(10);
            steps.Add("open: " + Rows());
        }
        Open();
        Key(-1);
        for (int i = 0; i < names + 1; i++) Key(1);
        for (int i = 0; i < names + 1; i++) Key(-1);
        Open();
        Key(1); Key(1);
        field.TakeCandidate(); Pass(8);
        steps.Add("taken: " + field.SearchText + " " + Rows());
        return steps;
    }

    public static string Shown(IReadOnlyList<string> names, int first, int rows, int marked) =>
        string.Join(" ", Enumerable.Range(first, Math.Min(rows, names.Count)).Select(i => i == marked ? $"[{names[i]}]" : names[i]));
}
