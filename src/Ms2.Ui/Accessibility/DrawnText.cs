using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Accessibility;

/// <summary>
/// The width a field's text is drawn with at the player's UI text size. A script's textWidth stays the 100 % one, so what a window
/// places beside a text (an icon, an arrow) has to ask here. At 100 % it is textWidth itself.
/// </summary>
public static class DrawnText
{
    /// <summary>The UI text size in percent (the host's setting).</summary>
    public static Func<int> Percent = () => TextSizePolicy.DefaultPercent;

    public static double Width(UiHost host, object field)
    {
        if (field == null) return 0;
        double width = Rt.ToNumber(host.Get(field, "textWidth"));
        int percent = Percent();
        if (percent == TextSizePolicy.DefaultPercent || (field as AsTextField ?? host.Get(field, "textField") as AsTextField) is not { } t) return width;
        bool autoSize = t.autoSizeMode != "none", input = t.type == "input";
        int lines = t.numLines;
        float ratio = TextMeasure.HeightRatio?.Invoke(t.FontClass) is { } h and > 0 ? (float)h : 1f;
        float scale = TextSizePolicy.ComputeScale(percent, (float)t.FontSize, (float)t.Box.W, (float)t.Box.H, ratio,
            t.multiline, t.wordWrap, autoSize, input, t.name, t.Scope?.Key, lines);
        var (drawn, lineH) = t.SizeWithLetters(scale);
        if (!TextSizePolicy.ShouldAutoShrink(scale, t.multiline, t.wordWrap, autoSize, input, lines)) return drawn;
        return drawn * Shrink(scale, drawn, lineH, t.Box.W - 4, t.Box.H - 4);
    }

    /// <summary>
    /// What a one-line box (<see cref="TextSizePolicy.ShouldAutoShrink"/>) draws a line of letters enlarged by <paramref name="scale"/>
    /// at, so that it fits the room: by its width or by its height (a picture in the text makes it taller), the letters never below
    /// their 100 % size.
    /// </summary>
    public static double Shrink(float scale, double width, double height, double roomW, double roomH) =>
        Math.Clamp(AsTextField.TextAutoSizeScale("shrink", width, height, roomW, roomH, 0), 1 / scale, 1);
}
