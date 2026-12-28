using Ms2.Avm2.Flash;

namespace Ms2.Ui.Phone;

/// <summary>
/// Port extension, not in the client: where the action key's caption stands on a phone, in pixels. It keeps to its target like the
/// client's, large enough to read, inside the safe area, and moves the shortest way off what a finger uses there.
/// </summary>
/// <param name="Scale">The pixels of a unit of the caption.</param>
/// <param name="X">Its left edge, <paramref name="Y"/> its upper one.</param>
public readonly record struct ActionCaptionPlace(float Scale, float X, float Y)
{
    /// <summary>The pixels of a unit on a screen of the reference height: the letters (15) are then as large as the chat line's.</summary>
    const double UnitAtReference = 2.3;

    /// <param name="x">The pixel the client's caption would start at, and <paramref name="y"/>.</param>
    /// <param name="w">The panel's size in units, and <paramref name="h"/>.</param>
    /// <param name="others">What it keeps off, in pixels; an empty box is not there.</param>
    public static ActionCaptionPlace Of(PhoneScreen screen, float pcScale, double x, double y, double w, double h, ReadOnlySpan<RectD> others)
    {
        double k = PhoneMetrics.ScaleFor(screen, 0), gap = 16 * k;
        double left = screen.Left + gap, right = screen.Width - screen.Right - gap, top = screen.Top + gap, foot = screen.Height - screen.Bottom - gap;
        double scale = Math.Min(Math.Max(pcScale, UnitAtReference * k), (right - left) / w);
        (w, h) = (w * scale, h * scale);
        x = Math.Clamp(x, left, Math.Max(left, right - w));
        y = Math.Clamp(y, top, Math.Max(top, foot - h));

        // the nearest free place has an edge of its own place or lies against one of the boxes, in both directions
        double bestX = x, bestY = y, least = double.MaxValue;
        for (int i = -1; i < others.Length * 2; i++)
        {
            double toX = i < 0 ? x : (i & 1) == 0 ? others[i >> 1].X - gap - w : others[i >> 1].X + others[i >> 1].W + gap;
            if (toX < left - .5 || toX > right - w + .5) continue;
            for (int j = -1; j < others.Length * 2; j++)
            {
                double toY = j < 0 ? y : (j & 1) == 0 ? others[j >> 1].Y - gap - h : others[j >> 1].Y + others[j >> 1].H + gap;
                double far = (toX - x) * (toX - x) + (toY - y) * (toY - y);
                if (toY < top - .5 || toY > foot - h + .5 || far >= least || !Free(toX, toY, others)) continue;
                (bestX, bestY, least) = (toX, toY, far);
            }
        }
        return new((float)scale, (float)Math.Round(bestX), (float)Math.Round(bestY));

        bool Free(double atX, double atY, ReadOnlySpan<RectD> boxes)
        {
            foreach (var b in boxes)
                if (b.W > 0 && atX < b.X + b.W && b.X < atX + w && atY < b.Y + b.H && b.Y < atY + h) return false;
            return true;
        }
    }
}
