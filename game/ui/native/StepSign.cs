using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The signs of undo and redo, which the client has no pictures of: an arrow that turns back, and the same one the other way round.
/// They stand on the blank key of the scroll bars and on the phone's buttons, from the one shape here.</summary>
static class StepSign
{
    public const string Undo = PhoneFurnitureWindow.UndoPicture, Redo = PhoneFurnitureWindow.RedoPicture;

    /// <summary>The sign's side on a key, and the picture's pixels for one of the window.</summary>
    const int Side = 14, Detail = 2;
    // the shades of the signs that are drawn on the same key
    static readonly Color rest = new(47 / 255f, 47 / 255f, 47 / 255f), off = new(0, 0, 0, 0.35f);
    static ImageTexture undo, redo;

    /// <summary>In the middle of its key; a pixel lower while it is held, as the other signs are.</summary>
    public static void Draw(DrawLayer l, string sign, Rect2 key, string state)
    {
        var art = sign == Redo ? redo ??= Paint(Redo) : undo ??= Paint(Undo);
        var at = key.Position + new Vector2(MathF.Floor((key.Size.X - Side) / 2), MathF.Floor((key.Size.Y - Side) / 2) + (state == "down" ? 1 : 0));
        art.DrawRectRegion(l.Id, new Rect2(at, new Vector2(Side, Side)), new Rect2(0, 0, Side * Detail, Side * Detail), state == "disabled" ? off : state == "up" ? rest : Colors.Black);
        l.Pages.Add(art);
    }

    static ImageTexture Paint(string sign)
    {
        const int side = Side * Detail;
        var shape = Shape(sign, side);
        var pixels = new byte[side * side * 4];
        for (int i = 0; i < shape.D.Length; i++)
        {
            pixels.AsSpan(4 * i, 3).Fill(255);
            pixels[4 * i + 3] = shape.D[i];
        }
        using var image = Image.CreateFromData(side, side, false, Image.Format.Rgba8, pixels);
        return ImageTexture.CreateFromImage(image);
    }

    public static PhoneArt.Cover Shape(string sign, int side)
    {
        var d = new byte[side * side];
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                double seen = 0.5 - side * Away((sign == Redo ? side - x - 0.5 : x + 0.5) / side, (y + 0.5) / side);
                d[y * side + x] = (byte)Math.Clamp(255 * seen, 0, 255);
            }
        return new PhoneArt.Cover(side, side, d);
    }

    /// <summary>How far a point is from the edge of the arrow in a square of side 1, less than 0 inside: a head at the left, a line to the
    /// right, half a ring down and a short line back.</summary>
    static double Away(double x, double y)
    {
        const double line = 0.085, top = 0.33, bend = 0.6, radius = 0.27, low = top + 2 * radius, tip = 0.02, neck = 0.38, wide = 0.3;
        // the head: under both its slopes and left of its back
        double slope = wide / (neck - tip), steep = Math.Sqrt(1 + slope * slope);
        double head = Math.Max((Math.Abs(y - top) - (x - tip) * slope) / steep, x - neck);
        double ring = x < bend ? double.MaxValue : Math.Abs(Math.Sqrt((x - bend) * (x - bend) + (y - top - radius) * (y - top - radius)) - radius) - line;
        return Math.Min(Math.Min(head, ring), Math.Min(Bar(neck - 0.05, top), Bar(0.26, low)));

        double Bar(double from, double middle) => Math.Max(Math.Abs(y - middle) - line, Math.Max(from - x, x - bend));
    }
}
