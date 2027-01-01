using Godot;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws the client's sign for what comes from a server (<see cref="ServerMark"/>): lines and dots of our own, no picture of the game.</summary>
static class ServerMarkArt
{
    static readonly Color color = PhoneArt.Rgb(ServerMark.Color), ground = PhoneArt.Rgb(ServerMark.Ground);

    /// <summary>The dark ground with its edge.</summary>
    public static void Plate(DrawLayer l, Rect2 box, float edge)
    {
        RenderingServer.CanvasItemAddRect(l.Id, box, ground, false);
        ServerCanvas.Outline(l, box, edge, color);
    }

    /// <summary>The whole sign: the ground, and the boxes in a square in its middle.</summary>
    public static void Sign(DrawLayer l, Rect2 box, float side, float edge)
    {
        Plate(l, box, edge);
        Boxes(l, new Rect2(box.Position + ((box.Size - new Vector2(side, side)) / 2).Floor(), side, side), color);
    }

    /// <summary>The two stacked server boxes, each with its dot.</summary>
    public static void Boxes(DrawLayer l, Rect2 square, Color c)
    {
        float side = square.Size.Y, line = Math.Max(1, side * 0.08f), high = (float)ServerMark.BoxHigh * side;
        for (int i = 0; i < 2; i++)
        {
            var at = square.Position + new Vector2(0, (float)ServerMark.BoxY(i) * side);
            ServerCanvas.Outline(l, new Rect2(at, side, high), line, c);
            RenderingServer.CanvasItemAddCircle(l.Id, at + new Vector2((float)ServerMark.DotX * side, high / 2), (float)ServerMark.DotRadius * side, c, true);
        }
    }
}
