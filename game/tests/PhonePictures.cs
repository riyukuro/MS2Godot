using System;
using System.Collections.Generic;
using System.Linq;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>A picture asked for by its name alone is its lowest layer: a page that shows one of several layers has to say so (":all"), or the
/// sign on a plate is missing without a word.</summary>
static class PhonePictures
{
    /// <summary>What a mean difference of the pixels says: a rim's light is less, a sign on a plate more.</summary>
    const double Seen = 4;

    /// <summary>The names whose picture has more on it than the page gets.</summary>
    public static IEnumerable<string> Lacking(PhoneArt art, IEnumerable<string> names)
    {
        foreach (string name in names.Where(n => n.Contains('#') && !n.Contains(':') && !n.Contains('*')))
            if (art.Sprite(name) is { } one && art.Sprite(name, all: true) is { } all && Differ(one.Trim(64), all.Trim(64)) is > Seen and var by) yield return $"{name} lacks a layer ({by:0.#})";
    }

    static double Differ(PhoneArt.Pixels a, PhoneArt.Pixels b)
    {
        if (Math.Abs(a.W - b.W) > 1 || Math.Abs(a.H - b.H) > 1) return 255;
        double sum = 0;
        int w = Math.Min(a.W, b.W), h = Math.Min(a.H, b.H);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                for (int c = 0; c < 4; c++) sum += Math.Abs(a.D[(y * a.W + x) * 4 + c] - b.D[(y * b.W + x) * 4 + c]);
        return sum / (4.0 * w * h);
    }
}
