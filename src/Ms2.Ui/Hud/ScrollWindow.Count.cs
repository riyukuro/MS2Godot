using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>The field a scroll's window has for how many are made. What is typed counts at once, no more than can be made; a field left
/// empty goes back to the number that counts.</summary>
public sealed partial class ScrollWindow
{
    /// <summary>Where the number stands in the field: how far in and down, and the room it has.</summary>
    public const double NumberX = 16, NumberY = 7, NumberWidth = 178, NumberHeight = 22;

    /// <summary>The field the count is typed in, null in a window without one.</summary>
    public NativeTextField CountText { get; private set; }
    /// <summary>What is being composed in the field becomes text.</summary>
    public Action<NativeTextField> FinishTyping;
    public Func<bool> ShiftDown = static () => false;

    double InCount(double x) => x - Plan.CountField.X - NumberX - 2;

    public void TakeField(NativeTextField field)
    {
        CountText = field;
        field.Align = 1;
        field.Field.KeyboardDigits = true;
        field.Changed += Typed;
        field.FocusChanged += on =>
        {
            Mark(ScrollDirty.Count);
            if (!on) WriteCount();
        };
        WriteCount();
    }

    /// <summary>The field says what counts, but nothing is put into it while it is empty and being typed in.</summary>
    void WriteCount()
    {
        if (CountText is not { } field || Board.Count is not { } count || field.Focused && field.Text.Length == 0) return;
        string text = count.Value.ToString(CultureInfo.InvariantCulture);
        if (field.Text != text) field.SetText(text);
    }

    void Typed()
    {
        Mark(ScrollDirty.Count);
        string typed = CountText.Text;
        // more signs than the largest number has are just too many
        if (typed.Length > 0) SetCount(long.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : long.MaxValue);
        WriteCount();
    }

    /// <summary>The field gives the keys back; false when it did not have them.</summary>
    public bool EndTyping()
    {
        if (CountText is not { Focused: true } field) return false;
        FinishTyping?.Invoke(field);
        field.Release();
        field.Focus(false);
        return true;
    }

    /// <summary>The field gets the keys, with its whole number chosen.</summary>
    internal void TypeCount()
    {
        if (CountText == null || !CanCount) return;
        CountText.Focus(true);
        CountText.Select(0, CountText.Text.Length);
    }
}
