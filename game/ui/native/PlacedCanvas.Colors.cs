using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

public abstract partial class PlacedCanvas
{
    /// <summary>The picture of a <see cref="ColorField"/> at its <see cref="ColorPlaces"/>: the panel with its title, the palette's list, and
    /// the table where a colour is mixed. It draws the page of the own colours again at every tone, the rest only when something else is shown.</summary>
    protected sealed class ColorArt(PlacedCanvas canvas, ColorPlaces places)
    {
        const string Detail = "export_custom_color_detail", Skin = "export_custom_color", Table = "export_custom_palette", Radio = "export_radio", Cell = "export_renderer_color", Channel = "export_btn_color",
            Shades = "export_custom_btn_gradient", Number = "export_input_text_common", TableMark = "export_custom_palette_markTable", BarMark = "export_custom_palette_markSaturation",
            List = "m_colorList", Slots = "m_chBg", Title = "m_title", Refusal = "m_disableColor", OwnGround = "m_detailColorBg", First = "m_colorBG", Second = "m_colorBG2", Lock = "m_lock";
        static readonly Func<string, string, bool> plain = static (n, _) => n is not (First or Second or Lock), still = static (n, _) => n is null or "m_bg" or "m_line", line = static (n, _) => n == "m_line", table = static (n, _) => n is null or "m_table";
        const float TitleRim = 8;

        readonly NativeFieldView[] fields = new NativeFieldView[3];
        readonly DrawLayer[] entries = new DrawLayer[3];
        DrawLayer marks, channels;

        /// <param name="under">The colours of the channels lie in it, under the buttons.</param>
        /// <param name="inside">The marks and the numbers lie in it, over the buttons.</param>
        public void Make(DrawLayer under, DrawLayer inside)
        {
            channels = canvas.NewLayer(inside: under);
            marks = canvas.NewLayer(inside: inside);
            for (int i = 0; i < fields.Length; i++) fields[i] = canvas.NewField(entries[i] = canvas.NewLayer(inside: inside), places.Lines[i]);
        }

        static NativePicture Panel(NativePictures p, in ColorPanel panel, bool skin) => p.Part(skin ? Skin : Detail, panel.Height > 0 ? "line" : "still", panel.Height > 0 ? line : still, 0, Transform2D.Identity);
        static NativePicture Lower(NativePictures p, in ColorPanel panel, bool skin) => p.Fitted(skin ? Skin : Detail, "m_bg", 0, At(PanelWidth, panel.Height));
        const double PanelWidth = 434.95;
        static NativePicture Sheet(NativePictures p, in ColorPanel panel, bool skin) => p.Fitted(skin ? Skin : Detail, List, 0, At(panel.ListWidth, panel.ListHeight));
        static NativePicture Mixing(NativePictures p) => p.Part(Table, "still", table, 0, Transform2D.Identity);
        /// <summary>The ground of one or two channels.</summary>
        static NativePicture Under(NativePictures p, int count) => p.Fitted(Table, Slots, 0, At(52, 10 + count * ColorPlaces.PitchY));
        static NativePicture Of(NativePictures p, string symbol, string child) => p.Part(symbol, child, child switch { First => first, Second => second, _ => locked }, 0, Transform2D.Identity);
        static readonly Func<string, string, bool> first = static (n, _) => n == First, second = static (n, _) => n == Second, locked = static (n, _) => n == Lock;

        public static void Ask(NativePictures p)
        {
            Panel(p, ColorPanel.Short, false); Panel(p, ColorPanel.Long, false); Panel(p, ColorPanel.Skin, true); Under(p, 1); Under(p, 2);
            foreach (bool skin in new[] { false, true }) { Only(p, skin ? Skin : Detail, Title); Only(p, skin ? Skin : Detail, Refusal); }
            Sheet(p, ColorPanel.Short, false); Sheet(p, ColorPanel.Long, false); Sheet(p, ColorPanel.Skin, true); Lower(p, ColorPanel.Skin, true); Lower(p, ColorPanel.Long, false);
            Only(p, Detail, OwnGround); Mixing(p); Of(p, Cell, First); Of(p, Cell, Second); Of(p, Cell, Lock); Of(p, Channel, First);
            p.Get(Shades); p.Get(TableMark); p.Get(BarMark); p.Get(Number);
            Rests(p, Radio);
            Rests(p, Cell, f => p.Part(Cell, "face", plain, f, Transform2D.Identity));
            Rests(p, Channel, f => p.Part(Channel, "face", plain, f, Transform2D.Identity));
            Rests(p, Number);
        }

        public static Color Rgb(uint c) => new((c >> 16 & 0xff) / 255f, (c >> 8 & 0xff) / 255f, (c & 0xff) / 255f);

        /// <summary>What does not change with a press: the panel, and what the open page stands on.</summary>
        public void DrawGround(DrawLayer l, string title)
        {
            var (x, y) = places.At();
            var at = At(x, y);
            bool skin = !places.HasOwn;
            string symbol = skin ? Skin : Detail;
            if (places.Panel.Height > 0) DrawPicture(l, Lower(canvas.pics, places.Panel, skin), at);
            DrawPicture(l, Panel(canvas.pics, places.Panel, skin), at);
            var t = canvas.Named(Only(canvas.pics, symbol, Title), Title);
            canvas.DrawTextWithin(l, t, canvas.Words(title), at, t.Rect.Size.X - TitleRim);
            var f = places.Field;
            if (f.Refusal != null)
            {
                canvas.DrawRich(l, canvas.Named(Only(canvas.pics, symbol, Refusal), Refusal), canvas.Words(f.Refusal), at, middle: true, shrinks: true);
                return;
            }
            if (!skin && f.CanMix) DrawPicture(l, Only(canvas.pics, Detail, OwnGround), at);
            if (f.Mixing)
            {
                var table = At(places.PaletteAt.X, places.PaletteAt.Y);
                var pic = Mixing(canvas.pics);
                DrawPicture(l, pic, table);
                DrawPicture(l, Under(canvas.pics, f.HasSecond ? 2 : 1), table);
                foreach (var letter in pic.Texts) canvas.DrawText(l, letter, letter.Initial, table);
                return;
            }
            DrawPicture(l, Sheet(canvas.pics, places.Panel, skin), at + At(places.Panel.ListX, places.Panel.ListY));
        }

        /// <summary>A row of the palette.</summary>
        public void DrawRow(int row, RowView v)
        {
            for (int i = 0; i < ColorPlaces.InRow; i++)
            {
                var at = At(i * ColorPlaces.PitchX, 0);
                int n = row * ColorPlaces.InRow + i;
                if (n >= places.Field.Colors.Count) break;
                var c = places.Field.Colors[n];
                Of(canvas.pics, Cell, First).Draw(v.Under.Id, at, Rgb(c.Shown));
                if (c.Second is { } lower) Of(canvas.pics, Cell, Second).Draw(v.Under.Id, at, Rgb(lower));
                if (c.Locked) DrawPicture(v.Over, Of(canvas.pics, Cell, Lock), at);
            }
        }

        public Face? FaceOf(in Place p) => places.SpotOf(p.Part) switch
        {
            ColorSpot.Basic => new(Radio, BasicWord) { Selected = !places.Field.Mixing, Room = basicWord, Middle = true },
            ColorSpot.Own => new(Radio, OwnWord) { Selected = places.Field.Mixing, Most = OwnMost, Room = word, Middle = true },
            ColorSpot.Swatch => new(Cell) { Part = plain, Selected = p.Index == places.Field.Chosen },
            ColorSpot.Channel => new(Channel) { Part = plain, Selected = p.Index == places.Field.Channel },
            ColorSpot.Red or ColorSpot.Green or ColorSpot.Blue => new(Number, "") { Wide = NumberWide, High = NumberHigh, State = places.LineOf(p.Part) is { Focused: true } ? "focused" : "default" },
            _ => null,
        };
        static readonly Rect2 word = Box(RadioText, 0, ColorPlaces.RadioWidth - RadioText, RadioDisc);
        // a longer word may go on as far as the other choice
        static readonly Rect2 basicWord = Box(RadioText, 0, ColorPlaces.OwnX - ColorPlaces.BasicX - RadioText - 8, RadioDisc);
        const double RadioText = 25, RadioDisc = 22, NumberWide = 90, NumberHigh = 30, OwnMost = 128;
        public string BasicWord = "$s_common_custom_color_basic", OwnWord = "$s_common_custom_color_detail";

        static readonly Vector2[] bar = new Vector2[4];
        static readonly Color[] shades = new Color[4];
        /// <summary>The channels, the bar from the tone to black, the marks of the tone and of its darkness, and the numbers.</summary>
        public void Fill()
        {
            marks.Clear(); channels.Clear();
            var f = places.Field;
            if (f.Mixing)
            {
                var table = At(places.PaletteAt.X, places.PaletteAt.Y);
                var at = table + At(ColorPlaces.BarX, ColorPlaces.TableY);
                var (r, g, b) = ColorField.ToneAt(f.ToneX, f.ToneY);
                var size = At(ColorPlaces.BarWidth, ColorField.TableHeight);
                (bar[0], bar[1], bar[2], bar[3]) = (at, at + new Vector2(size.X, 0), at + size, at + new Vector2(0, size.Y));
                shades[0] = shades[1] = Rgb(r << 16 | g << 8 | b);
                shades[2] = shades[3] = Colors.Black;
                RenderingServer.CanvasItemAddPolygon(marks.Id, bar, shades);
                for (int i = 0; i < (f.HasSecond ? 2 : 1); i++)
                    Of(canvas.pics, Channel, First).Draw(channels.Id, table + At(ColorPlaces.ChannelX, ColorPlaces.ChannelY + i * ColorPlaces.PitchY), Rgb(f.Own(i)));
                DrawPicture(marks, canvas.pics.Get(Shades), at);
                DrawPicture(marks, canvas.pics.Get(BarMark), at + At(ColorPlaces.BarWidth, f.Dark));
                DrawPicture(marks, canvas.pics.Get(TableMark), table + At(ColorPlaces.TableX + f.ToneX, ColorPlaces.TableY + f.ToneY));
            }
            var style = canvas.StyleOf(canvas.Named(canvas.pics.Get(Number), TextField));
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i];
                var line = field.Field.Field;
                RenderingServer.CanvasItemSetVisible(entries[i].Id, f.Mixing);
                field.Place(style.AsInput(), new Rect2((float)line.x, (float)line.y, (float)line.width, (float)line.height), canvas.assets.LineRatios(style.FontClass).Height * style.Size);
                field.Frame(0);
            }
        }

        NativeFieldView Written => Array.Find(fields, static f => f.Field.Focused);
        public bool Moves => places.Field.Mixing && Written != null;
        public void Move(double delta) => Written?.Frame(delta);
    }
}
