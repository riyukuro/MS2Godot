namespace Ms2.Formats.Options;

/// <summary>
/// The pickup / click outline's blur (OutlineRenderStep, outlinerenderstep.cpp:19-77; postprocessing.fxo OuterBlur_H /
/// OuterBlur_V, the OuterGaussianBlur ps). The mask (the outlined object in one channel, the player cut out in black) goes
/// through an across pass and a down pass, then the OutlineClick composite blends the blurred mask's colour around it.
/// Each pass is 9 point-sampled taps at the pixel's texel centre plus (i - 4) times a step, weights <see cref="Weights"/>.
/// The client's SetTexelSizeAndBlurOffsets (postprocessingservice.cpp:2543-2560) fills (i - 4) / width and (i - 4) / height,
/// but the compiled effect's preshader maps them so that the registers the GPU reads hold zero for the across pass and
/// (i - 4) / width for the down pass (every upload of a 1280x720 trace; one at 1024 wide used / 1024). So the across pass
/// is a copy and the down pass steps 0.5625 texel at 16:9: the client's ring is a thin line above and below the mask's
/// edges, nothing beside a vertical edge and single-pixel steps along a near-vertical one.
/// </summary>
public static class OutlineBlur
{
    /// <summary>The 9 tap weights (the ps's def c9 / c10), sum 1.</summary>
    public static readonly float[] Weights = { 0.05f, 0.09f, 0.13f, 0.15f, 0.16f, 0.15f, 0.13f, 0.09f, 0.05f };

    /// <summary>The across pass's step in u: the offsets it reads are all zero.</summary>
    public static float AcrossStep(int width, int height) => 0f;

    /// <summary>The down pass's step in v: one texel of the WIDTH, not of the height.</summary>
    public static float DownStep(int width, int height) => 1f / width;

    /// <summary>The 9 offsets as the pass's constant registers c0..c8.x hold them.</summary>
    public static float[] Offsets(float step)
    {
        var o = new float[Weights.Length];
        for (int i = 0; i < o.Length; i++) o[i] = (i - 4) * step;
        return o;
    }

    /// <summary>The down pass's taps gathered by the texel row they point-sample, relative to the pixel's row.</summary>
    public static SortedDictionary<int, float> DownRows(int width, int height)
    {
        var rows = new SortedDictionary<int, float>();
        var step = DownStep(width, height);
        for (int i = 0; i < Weights.Length; i++)
        {
            int row = (int)Math.Floor(0.5 + (i - 4) * (double)step * height);
            rows[row] = (rows.TryGetValue(row, out var w) ? w : 0f) + Weights[i];
        }
        return rows;
    }
}
