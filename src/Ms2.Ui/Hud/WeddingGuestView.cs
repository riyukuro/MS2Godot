using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>One guest that may be picked: who it is, and the name, line and picture that show.</summary>
public readonly record struct WeddingGuestRow(WeddingGuest Guest, string Shown, string Extra, string Picture);

/// <summary>What the guest list of the wedding invitation shows, on the desktop and on the phone: the open page with its people, who of them
/// is picked, and the name being looked for.</summary>
public sealed class WeddingGuestView : WindowView
{
    public const string Title = "$s_wedding_guest_title", AddLabel = "$s_wedding_guest_add", SelectAll = "$s_wedding_guest_tab_select_all",
        StrangerHead = "$s_wedding_guest_tab_stranger", FindLabel = "$s_wedding_guest_tab_stranger_find";
    public const int Friend = 0, Guild = 1, Stranger = 2, Tabs = 3;
    /// <summary>The longest name that can be written.</summary>
    public const int NameChars = 15;

    /// <summary>The words on the tabs.</summary>
    public string[] Labels = ["", "", ""];
    public Action Moved = static () => { };
    public Action<int> TabPicked = static _ => { };
    /// <summary>A guest of the open page is picked, or dropped again.</summary>
    public Action<int> RowPicked = static _ => { };
    public Action AllPicked = static () => { }, AddAsked = static () => { };
    public Action<string> FindAsked = static _ => { };
    /// <summary>By the character's name.</summary>
    public Func<string, bool> IsPicked = static _ => false;
    /// <summary>The tick of the whole page.</summary>
    public Func<bool> AllOn = static () => false;
    /// <summary>A name is being looked for.</summary>
    public Func<bool> Waits = static () => false;

    public int Tab { get; private set; }
    /// <summary>Counts the pages opened: the list of a new one starts at its top.</summary>
    public int Turn { get; private set; }
    public List<WeddingGuestRow> Rows { get; } = [];
    public string Counter { get; private set; } = "";
    /// <summary>The row that must be in view, or -1; the window takes it once.</summary>
    public int Row { get; private set; } = -1;

    /// <summary>The field for the name, while the window is open.</summary>
    public ITextLine Line { get; private set; }
    public void TakeLine(ITextLine line) => Line = line;

    /// <summary>The people of a page. The list goes to its top when the page is <paramref name="fresh"/>.</summary>
    public void Fill(int tab, List<WeddingGuestRow> rows, bool fresh)
    {
        if (fresh)
        {
            Turn++;
            Line?.Focus(false);
            Line?.SetText("");      // each page begins anew
        }
        Tab = tab;
        Rows.Clear();
        Rows.AddRange(rows);
        Row = -1;
        Moved();
    }

    public void Append(WeddingGuestRow row)
    {
        Rows.Add(row);
        ShowRow(Rows.Count - 1);
    }

    public void ShowRow(int row)
    {
        Row = row;
        Moved();
    }

    public int TakeRow()
    {
        int row = Row;
        Row = -1;
        return row;
    }

    public void Count(string text)
    {
        if (Counter == text) return;
        Counter = text;
        Moved();
    }

    public void PickTab(int tab)
    {
        if ((uint)tab < Tabs && tab != Tab) TabPicked(tab);
    }

    public void PickRow(int row)
    {
        if ((uint)row < (uint)Rows.Count) RowPicked(row);
    }

    public void Find()
    {
        if (Waits()) return;
        Line?.Focus(false);
        FindAsked(Line?.Text ?? "");
    }
}
