namespace Ms2.Formats.Pixels;

/// <summary>
/// The lit texels of a glow (or additive) texture: their mean colour and the share of the surface they cover. The day and
/// night cycle's glow lights (World.NightLamps) take a glowing part's light colour from it, and leave out a texture lit all
/// over (a floor whose glow slot holds a specular map). Reads the top level of an uncompressed DDS file, or of a DXT1, DXT3
/// or DXT5 one, sampling at most <see cref="MaxBlocks"/> blocks a side.
/// </summary>
public static class GlowTexels
{
    /// <summary>The mean colour (0..1 per channel) of the lit texels and their share of all texels (0 when none is lit).</summary>
    public readonly record struct Result(float R, float G, float B, float Share);

    /// <summary>A texel is lit at this brightest channel (0..1) and an alpha of at least <see cref="MinAlpha"/>.</summary>
    public const float MinBright = 0.1f, MinAlpha = 0.5f;
    /// <summary>The most 4x4 blocks read along each side; a bigger texture is sampled evenly.</summary>
    public const int MaxBlocks = 64;

    /// <summary>The lit texels of <paramref name="dds"/>, or null for a file this cannot read (not DDS, another fourCC). With
    /// <paramref name="alpha"/> false the alpha channel is not read (a glow map: the shader adds its colour, and its alpha is
    /// mostly zero); with it true a texel needs <see cref="MinAlpha"/> (an alpha-blended or additive part's own texture).</summary>
    public static Result? Of(byte[] dds, bool alpha)
    {
        if (dds == null || dds.Length < 128 || dds[0] != 'D' || dds[1] != 'D' || dds[2] != 'S') return null;
        if (!DdsPixels.IsBlockCompressed(dds))
        {
            var rgba = DdsPixels.ToRgba(dds, out int w, out int h);
            if (rgba == null || w <= 0 || h <= 0) return null;
            var acc = new Acc { Alpha = alpha };
            int step = Math.Max(1, Math.Max(w, h) / (MaxBlocks * 4));
            for (int y = 0; y < h; y += step)
                for (int x = 0; x < w; x += step)
                {
                    int i = (y * w + x) * 4;
                    acc.Add(rgba[i] / 255f, rgba[i + 1] / 255f, rgba[i + 2] / 255f, rgba[i + 3] / 255f);
                }
            return acc.Result();
        }
        int hb = (BitConverter.ToInt32(dds, 12) + 3) / 4, wb = (BitConverter.ToInt32(dds, 16) + 3) / 4;
        uint four = BitConverter.ToUInt32(dds, 84);
        int size = four switch { 0x31545844 => 8, 0x33545844 or 0x35545844 => 16, _ => 0 };   // DXT1, DXT3, DXT5
        if (size == 0 || wb <= 0 || hb <= 0 || 128L + (long)wb * hb * size > dds.Length) return null;
        var a = new Acc { Alpha = alpha };
        Span<float> rgb = stackalloc float[48], alphas = stackalloc float[16];
        int sy = Math.Max(1, hb / MaxBlocks), sx = Math.Max(1, wb / MaxBlocks);
        for (int by = 0; by < hb; by += sy)
            for (int bx = 0; bx < wb; bx += sx)
            {
                int at = 128 + (by * wb + bx) * size;
                if (size == 8) Colour(dds, at, rgb, alphas, true);
                else
                {
                    if (four == 0x33545844) ExplicitAlpha(dds, at, alphas); else InterpolatedAlpha(dds, at, alphas);
                    Colour(dds, at + 8, rgb, alphas, false);
                }
                for (int t = 0; t < 16; t++) a.Add(rgb[t * 3], rgb[t * 3 + 1], rgb[t * 3 + 2], alphas[t]);
            }
        return a.Result();
    }

    struct Acc
    {
        double r, g, b;
        long lit, all;
        public bool Alpha;
        public void Add(float R, float G, float B, float A)
        {
            all++;
            if (Alpha && A < MinAlpha || Math.Max(R, Math.Max(G, B)) < MinBright) return;
            r += R; g += G; b += B; lit++;
        }
        public Result Result() => lit == 0 ? new(0, 0, 0, 0) : new((float)(r / lit), (float)(g / lit), (float)(b / lit), (float)lit / all);
    }

    static void Rgb565(ushort c, Span<float> o)
    {
        o[0] = ((c >> 11) & 31) / 31f; o[1] = ((c >> 5) & 63) / 63f; o[2] = (c & 31) / 31f;
    }

    // a DXT colour block: four palette colours, two index bits a texel; DXT1 with c0 <= c1 has a transparent black fourth
    static void Colour(byte[] d, int at, Span<float> rgb, Span<float> alpha, bool dxt1)
    {
        ushort c0 = BitConverter.ToUInt16(d, at), c1 = BitConverter.ToUInt16(d, at + 2);
        uint idx = BitConverter.ToUInt32(d, at + 4);
        Span<float> p = stackalloc float[12];
        Rgb565(c0, p[0..3]); Rgb565(c1, p[3..6]);
        bool four = !dxt1 || c0 > c1;
        for (int k = 0; k < 3; k++)
        {
            p[6 + k] = four ? (2 * p[k] + p[3 + k]) / 3 : (p[k] + p[3 + k]) / 2;
            p[9 + k] = four ? (p[k] + 2 * p[3 + k]) / 3 : 0;
        }
        for (int t = 0; t < 16; t++)
        {
            int i = (int)((idx >> (2 * t)) & 3);
            rgb[t * 3] = p[i * 3]; rgb[t * 3 + 1] = p[i * 3 + 1]; rgb[t * 3 + 2] = p[i * 3 + 2];
            if (dxt1) alpha[t] = !four && i == 3 ? 0 : 1;
        }
    }

    static void ExplicitAlpha(byte[] d, int at, Span<float> alpha)
    {
        ulong bits = BitConverter.ToUInt64(d, at);
        for (int t = 0; t < 16; t++) alpha[t] = ((bits >> (4 * t)) & 15) / 15f;
    }

    static void InterpolatedAlpha(byte[] d, int at, Span<float> alpha)
    {
        float a0 = d[at] / 255f, a1 = d[at + 1] / 255f;
        ulong bits = 0;
        for (int i = 0; i < 6; i++) bits |= (ulong)d[at + 2 + i] << (8 * i);
        for (int t = 0; t < 16; t++)
        {
            int i = (int)((bits >> (3 * t)) & 7);
            alpha[t] = i == 0 ? a0 : i == 1 ? a1
                : d[at] > d[at + 1] ? ((8 - i) * a0 + (i - 1) * a1) / 7
                : i == 6 ? 0 : i == 7 ? 1 : ((6 - i) * a0 + (i - 1) * a1) / 5;
        }
    }
}
