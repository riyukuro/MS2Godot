using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>Captions far too long for their buttons, for as long as it lives. The original window and the drawn one both make them smaller:
/// <see cref="Compare"/> asks that they leave them at the same height.</summary>
sealed class LongLabels : IDisposable
{
    readonly Dictionary<string, string> table, was = new();

    public LongLabels(UiAssets assets, IEnumerable<string> keys)
    {
        table = UiAssets.StringTable(assets.Packs, assets.Language);
        foreach (string key in keys.Distinct())
        {
            was[key] = table[key];
            table[key] += new string('m', 24);
        }
    }

    public void Dispose() { foreach (var (key, text) in was) table[key] = text; }

    /// <summary>Where the labels are drawn in the boxes (screen pixels), in the original (<paramref name="open"/> with true) and then in the drawn window.</summary>
    public static async Task Compare(Func<bool, Task<Rect2[]>> open, Func<Task<Image>> shot, string[] names, Action<bool, string> check)
    {
        var seen = new List<Rect2?[]>();
        bool set = Settings.OriginalInventory, letters = Ui.Native.LetterLine.AsTheMovies;
        try
        {
            Ui.Native.LetterLine.AsTheMovies = true;
            foreach (bool original in new[] { true, false })
            {
                Settings.OriginalInventory = original;
                var boxes = await open(original);
                using var image = await shot();
                var ink = new DrawnInk(image);
                seen.Add(boxes.Select(b => ink.Box(b)).ToArray());
            }
        }
        finally { (Settings.OriginalInventory, Ui.Native.LetterLine.AsTheMovies) = (set, letters); }
        for (int i = 0; i < names.Length; i++)
        {
            if (seen[0][i] is not { } movie || seen[1][i] is not { } drawn) { check(false, $"long label, {names[i]}: nothing is drawn"); continue; }
            string places = FormattableString.Invariant($"long label, {names[i]}: {drawn.Position.Y} to {drawn.End.Y}, in the movie {movie.Position.Y} to {movie.End.Y}");
            GD.Print("   " + places);
            check(Math.Abs(drawn.Position.Y - movie.Position.Y) <= 1 && Math.Abs(drawn.End.Y - movie.End.Y) <= 1, places);
        }
    }
}
