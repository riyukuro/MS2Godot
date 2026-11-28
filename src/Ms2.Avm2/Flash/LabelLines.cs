using System;

namespace Ms2.Ui;

/// <summary>
/// Where a text field's label puts its lines, in label pixels (Godot-free so it can be tested; TextNode's layout and its line
/// spacing use it). The client starts each line IRound(lineHeight + leading) twips below the one before
/// (ParagraphFormatter::FinalizeLine, sfr_render_03b.cpp:1743), whole twips of the field; the label is the field scaled by the UI
/// scale, so that advance is a fractional number of label pixels at a scale that is not a whole multiple (1.5 at 1920x1080).
/// </summary>
public static class LabelLines
{
    /// <summary>The label's line spacing that makes its line box (<paramref name="fontHeight"/>) plus it the client's line advance
    /// (<paramref name="advance"/> field units) at <paramref name="labelScale"/> field units per label pixel.</summary>
    public static float Spacing(double advance, double labelScale, float fontHeight) => (float)(advance / labelScale - fontHeight);

    /// <summary>
    /// A line's pitch: its box (its ascent plus descent, at least the font height) plus the spacing. <paramref name="exact"/>:
    /// the exact spacing, as LineFace draws the lines; otherwise as a Godot label places the lines it draws itself
    /// (Label::get_layout_data: the font height and the line spacing truncated to whole pixels), each line lower than the
    /// client's by the fraction.
    /// </summary>
    public static double Pitch(double ascent, double descent, float fontHeight, float spacing, bool exact) =>
        Math.Max(ascent + descent, Whole(fontHeight, exact)) + Whole(spacing, exact);

    /// <summary><paramref name="v"/> as the label takes it: itself when exact, truncated to a whole pixel otherwise.</summary>
    public static float Whole(float v, bool exact) => exact ? v : (int)v;
}
