using Ms2.Avm2.Flash;

namespace Ms2.Ui;

/// <summary>
/// What a text field's view draws from. A field whose htmlText was set to a string-table key ("$s_...", the CLIK tooltips'
/// tooltipData id that TooltipManager.createTooltipData hands to TooltipLabel.fillData as htmlText) holds the key as its last
/// set html, but its document is the translator's answer: FontTranslator::Translate (@0x1422f9d10, fontconfig.cpp:315-324)
/// gives the table's value through TranslateInfo::SetResultHtml, so the value is parsed as HTML (its FONT colours and sizes,
/// its line breaks). The view parses that same value, as the field did and as it does for a key set through text (whose
/// last set html is the value), not the key and not the bare text. The value, not the field's GetHtml: a single-line field
/// (TooltipLabel's m_textField until resize turns multiline on) keeps the value's raw line breaks, and GetHtml's paragraphs
/// would not break there.
/// </summary>
public static class FieldTextSource
{
    /// <summary>The html the view draws <paramref name="tf"/> from, or null when it draws the plain text.</summary>
    public static string Html(AsTextField tf)
    {
        var h = tf.RenderHtml;
        if (h is { Length: > 1 } && h[0] == '$')
            return tf.IsHtml && tf.Class?.Runtime?.Player?.Translate is { } tr && tr(h) is { } v && v != h ? v : null;
        return h;
    }
}
