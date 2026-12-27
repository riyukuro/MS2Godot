using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>
/// The picture of a window as a grid of squares, each with its mean colour: fine enough to say which tab, row or button looks
/// different, coarse enough that two ways of drawing the same letters are the same.
/// </summary>
public sealed class WindowLook
{
    /// <summary>The side of a square in the window's units.</summary>
    public const double Square = 10;
    public int Columns { get; private init; }
    public int Rows { get; private init; }
    float[] mean;       // three for a square

    /// <summary>Reads the window's picture: <paramref name="at"/> gives the place on the screen of a point of the window.</summary>
    public static WindowLook Read(Image screen, Rect2 area, Func<double, double, Vector2> at)
    {
        if (screen.GetFormat() != Image.Format.Rgba8) screen.Convert(Image.Format.Rgba8);
        int w = screen.GetWidth(), h = screen.GetHeight();
        var data = screen.GetData();
        var look = new WindowLook { Columns = (int)Math.Ceiling(area.Size.X / Square), Rows = (int)Math.Ceiling(area.Size.Y / Square) };
        look.mean = new float[look.Columns * look.Rows * 3];
        for (int r = 0; r < look.Rows; r++)
            for (int c = 0; c < look.Columns; c++)
            {
                Vector2 a = at(area.Position.X + c * Square, area.Position.Y + r * Square), b = at(area.Position.X + (c + 1) * Square, area.Position.Y + (r + 1) * Square);
                int x0 = Math.Clamp(Mathf.RoundToInt(a.X), 0, w), x1 = Math.Clamp(Mathf.RoundToInt(b.X), 0, w);
                int y0 = Math.Clamp(Mathf.RoundToInt(a.Y), 0, h), y1 = Math.Clamp(Mathf.RoundToInt(b.Y), 0, h);
                long red = 0, green = 0, blue = 0;
                for (int y = y0; y < y1; y++)
                    for (int i = (y * w + x0) * 4, end = (y * w + x1) * 4; i < end; i += 4) { red += data[i]; green += data[i + 1]; blue += data[i + 2]; }
                float n = Math.Max(1, (x1 - x0) * (y1 - y0));
                int at0 = (r * look.Columns + c) * 3;
                (look.mean[at0], look.mean[at0 + 1], look.mean[at0 + 2]) = (red / n, green / n, blue / n);
            }
        return look;
    }

    /// <summary>How far a square is from the same one of another picture, 0-255.</summary>
    public float Off(WindowLook other, int square)
    {
        float most = 0;
        for (int i = square * 3; i < square * 3 + 3; i++) most = Math.Max(most, Math.Abs(mean[i] - other.mean[i]));
        return most;
    }

    public int Count => Columns * Rows;
    public bool Fits(WindowLook other) => other != null && other.Columns == Columns && other.Rows == Rows;

    /// <summary>The middle of a square in the window's units.</summary>
    public Vector2 Middle(Rect2 area, int square) =>
        area.Position + new Vector2((float)((square % Columns + 0.5) * Square), (float)((square / Columns + 0.5) * Square));
}

/// <summary>A named part of a window, for the words of a difference.</summary>
/// <param name="Kind">What parts of its sort are called ("slot"): the wanted differences name them so.</param>
/// <param name="Runs">It moves by itself (a light, a clock): its picture is not looked at.</param>
/// <param name="Lit">A slow light goes along it without an end: its picture is compared, when it stands still is not asked.</param>
/// <param name="Through">What lies behind it shines through: where that moves by itself, its picture is not compared.</param>
public sealed record WindowPart(string Kind, int Index, Rect2 Box, bool Runs = false, bool Lit = false, bool Through = false)
{
    public string Name => Index < 0 ? Kind : $"{Kind} {Index}";
}
