using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The layers of a clip that its canvas steps through itself, for a light that plays once. Added pictures have a black ground, which
/// only an additive layer hides: parts that follow each other with the same blend share a layer, and any other part begins a new one.
/// A light that goes round and round moves its pictures instead, those no mask cuts: each is drawn once, on a layer of its own. What a
/// mask leaves of the others is cut in the first round and kept.
/// </summary>
public sealed class SweepSteps
{
    static readonly NativeSweep.Part Whole = new() { Frames = new[] { (Transform2D.Identity, Colors.White) } };

    readonly NativeSweep clip;
    readonly DrawLayer[] layers;
    readonly ShaderMaterial[] maps;         // of the parts that add to their colours; each has a layer of its own
    readonly LayerTrack[] tracks;           // of the parts that are drawn once and moved
    readonly List<NativeSweep.Piece>[][] cuts;  // of the masked parts of a light that goes round, by frame
    int shown = -1;

    public int Frames => clip.Frames;

    /// <param name="add">The whole clip is an added picture of what it stands in.</param>
    /// <param name="moves">Parts of one picture behind no mask are drawn once, and a frame only moves them; what a mask cuts is cut once.</param>
    public SweepSteps(NativeWindowCanvas canvas, DrawLayer under, NativeSweep clip, bool add, bool moves = false)
    {
        this.clip = clip;
        layers = new DrawLayer[clip.Parts.Count];
        maps = new ShaderMaterial[layers.Length];
        tracks = new LayerTrack[layers.Length];
        var into = under;
        for (int i = 0; i < layers.Length; i++)
        {
            var part = clip.Parts[i];
            bool same = i > 0 && SameStencil(part.Stencil, clip.Parts[i - 1].Stencil);
            if (!same && (i > 0 || part.Stencil != null))
            {
                into = part.Stencil == null ? under : canvas.NewLayer(under);
                if (part.Stencil != null) NativeSweep.FillStencil(into, part.Stencil);
            }
            bool adds = add || part.Add;
            if (moves && part.Mask != null) (cuts ??= new List<NativeSweep.Piece>[layers.Length][])[i] = new List<NativeSweep.Piece>[part.Frames.Length];
            if (moves && part.Adds == null && part.Mask == null && part.Stencil == null && part.Pictures is { Length: 1 })
            {
                layers[i] = canvas.NewLayer(into, adds);
                NativeSweep.DrawPart(layers[i], Whole, 0, part.Pictures[0]);
                tracks[i] = new LayerTrack(layers[i], part);
                tracks[i].Show(shown);      // away until the clip runs
                continue;
            }
            if (same && tracks[i - 1] == null && part.Adds == null && maps[i - 1] == null && (add || part.Add == clip.Parts[i - 1].Add)) { layers[i] = layers[i - 1]; continue; }
            layers[i] = canvas.NewLayer(into, adds);
            if (part.Adds == null) continue;
            maps[i] = new ShaderMaterial { Shader = ColorMap.ShaderOf(adds ? 1 : 0) };
            RenderingServer.CanvasItemSetMaterial(layers[i].Id, maps[i].GetRid());
        }
    }

    static bool SameStencil(Vector2[] a, Vector2[] b) => a == b || a != null && b != null && a.AsSpan().SequenceEqual(b);

    /// <summary>Shows one frame, and nothing for a frame the clip does not have.</summary>
    public void Show(int frame)
    {
        if (frame == shown) return;
        if (shown >= 0)
            for (int i = 0; i < layers.Length; i++)
                if (tracks[i] == null && (i == 0 || layers[i] != layers[i - 1])) layers[i].Clear();
        shown = frame;
        foreach (var t in tracks) t?.Show(frame);
        if (frame < 0) return;
        for (int i = 0; i < layers.Length; i++)
        {
            var part = clip.Parts[i];
            if (tracks[i] != null || frame >= part.Frames.Length) continue;
            if (maps[i] != null && part.Adds[frame] is var plus)      // the picture is drawn with what multiplies it already
                ColorMap.Set(maps[i], new ColorMap(new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(plus.R, plus.G, plus.B, plus.A)));
            if (cuts?[i] is not { } kept) NativeSweep.DrawPart(layers[i], part, frame, part.At(frame));
            else if (kept[frame] is { } cut) NativeSweep.DrawCut(layers[i], cut);
            else
            {
                var picture = part.At(frame);
                bool whole = !picture.Quads.Exists(q => q.Tex == null && q.File != null);       // else it is cut again when its atlas is there
                cut = whole ? kept[frame] = new() : null;
                NativeSweep.DrawPart(layers[i], part, frame, picture, cut: cut);
            }
        }
    }
}
