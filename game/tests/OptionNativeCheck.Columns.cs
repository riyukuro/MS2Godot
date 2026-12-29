using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The part that measures where the rows stand, by their places and the widths of their texts: quick enough for every language.</summary>
public partial class OptionNativeDriver
{
    static bool RowIsList(AsDisplayObject o, UiHost h) => !Rt.IsNullish(h.Get(o, "dropdownAni"));

    /// <summary>
    /// On every page of the native window: which texts are wider than their field, the lists of ours between two
    /// lines stand in one column, no row lies on another one, and which steps there are between rows. Then the same rows in the original
    /// window: at the same places, no name reaching its list.
    /// </summary>
    async Task Columns()
    {
        bool original = Settings.OriginalInventory;
        var places = new Dictionary<(int Page, string Name), (double X, double Y)>();
        var smaller = new List<string>();       // the window draws these smaller, so that they fit
        var steps = new SortedDictionary<string, int>(StringComparer.Ordinal);
        try
        {
            Settings.OriginalInventory = false;
            await Open();
            var width = (Func<string, double>)typeof(OptionForm).GetField("textWidth", Private)!.GetValue(Window.Form);
            string Text(string t) => Window.Form.Read(t) ?? "";
            int texts = 0;
            foreach (int n in Numbers().ToArray())
            {
                if (!Host.ShowTab(n) || Window.OnKeys) continue;
                await Frames(3);
                foreach (bool hdr in RowOf("m_hdrOutput") is { Enabled: true } ? new[] { false, true } : new[] { false })
                {
                    if (hdr) { Window.Form.Press(RowOf("m_hdrOutput")); await Frames(3); }
                    var rows = Window.Rows.Where(c => c.Shown).ToArray();
                    string at = $"page{n}{(hdr ? " with hdr" : "")}";
                    double? column = null;
                    OptionControl above = null;
                    foreach (var c in rows.OrderBy(c => c.Y))
                    {
                        if (c.Kind == OptionKind.Line) column = null;
                        string what = $"{at} {c.Kind} {c.Name} \"{Text(c.Label)}\"";
                        double room = c.Kind switch { OptionKind.Check => c.Width - 28, OptionKind.Radio => c.Width - 23, OptionKind.Heading or OptionKind.Note => c.Width, OptionKind.Button => c.Width - 10, _ => double.NaN };
                        if (!double.IsNaN(room) && Text(c.Label).Length > 0)
                        {
                            texts++;
                            double w = width(Text(c.Label));
                            if (w > room + .5) smaller.Add(FormattableString.Invariant($"{what}: {w:0} wide, room for {room:0}"));
                        }
                        if (c.Kind == OptionKind.Drop)
                        {
                            // the original window cuts an entry that is too long; this machine's screens are not the longest names
                            if (c.Name == "m_monitor" && Settings.TextSize == 100)
                                foreach (string item in MonitorChoice.BuildRows([new(0, 3840, 2160, true), new(1, 3840, 2160, false)]).Select(r => r.Label).Append(OwnWords.Of("{0} (Disconnected)", 3)))
                                {
                                    double w = width(item);
                                    GD.Print(FormattableString.Invariant($"option native columns: monitor \"{item}\" {w:0} wide, room for {c.Width - 34:0}"));
                                    Check(w <= c.Width - 34, FormattableString.Invariant($"{what} entry \"{item}\": {w:0} wide, room for {c.Width - 34:0}"));
                                }
                            foreach (string item in c.Items)
                            {
                                texts++;
                                double w = width(Text(item));
                                if (w > c.Width - 34) smaller.Add(FormattableString.Invariant($"{what} entry \"{Text(item)}\": {w:0} wide, room for {c.Width - 34:0}"));
                            }
                            // a list of the client's own without a name beside it stands at the edge
                            if (c.Own || c.X > 40)
                            {
                                Check(column is not { } x || Math.Abs(x - c.X) < .5, FormattableString.Invariant($"{what}: its list begins at {c.X:0}, the one above it at {column:0}"));
                                column = c.X;
                            }
                        }
                        if (c.Kind is not (OptionKind.Heading or OptionKind.Input or OptionKind.Note))
                        {
                            if (above != null)
                            {
                                string step = FormattableString.Invariant($"{above.Kind}>{c.Kind} {c.Y - above.Y:0}");
                                steps[step] = steps.GetValueOrDefault(step) + 1;
                                bool beside = Math.Abs(c.Y - above.Y) < 2 && Math.Abs(c.X - above.X) > 20;
                                if (above.Kind != OptionKind.Line && c.Kind != OptionKind.Line && !beside)
                                    Check(c.Y - above.Y >= 22, FormattableString.Invariant($"{what}: {c.Y - above.Y:0} under {above.Name}"));
                            }
                            above = c;
                        }
                    }
                    Check(rows.Length == 0 || rows.Max(c => c.Y) < Window.Page.Height + 40, FormattableString.Invariant($"{at}: the last row at {rows.Max(c => c.Y):0}, the page ends at {Window.Page.Height:0}"));
                    if (!hdr) foreach (var c in rows) if (c.Name.Length > 0) places.TryAdd((n, c.Name), (c.X, c.Y));
                    if (hdr) { Window.Form.Press(RowOf("m_hdrOutput")); await Frames(3); }
                }
            }
            GD.Print($"option native columns: {texts} texts, {places.Count} places; steps " + string.Join(", ", steps.Select(s => $"{s.Key} x{s.Value}")));
            GD.Print($"option native columns: {smaller.Count} texts are drawn smaller to fit" + (Settings.TextSize == 100 ? ":\n  " + string.Join("\n  ", smaller) : ""));
            Check(texts > 150, $"only {texts} texts were measured");
            Host.Dialog.DropAllChanges();
            Host.Movie.Close();
            await Until(() => View.Movie == null, 200);

            Settings.OriginalInventory = true;
            await Open();
            int same = 0, drawn = 0;
            // a data set whose Graphics page has a second set of rows has other places on its pages than the native window, which
            // draws those of the client's own
            var graphics = View.Movie.Host.Invoke(View.Movie.Host.Entity, "getTabComponent", places.Keys.First(k => k.Name == "m_hdrOutput").Page);
            bool other = !Rt.IsNullish(View.Movie.Host.Get(graphics, "showAdvanced"));
            foreach (int n in places.Keys.Select(k => k.Page).Distinct().ToArray())
            {
                if (!Host.ShowTab(n)) continue;
                await Frames(4);
                var h = View.Movie.Host;
                if (h.Invoke(h.Entity, "getTabComponent", n) is not AsContainer page) continue;
                foreach (var ((at, name), (x, y)) in places)
                {
                    if (at != n || page.Children.FirstOrDefault(o => Rt.ToString(h.Get(o, "name")) == name) is not { } o) continue;
                    same++;
                    Check(Rt.ToBoolean(h.Get(o, "visible")), $"page{n} {name}: not shown in the original window");
                    double dx = Rt.ToNumber(h.Get(o, "x")) - x, dy = Rt.ToNumber(h.Get(o, "y")) - y;
                    // larger texts: each window puts a list after the name as it draws it
                    if (Settings.TextSize != 100 && page.Children.FirstOrDefault(l => Rt.ToString(h.Get(l, "name")) == ExperimentalOptionPage.LabelName(name)) is { } label && dx < 4)
                    {
                        double end = Rt.ToNumber(h.Get(label, "x")) + Ms2.Ui.Accessibility.DrawnText.Width(h, label);
                        Check(!Rt.ToBoolean(h.Get(label, "visible")) || !RowIsList(o, h) || end <= Rt.ToNumber(h.Get(o, "x")), FormattableString.Invariant($"page{n} {name}: its name ends at {end:0}, the list begins at {Rt.ToNumber(h.Get(o, "x")):0}"));
                        double letters = Ms2.Ui.Accessibility.DrawnText.Width(h, label), field = Rt.ToNumber(h.Get(label, "width"));
                        Check(!Rt.ToBoolean(h.Get(label, "visible")) || !RowIsList(o, h) || letters <= field - 3.9, FormattableString.Invariant($"page{n} {name}: its name is cut, {letters:0.0} wide in a field of {field:0.0} (multiline {h.Get(label, "multiline")}, wrap {h.Get(label, "wordWrap")})"));
                        dx = 0;
                    }
                    if (!other) Check(Math.Abs(dy) < 3 && Math.Abs(dx) < 4, FormattableString.Invariant($"page{n} {name}: {dx:0.0} right and {dy:0.0} below its place in the native window"));
                }
                // the names beside our lists as they are on the screen: none is cut at its field's edge
                foreach (var f in View.Movie.View.FindChildren("*", "", true, false).OfType<FieldNode>())
                    if (f.IsVisibleInTree() && f.Field.Parent == page && f.Field.name.EndsWith("Label") && !f.Field.wordWrap && !f.Field.multiline && f.Field.autoSizeMode == "none")
                    {
                        drawn++;
                        Check(f.DrawnWidth <= f.Field.Box.W - 3.5, FormattableString.Invariant($"page{n} {f.Field.name} \"{f.Field.DrawnText}\": drawn {f.DrawnWidth:0.0} wide in a field of {f.Field.Box.W:0.0}"));
                    }
                // what the native window has not is not there either
                foreach (var o in page.Children)
                    if (Rt.ToString(h.Get(o, "name")) is { } name && name.StartsWith("m_hdr") && Rt.ToBoolean(h.Get(o, "visible")))
                        Check(places.ContainsKey((n, name)), $"page{n} {name}: shown in the original window only");
            }
            Check(same > 100, $"only {same} rows were compared");
            Check(drawn > 5, $"only {drawn} drawn names were measured");
            GD.Print($"option native columns: {same} rows compared with the original window, {drawn} drawn names measured");
            Host.Movie.Close();
            await Until(() => View.Movie == null, 200);
        }
        finally { Settings.OriginalInventory = original; }
    }
}
