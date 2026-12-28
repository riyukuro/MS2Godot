using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

public abstract partial class PlacedCanvas
{
    /// <summary>The sliders and the places of <see cref="CustomRows"/> as the pages of the looks have them. The canvas makes its layers
    /// where they belong among its own: the tracks under the buttons, the places' pictures over them.</summary>
    protected sealed class CustomArt(PlacedCanvas canvas, CustomRows rows, string placeTile)
    {
        const string Label = "export_custom_label_slidertxt", Gauge = "export_slider_gauge", Track = "track", Fill = "m_statusBar", Knob = "export_btn_spread";
        static readonly Vector2 trackAt = new(16, 22), iconAt = new(3, 3), trackSize = new((float)CustomRows.TrackWidth, 8.6f);
        /// <summary>The word on the free place against its text field, measured on the movie: 13 for 14.</summary>
        const float FreeSize = 13f / 14, IconSize = 48;

        readonly List<DrawLayer> places = [];
        DrawLayer gauges, placeRoot;

        public void MakeTracks(DrawLayer inside = null) => gauges = canvas.NewLayer(inside: inside);
        public void MakeIcons(DrawLayer inside = null) => placeRoot = canvas.NewLayer(inside: inside);

        static NativePicture NoPlace(NativePictures p, string tile) => p.Get(tile, p.State(tile, "disabled").End);

        public static void Ask(NativePictures p, string placeTile)
        {
            NoPlace(p, placeTile); p.Get(Label);
            p.Fitted(Gauge, Track, 0, trackSize);
            Rests(p, placeTile); Rests(p, Knob);
        }

        /// <summary>The words and the free place.</summary>
        public void Draw(DrawLayer into)
        {
            var c = rows.Custom;
            int shown = c?.Positions.Count ?? 0;
            while (places.Count < shown) places.Add(canvas.NewLayer(inside: placeRoot));
            for (int i = 0; i < places.Count; i++)
            {
                var (x, y) = i < shown ? rows.PositionAt(i) : default;
                canvas.DrawIcon(places[i], i < shown ? Box(x + iconAt.X, y + iconAt.Y, IconSize, IconSize) : default, i < shown ? c.Positions[i] : null);
            }
            if (c == null) return;
            var label = canvas.Named(canvas.pics.Get(Label), TextField);
            for (int i = 0; i < c.Sliders; i++) canvas.DrawText(into, label, canvas.assets.Str(c.LabelOf(i)), At(rows.SliderAt(i).X, rows.SliderAt(i).Y));
            if (shown == 0) return;
            canvas.DrawText(into, label, canvas.assets.Str(c.PositionWord), At(rows.PlacesAt.X, rows.PlacesAt.Y));
            var (freeX, freeY) = rows.PositionAt(shown);
            var free = NoPlace(canvas.pics, placeTile);
            DrawPicture(into, free, At(freeX, freeY));
            var word = canvas.Named(free, TextField).Inside;
            canvas.DrawRich(into, word with { Scale = word.Scale * FreeSize }, canvas.assets.Str("$s_common_custom_btn_custom"), At(freeX, freeY), middle: true, shrinks: true);
        }

        /// <summary>The filled part of every slider's track.</summary>
        public void Fills()
        {
            gauges.Clear();
            for (int i = 0; i < rows.Sliders; i++)
            {
                var at = At(rows.SliderAt(i).X, rows.SliderAt(i).Y) + trackAt;
                DrawPicture(gauges, canvas.pics.Fitted(Gauge, Track, 0, trackSize), at + At(1.8, 5.7));
                DrawPicture(gauges, canvas.pics.Fitted(Gauge, Fill, 0, At(6.8 + CustomRows.SliderRange * rows.Custom.ShareOf(i), 6)), at + At(3, 7));
            }
        }

        public Face Slider(in Place p)
        {
            // the place reaches past the track, so that the knob is easy to take at both ends
            var (x, y) = rows.KnobAt(p.Index);
            return new(Knob) { Off = At(x - p.X, y - p.Y) };
        }
        public Face Position(in Place p) => new(placeTile) { Selected = p.Index == rows.Custom?.Picked };
    }
}
