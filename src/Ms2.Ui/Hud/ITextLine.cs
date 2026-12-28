namespace Ms2.Ui.Hud;

/// <summary>A line somebody writes in, whoever draws it: <see cref="NativeTextField"/> with a mouse, <see cref="Phone.PhoneTextLine"/> on a
/// phone.</summary>
public interface ITextLine
{
    string Text { get; }
    bool Focused { get; }
    /// <summary>Its signs are stars and cannot be copied.</summary>
    bool Secret { get; set; }
    /// <summary>Replaces the text from outside of the keys, the caret at its end.</summary>
    void SetText(string text);
    /// <summary>All of its text is chosen, so that what is typed next takes its place.</summary>
    void SelectAll();
    /// <summary>Takes back the letters typed last that found no room: those before the caret for which <paramref name="fits"/>, asked with
    /// the text without them, says no.</summary>
    void TakeBack(Func<string, bool> fits);
    void Focus(bool on);
    event Action Changed;
    /// <summary>The line got the keyboard focus (true) or lost it.</summary>
    event Action<bool> FocusChanged;
}
