using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>Texts that change many times in a fight. They are drawn sign by sign, each from a string there is one of: a change
/// makes nothing.</summary>
public abstract partial class NativeWindowCanvas
{
    static readonly string[] signs = MakeSigns();

    static string[] MakeSigns()
    {
        var all = new string[128];
        for (int i = 0; i < all.Length; i++) all[i] = ((char)i).ToString();
        return all;
    }

    /// <summary>Draws a line of plain letters and digits in its field, where the movie's stands, on a layer of its own, which it clears and places. A line
    /// too wide for the field is made smaller. <paramref name="after"/>: what is kept free at the field's left.
    /// <paramref name="scale"/>: the whole drawing's, under a layer that is enlarged.</summary>
    protected void DrawLive(DrawLayer own, PictureText t, ReadOnlySpan<char> line, Vector2 at = default, float after = 0, float scale = 1)
    {
        own.Clear();
        if (line.IsEmpty) return;
        var style = StyleOf(t);
        float wide = 0;
        foreach (char c in line) wide += text.Width(style, signs[c & 127], t.Scale.Y);
        var room = TextPainter.TextRect(t.Rect, t.Scale);
        room = new Rect2(room.Position + new Vector2(after, 0), room.Size - new Vector2(after, 0));
        float size = wide > room.Size.X ? room.Size.X / wide : 1, middle = room.GetCenter().Y;
        float x = style.Align switch
        {
            HorizontalAlignment.Right => room.End.X - wide * size,
            HorizontalAlignment.Center => room.GetCenter().X - wide * size / 2,
            _ => room.Position.X,
        };
        RenderingServer.CanvasItemSetTransform(own.Id, new Transform2D(new Vector2(size * scale, 0), new Vector2(0, size * scale), at + scale * new Vector2(x, middle * (1 - size))));
        float pen = 0, gutter = 2 * t.Scale.X;
        foreach (char c in line)
        {
            string sign = signs[c & 127];
            float w = text.Width(style, sign, t.Scale.Y);
            text.Draw(own.Id, style, sign, new Rect2(pen - gutter, t.Rect.Position.Y, w + 2 * gutter + .01f, t.Rect.Size.Y), new Vector2(0, t.Start.Y), t.Scale, style.Color, own.Pages);
            pen += w;
        }
    }
}
