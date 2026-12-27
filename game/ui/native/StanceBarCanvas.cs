using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The stance gauge, drawn from <see cref="NativeStanceBar"/>. The fill of a step is drawn once into an item that shows a part of it; while
/// the stance runs only that part is set. The lights that run on are played by the renderer, and only while their step shows them. The
/// pictures, their places and how they flash and fade come from the player's own movie file.
/// </summary>
public sealed partial class StanceBarCanvas : NativeWindowCanvas
{
    public const string Movie = "uistancebar";
    const string Clip = "UIStanceBar", MainName = "m_main", Main = Clip + "/" + MainName, GaugeName = "m_gauge", Gauge = Main + "/" + GaugeName, FillName = "m_step";
    /// <summary>The fill inside the gauge as the running movie shows it: where it starts and ends, and how high the cut is.</summary>
    const float FillX = 6, FillEnd = 190, FillHigh = 28;
    static readonly StringName NodeName = "StanceBar";

    readonly NativeStanceBar bar;
    readonly List<(LayerTrack Track, NativeSweep.Part Look, Shine Shine)> tracks = new();
    LayerTrack main;
    NativeSweep.Part mainLook;
    DrawLayer fill;
    float filled = -1;

    public StanceBarCanvas(NativeStanceBar bar, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, bar, assets, art, image, missing)
    {
        this.bar = bar;
        Name = NodeName;
    }

    /// <summary>The gauge's pictures, flattened before it is made.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Clip);
        foreach (var p in pics.Tracks(Main).Parts) if (p.Name == null && p.Pictures == null) pics.Sweep(PathOf(p));
        Ground(pics);
        for (int i = 1; i <= NativeStanceBar.Steps; i++) FillOf(pics, i);
    }

    /// <summary>A child without a name whose light runs on.</summary>
    static string PathOf(NativeSweep.Part p) => string.Create(CultureInfo.InvariantCulture, $"{Main}/{NativeArt.Standing}{p.Depth},{p.First}");

    static NativePicture Ground(NativePictures pics) => pics.Part(Gauge, "ground", static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity);
    static NativePicture FillOf(NativePictures pics, int step)
    {
        string name = FillName + step.ToString(CultureInfo.InvariantCulture);
        return pics.Part(Gauge, name, (n, _) => n == name, 0, Transform2D.Identity);
    }

    protected override void Make()
    {
        var root = NewLayer();
        main = new LayerTrack(root, mainLook = pics.Tracks(Clip).Parts.Find(p => p.Name == MainName));
        foreach (var p in pics.Tracks(Main).Parts)
        {
            var l = NewLayer(root, additive: p.Add);
            var shine = new Shine();
            shine.On(l, p.Add && p.Lights == null);       // a blend that changes comes with its frame
            tracks.Add((new LayerTrack(l, p), p, shine));
            if (p.Name == GaugeName)
            {
                DrawPicture(l, Ground(pics), Vector2.Zero);
                shine.On(fill = NewLayer(l), false);
            }
            else if (p.Pictures != null) DrawPicture(l, p.Pictures[0], Vector2.Zero);
            else
            {
                var light = pics.Sweep(PathOf(p));
                light.Draw(l, add: false);
                var over = NewLayer(l, additive: true);
                shine.On(over, true);
                light.Draw(over, add: true);
            }
        }
    }

    /// <summary>What a flash adds to the colours of a child. An item's own colour only multiplies them.</summary>
    sealed class Shine
    {
        readonly ShaderMaterial[] materials = new ShaderMaterial[2];
        readonly List<(Rid Item, bool Light)> layers = new(2);
        Color shown;
        bool lit;

        public void On(DrawLayer layer, bool light)
        {
            layers.Add((layer.Id, light));
            Put(layer.Id, light);
        }

        /// <summary>The child is added to what lies below it from now on, or no longer.</summary>
        public void Light(bool on)
        {
            if (on == lit) return;
            lit = on;
            foreach (var (item, light) in layers) Put(item, light || on);
        }

        void Put(Rid item, bool light)
        {
            ref var m = ref materials[light ? 1 : 0];
            if (m == null) ColorMap.Set(m = new ShaderMaterial { Shader = ColorMap.ShaderOf(light ? 1 : 0) }, Of(shown));
            RenderingServer.CanvasItemSetMaterial(item, m.GetRid());
        }

        public void Show(Color plus)
        {
            if (plus == shown) return;
            var map = Of(shown = plus);
            foreach (var m in materials) if (m != null) ColorMap.Set(m, map);
        }

        static ColorMap Of(Color plus) => new(new(1, 0, 0, 0), new(0, 1, 0, 0), new(0, 0, 1, 0), new(0, 0, 0, 1), new(plus.R, plus.G, plus.B, 0));
    }

    /// <summary>What the frame adds to the colours of its picture.</summary>
    static Color Plus(NativeSweep.Part look, int frame) => look.Adds is { } adds && (uint)frame < (uint)adds.Length ? adds[frame] : default;

    void ShowFrame()
    {
        main.Show(bar.Frame);
        if (!main.Seen(bar.Frame)) return;
        var (mul, plus) = (mainLook.Frames[bar.Frame].Mul, Plus(mainLook, bar.Frame));
        foreach (var (track, look, shine) in tracks)
        {
            track.Show(bar.Inner);
            if (!track.Seen(bar.Inner)) continue;
            shine.Show(Plus(look, bar.Inner) * mul + plus);
            if (look.Lights is { } lights) shine.Light(lights[bar.Inner]);
        }
    }

    protected override void Fill()
    {
        var what = bar.TakeMarks();
        if ((what & NativeStanceBar.Marks.Frame) != 0) ShowFrame();
        if ((what & NativeStanceBar.Marks.Step) != 0)
        {
            fill.Clear();
            RenderingServer.CanvasItemSetClip(fill.Id, true);       // cleared with what it drew
            DrawPicture(fill, FillOf(pics, bar.StepShown), Vector2.Zero);
        }
        if ((what & NativeStanceBar.Marks.Fill) != 0) PlaceFill();
        bar.Drawn();
    }

    void PlaceFill()
    {
        // a movie keeps a place in twentieths of a pixel
        float wide = MathF.Round((float)bar.Share * (FillEnd - FillX) * 20) / 20;
        if (wide == filled) return;
        filled = wide;
        RenderingServer.CanvasItemSetCustomRect(fill.Id, true, new Rect2(FillEnd - wide, 0, wide, FillHigh));
        RenderingServer.CanvasItemSetVisible(fill.Id, wide > 0);
    }
}
