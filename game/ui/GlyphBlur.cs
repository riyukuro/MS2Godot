using System;

namespace Ms2Godot.Ui;

/// <summary>
/// GlyphCache::recursiveBlur on one row or column: the Young / van Vliet recursive gaussian, sigma = radius / 2, rounded to bytes. The
/// factors are worked out once for a glyph, and its lines are blurred in place.
/// </summary>
readonly ref struct GlyphBlur
{
    [ThreadStatic] static float[] forward;
    readonly float b1, b2, b3, b4;
    readonly int pad;

    public GlyphBlur(float radius)
    {
        radius = Math.Max(radius, 0.62f);
        pad = (int)MathF.Ceiling(radius) + 3;
        float s = radius * 0.5f;
        float q = s < 2.5f ? 3.97156f - 4.14554f * MathF.Sqrt(1 - 0.26891f * s) : 0.98711f * s - 0.9633f, q2 = q * q, q3 = q2 * q;
        float b0 = 1 / (1.57825f + 2.44413f * q + 1.4281f * q2 + 0.422205f * q3);
        b2 = 2.44413f * q + 2.85619f * q2 + 1.26661f * q3;
        b3 = -1.4281f * q2 - 1.26661f * q3;
        b4 = 0.422205f * q3;
        b1 = 1 - (b2 + b3 + b4) * b0;
        b2 *= b0; b3 *= b0; b4 *= b0;
    }

    /// <summary>Blurs the <paramref name="n"/> values that stand <paramref name="step"/> apart.</summary>
    public void Run(Span<float> values, int step, int n)
    {
        int whole = n + 2 * pad;
        if (forward == null || forward.Length < whole) forward = new float[Math.Max(whole, 256)];
        var fw = forward.AsSpan(0, whole);
        float a1, a2 = 0, a3 = 0, a4 = 0;
        fw[..pad].Clear();
        for (int x = 0, i = 0; x < n + pad; x++, i += step)
        {
            a1 = b1 * (x < n ? values[i] : 0) + b2 * a2 + b3 * a3 + b4 * a4;
            fw[x + pad] = a1; a4 = a3; a3 = a2; a2 = a1;
        }
        a2 = a3 = a4 = 0;
        for (int x = whole - 1; x >= 0; x--)
        {
            a1 = b1 * fw[x] + b2 * a2 + b3 * a3 + b4 * a4;
            a4 = a3; a3 = a2; a2 = a1;
            if (x < pad || x >= n + pad) continue;
            values[(x - pad) * step] = (int)(a1 + 0.5f);
        }
    }
}
