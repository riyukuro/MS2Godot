using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The own note of the couple's window while it is written, for every layout of it: the runtime's own field, with its editing,
/// clipboard and input method. It is on the stage only while the note is written; the letters' size follows the text size option here,
/// so that the caret stands where they do.</summary>
public sealed class WeddingNoteField(WeddingView view)
{
    public const double TextSize = 16, Leading = 3;
    const string Face = "$Font_SD_Neo_1";

    Player player;
    // filled from the view: that is not typing
    bool filling, writing;
    (double, double, double, double, int) placed;

    public AsTextField Field { get; private set; }
    public (double X, double Y, double Width, double Height) Box;
    /// <summary>The text size option, in percent.</summary>
    public int Percent { get; private set; } = 100;
    /// <summary>A layout that places the field itself, with its text's size.</summary>
    public Action<AsTextField> PlaceOwn;
    /// <summary>Something was typed.</summary>
    public Action Typed = static () => { };

    public void Make(Func<string, AsTextField> make, Player player, Action<AsObject, string, Action<AsMouseEvent>> listen)
    {
        this.player = player;
        Field = make("m_myMessage");
        Field.visible = false;
        (Field.multiline, Field.wordWrap, Field.maxChars) = (true, true, WeddingView.NoteMax);
        listen(Field, "change", _ =>
        {
            if (filling) return;
            view.Type(Field.text);
            Typed();
        });
        writing = false;
        placed = default;
        Follow();
    }

    /// <summary>The writing began or ended.</summary>
    public void Follow()
    {
        if (Field == null) return;
        if (writing != view.Writing)
        {
            writing = view.Writing;
            if (writing)
            {
                filling = true;
                Field.text = view.Words;
                filling = false;
                placed = default;
            }
            Field.visible = writing;
            if (!writing) { if (player.Stage.focus == Field) player.SetFocus(null, null); }
            else { Place(); Focus(); return; }
        }
        Place();
    }

    public void SetPercent(int percent)
    {
        if (Percent == percent) return;
        Percent = percent;
        Follow();
    }

    void Place()
    {
        if (!writing) return;
        if (PlaceOwn != null) { PlaceOwn(Field); return; }
        var now = (Box.X, Box.Y, Box.Width, Box.Height, Percent);
        if (placed == now) return;
        placed = now;
        Style(TextSize * Percent / 100, Leading, 0x525252);
        (Field.x, Field.y, Field.width, Field.height) = (Box.X, Box.Y, Box.Width, Box.Height);
    }

    public void Style(double size, double leading, uint color)
    {
        var format = (AsTextFormat)player.RT.GetClass("flash.text.TextFormat").Construct();
        (format.size, format.leading, format.align, format.color) = (size, leading, "center", color);
        Field.defaultTextFormat = format;
        Field.setTextFormat(format);
    }

    /// <summary>The distance the lines need for a pitch.</summary>
    public static double LeadingFor(double size, double pitch) => pitch - TextMeasure.LineHeight(Face, size, 0);

    /// <summary>The caret goes before the words, as in the original.</summary>
    public void Focus()
    {
        if (Field is not { visible: true } || player.Stage.focus == Field) return;
        player.SetFocus(Field, null);
        Field.setSelection(0, 0);
    }
}
