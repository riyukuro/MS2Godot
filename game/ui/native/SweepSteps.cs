namespace Ms2Godot.Ui.Native;

/// <summary>
/// The layers of a clip that its canvas steps through itself, for a light that plays once. Added pictures have a black ground, which
/// only an additive layer hides: parts that follow each other with the same blend share a layer, and any other part begins a new one.
/// </summary>
public sealed class SweepSteps
{
    readonly NativeSweep clip;
    readonly DrawLayer[] layers;
    int shown = -1;

    public int Frames => clip.Frames;

    /// <param name="add">The whole clip is an added picture of what it stands in.</param>
    public SweepSteps(NativeWindowCanvas canvas, DrawLayer under, NativeSweep clip, bool add)
    {
        this.clip = clip;
        layers = new DrawLayer[clip.Parts.Count];
        for (int i = 0; i < layers.Length; i++)
            layers[i] = i > 0 && (add || clip.Parts[i].Add == clip.Parts[i - 1].Add) ? layers[i - 1] : canvas.NewLayer(under, add || clip.Parts[i].Add);
    }

    /// <summary>Shows one frame, and nothing for a frame the clip does not have.</summary>
    public void Show(int frame)
    {
        if (frame == shown) return;
        if (shown >= 0)
            for (int i = 0; i < layers.Length; i++)
                if (i == 0 || layers[i] != layers[i - 1]) layers[i].Clear();
        shown = frame;
        if (frame < 0) return;
        for (int i = 0; i < layers.Length; i++)
        {
            var part = clip.Parts[i];
            if (frame < part.Frames.Length) NativeSweep.DrawPart(layers[i], part, frame, part.At(frame));
        }
    }
}
