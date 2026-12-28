namespace Ms2.Ui.Hud;

/// <summary>A key the sheet has to show otherwise than its picture does: its new colour, its name and the word below it.</summary>
/// <param name="Cap">The place in <see cref="KeySheet.Caps"/>.</param>
/// <param name="Name">The key table's name, for a key the sheet writes no letter on.</param>
/// <param name="Label">A string id of the sheet or a finished text; empty on a quick slot and on a free key.</param>
public readonly record struct KeyCapChange(int Cap, KeyGroup Group, string Name, string Label);

/// <summary>
/// What the key guide shows: the sheet of the device, and the keys the player has bound otherwise than the key file the
/// sheet was drawn from. With the game's own keys the list is empty and the sheet stands as it was made.
/// </summary>
public sealed class KeyboardGuideModel : WindowView
{
    public Action Changed = static () => { };
    /// <summary>The sheet is another one; pads have a higher window.</summary>
    public Action Resized = static () => { };

    readonly List<KeyCapChange> caps = [];
    readonly Dictionary<int, string> padWords = [];

    public string Sheet { get; private set; }
    public IReadOnlyList<KeyCapChange> Caps => caps;

    public KeyboardGuideModel(string sheet = KeySheet.Keyboard) => Take(sheet);

    void Take(string sheet)
    {
        Sheet = sheet;
        CentredSize = (KeySheet.Width, KeySheet.HeightOf(sheet));
    }

    /// <summary>The text for a caption of a pad sheet; null when the sheet's own stays.</summary>
    public string PadCaption(string caption) =>
        KeySheet.PadKeyOf(caption) is var key and not 0 && padWords.TryGetValue(key, out string word) ? word : null;

    public void Show(string device, KeyTable keys)
    {
        string sheet = KeySheet.Of(device);
        bool other = sheet != Sheet;
        Take(sheet);
        caps.Clear();
        padWords.Clear();
        if (keys != null && KeySheet.IsPad(sheet)) FindPadKeys(keys);
        else if (keys != null) FindCaps(keys);
        if (other) Resized();
        Changed();
    }

    void FindCaps(KeyTable keys)
    {
        bool mouse = Sheet == KeySheet.Mouse;
        string file = KeySheet.FileOf(Sheet);
        for (int i = 0; i < KeySheet.Caps.Length; i++)
        {
            var cap = KeySheet.Caps[i];
            // the sheets leave the second key of a pair dark although it does the same; only the mouse sheet colours the right Shift
            if (cap.Right && !(mouse && cap.Key == KeySheet.RightShift)) continue;
            if (cap.Key == KeySheet.Escape || keys.IsAsInFile(cap.Key, file)) continue;
            keys.TryGetBinding(cap.Key, out var b);
            var group = KeySheet.GroupOf(b.Type, b.Code);
            string label = group is KeyGroup.None or KeyGroup.Slot ? "" : KeySheet.WordOf(b.Code, mouse) ?? keys.ActionName(b.Code);
            caps.Add(new(i, group, keys.GetKeyName(cap.Key), label));
        }
    }

    void FindPadKeys(KeyTable keys)
    {
        string file = KeySheet.FileOf(Sheet);
        for (int key = KeySheet.FirstPadKey; key <= KeySheet.LastPadKey; key++)
            if (!keys.IsAsInFile(key, file))
                padWords[key] = keys.TryGetBinding(key, out var b) && b.Code != 0 ? keys.GetKeyActionLabel(key) : "";
    }
}
