using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The health bars over the heads (<see cref="HpBarSigns"/>) in both forms (<see cref="HeadSignLook"/>): every rank, friendly and
/// hostile, every width from empty to full, the scales of the survival fields, bars that overlap, and bars that change while they
/// stand.
/// </summary>
public sealed partial class HpBarLookCheck : HeadSignLook
{
    static readonly int[] Ranks = { 0, 1, 2, 3, 4, 6, 7, 10, 100 };
    static readonly Vector2[] Stretches = { HpBarClip.StretchOf(false, false), HpBarClip.StretchOf(true, false), HpBarClip.StretchOf(true, true) };
    HpBarSigns bars;

    protected override string Title => "health bar look";
    protected override int Shown => bars.All.Count;
    protected override int Paints => bars.Paints;
    protected override bool AnyClip => bars.Clips > 0;
    protected override string Gap => bars.Art.Gap;
    protected override void Open() => bars = new HpBarSigns(Layer, FieldContents.Ui(PackSet.Shared(Settings.DataDir)));
    protected override void Rescale(float u) => bars.Rescale(u);
    protected override void Clear() { foreach (var b in bars.All.ToArray()) b.Free(); }

    protected override IEnumerable<(string, int, Func<int, float, int>)> Pages(Vector2 stage)
    {
        long[] parts = { 0, 1, 3, 8, 25, 50, 77, 99, 100 };
        int n = Ranks.Length * parts.Length * 2;
        yield return ("ranks", n, (from, u) => Grid(stage, from, n, 100, 34, (i, at) =>
            Put(at, Ranks[i / 2 % Ranks.Length], i % 2 == 0, parts[i / 2 / Ranks.Length], 100, Vector2.One)));
        // one step of the full width after the other
        yield return ("widths", 130, (from, u) => Grid(stage, from, 130, 100, 34, (i, at) =>
            Put(at, i < 65 ? 1 : 4, i % 2 == 0, i % 65, 64, Vector2.One)));
        int m = Ranks.Length * Stretches.Length * 2;
        yield return ("scales", m, (from, u) => Grid(stage, from, m, 200, 60, (i, at) =>
            Put(at, Ranks[i / 2 % Ranks.Length], i % 2 == 0, 63, 100, Stretches[i / 2 / Ranks.Length])));
        yield return ("crowd", 60, (from, u) =>
        {
            for (int i = 0; i < 60; i++) Put(new Vector2(200 + i % 10 * 31.3f, 150 + i / 10 * 5.4f), Ranks[i % Ranks.Length], i % 3 == 0, i + 20, 80, Vector2.One);
            return 60;
        });
        yield return ("changed", 1, (from, u) =>
        {
            for (int i = 0; i < 40; i++)
            {
                var at = new Vector2(80 + i % 8 * 100.3f, 100 + i / 8 * 40.4f);
                var b = Put(at, 1, true, 100, 100, Vector2.One);
                bool dirty = true;
                if (i % 4 == 1) b.Hide();
                b.Draw(Stage(at), i % 4 == 2 ? 3 : 1, i % 2 == 0, 10 + i, 100, ref dirty);
                if (i % 4 == 3) b.Hide();
                // without the mark of a change the bar keeps its width
                dirty = false;
                if (i % 4 == 0) b.Draw(Stage(at), 1, false, 90, 100, ref dirty);
                // one that was hidden opens with what the actor has then
                if (i % 8 == 7) b.Draw(Stage(at), 1, i % 2 == 0, 90, 100, ref dirty);
            }
            return 1;
        });
    }

    Vector2 Stage(Vector2 at) => at * Unit;

    HpBarSign Put(Vector2 at, int rank, bool friendly, long cur, long max, Vector2 stretch)
    {
        var b = bars.Add(stretch);
        bool dirty = true;
        b.Draw(Stage(at), rank, friendly, cur, max, ref dirty);
        if (dirty) Fail("a drawn bar keeps the mark of its change");
        return b;
    }
}
