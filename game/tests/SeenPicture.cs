using Godot;

namespace Ms2Godot.Tests;

/// <summary>What a viewport shows, as the eyes get it: also with its 2D in linear light (HDR), whose picture comes back linear.</summary>
static class SeenPicture
{
    /// <summary>Puts the 2D of the window in linear light, as a display in HDR does.</summary>
    public static void Linear(Node of)
    {
        of.GetWindow().UseHdr2D = true;
        HdrOutput.SetHdr2DGlobal(true);
    }

    /// <summary>The picture in 8 bits, RGB.</summary>
    public static Image Of(Viewport view)
    {
        var all = view.GetTexture().GetImage();
        if (!view.UseHdr2D)
        {
            all.Convert(Image.Format.Rgb8);
            return all;
        }
        all.Convert(Image.Format.Rgbaf);
        var from = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(all.GetData());
        var to = new byte[from.Length / 4 * 3];
        for (int i = 0, o = 0; i < from.Length; i += 4)
            for (int c = 0; c < 3; c++)
            {
                float v = System.Math.Clamp(from[i + c], 0, 1);
                to[o++] = (byte)(255 * (v <= .0031308f ? v * 12.92f : 1.055f * System.MathF.Pow(v, 1 / 2.4f) - .055f) + .5f);
            }
        var shown = Image.CreateFromData(all.GetWidth(), all.GetHeight(), false, Image.Format.Rgb8, to);
        all.Dispose();
        return shown;
    }
}
