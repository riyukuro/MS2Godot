using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>Where the parts of <see cref="PhoneHouseWindow"/> stand on the screen: the owner's words where nothing else is, the open page
/// beside the stick and the buttons of the other thumb.</summary>
public static class PhoneHouseRoom
{
    /// <summary>From <paramref name="top"/> down to the experience bars, or to the safe area's end where that is higher.</summary>
    public static PhoneRect Whole(TouchLayout touch, PhoneMetrics m, int top)
    {
        int foot = touch.Height > 0f ? Math.Min(m.SafeBottom, (int)Math.Floor(touch.BarsY)) : m.SafeBottom;
        return new PhoneRect(m.SafeLeft, top, m.SafeRight - m.SafeLeft, foot - m.Gap - top);
    }

    /// <summary>The highest place of a box in the middle of a room, clear of what is taken: from the room's top down, at each height
    /// between the taken boxes left and right of the middle. No height has the width it needs: empty.</summary>
    /// <param name="least">The narrowest box that is of use, <paramref name="most"/> the widest one wanted.</param>
    public static PhoneRect Free(PhoneRect room, IReadOnlyList<PhoneRect> taken, int height, int least, int most, int gap)
    {
        int middle = room.X + room.W / 2;
        for (int y = room.Y; y + height <= room.Bottom;)
        {
            int left = room.X, right = room.Right, next = int.MaxValue;
            foreach (var t in taken)
            {
                if (t.Empty || t.Bottom + gap <= y || t.Y - gap >= y + height) continue;
                next = Math.Min(next, t.Bottom + gap);
                if (t.X + t.W / 2 < middle) left = Math.Max(left, t.Right + gap);
                else right = Math.Min(right, t.X - gap);
            }
            int w = Math.Min(most, right - left);
            if (w >= least && w > 0) return new PhoneRect(Math.Clamp(middle - w / 2, left, right - w), y, w, height);
            if (next == int.MaxValue) break;
            y = Math.Max(next, y + 1);
        }
        return default;
    }

    /// <summary>The margin inside the page.</summary>
    public static int Edge(PhoneMetrics m) => m.S(20) + m.Gap;
    /// <summary>From the page's top to its list: the frame, the row of tabs and the line under it.</summary>
    public static int HeadHeight(PhoneMetrics m) => m.S(15) + m.Button + 3 * m.Gap + m.S(4);
    /// <summary>The narrowest button with a picture and a name, 25 mm.</summary>
    public static int CellLeast(PhoneMetrics m) => (int)Math.Round(25 / PhoneMetrics.TapMm * m.Tap);
    /// <summary>Three tabs and the cross side by side, each as wide as a finger.</summary>
    public static int TabsLeast(PhoneMetrics m) => 4 * m.Tap + 4 * m.Gap + 2 * Edge(m);
    /// <summary>How many of those buttons stand side by side in a width.</summary>
    public static int Columns(PhoneMetrics m, int width) => Math.Clamp((width + m.Gap) / (CellLeast(m) + m.Gap), 1, 4);

    /// <summary>The page's room, clear of the stick's circle and of every button at the other side: beside the stick from the top to
    /// <paramref name="foot"/>, or above the stick from the screen's edge on, whichever shows more of the page's buttons at once. On a
    /// screen that is not wide neither may have the tabs' width: there it is above the stick and the buttons, over the whole width, if that shows more.</summary>
    /// <param name="foot">Where the health globe and the bars under it begin.</param>
    public static PhoneRect Page(TouchLayout touch, PhoneMetrics m, int foot)
    {
        int g = m.Gap, top = m.SafeTop + g;
        bool mirrored = touch.Mirrored;
        // counted from the stick's side, as if it were the left one
        double Near(double x) => mirrored ? m.Screen.Width - x : x;
        double edge = mirrored ? m.Screen.Width - m.SafeRight : m.SafeLeft, far = m.Screen.Width - (mirrored ? m.SafeLeft : m.Screen.Width - m.SafeRight);
        double end = far, above = Math.Min(foot - g, touch.StickY - touch.StickRadius - g);
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touch.Radius(b) is > 0f and var r)
            {
                far = Math.Min(far, Near(touch.X(b)) - r - g);
                above = Math.Min(above, touch.Y(b) - r - g);
            }
        double beside = Math.Max(edge, Near(touch.StickX) + touch.StickRadius + g);
        var (narrow, wide) = (Box(beside, foot - g), Box(edge, Math.Min(foot - g, touch.StickY - touch.StickRadius - g)));
        var (a1, a2) = (Shows(narrow), Shows(wide));
        var side = a1 > a2 || a1 == a2 && (long)narrow.W * narrow.H >= (long)wide.W * wide.H ? narrow : wide;
        if (side.W >= TabsLeast(m)) return side;
        far = end;
        var over = Box(edge, above);
        return Shows(over) > Math.Max(a1, a2) ? over : side;

        int Shows(PhoneRect r)
        {
            if (r.W < CellLeast(m) + 2 * Edge(m)) return 0;
            return Columns(m, r.W - 2 * Edge(m)) * Math.Max(0, (r.H - HeadHeight(m) - Edge(m) + g) / (m.Button + g));
        }

        PhoneRect Box(double from, double bottom)
        {
            int a = (int)Math.Ceiling(from), w = Math.Max(0, (int)Math.Floor(far) - a), h = Math.Max(0, (int)Math.Floor(bottom) - top);
            return new PhoneRect(mirrored ? m.Screen.Width - a - w : a, top, w, h);
        }
    }
}
