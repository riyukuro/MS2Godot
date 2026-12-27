using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>A text field on no stage that only measures: how wide a text is in the letters it is drawn in.</summary>
sealed class TextRuler
{
    readonly AsTextField field;
    readonly AsTextFormat format;
    double size;

    public TextRuler(UiHost host, RectD box, double size, double leading)
    {
        field = (AsTextField)host.RT.GetClass("flash.text.TextField").Construct();
        field.Box = box;
        format = (AsTextFormat)host.RT.GetClass("flash.text.TextFormat").Construct();
        (format.font, format.size, format.leading) = ("$Font_SD_Neo_1", Rt.Num(this.size = size), Rt.Num(leading));
        field.Format = format;
    }

    public double Size => size;

    /// <summary>The size of the letters; true when it is another one than before.</summary>
    public bool Letters(double to)
    {
        if (to == size) return false;
        format.size = Rt.Num(size = to);
        field.Format = format;
        return true;
    }

    public double WidthOf(string html)
    {
        field.htmlText = html;
        return Rt.ToNumber(field.textWidth);
    }

    /// <summary>The same for a text without marks: what looks like one is written as it stands.</summary>
    public double WidthOfPlain(string text)
    {
        field.text = text;
        return Rt.ToNumber(field.textWidth);
    }
}
