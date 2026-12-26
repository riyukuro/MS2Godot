using Ms2.Formats.World;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What of the pet window changed since it was drawn last.</summary>
[Flags]
public enum PetChange { None = 0, Tabs = 1, Page = 2, Slots = 4, Picture = 8, All = -1 }

/// <summary>One slot of the pet window: the name the presses and drags of the slot carry, the item in it (null: empty), the seal
/// over a pet that cannot be used, and the count when it is not the item's own.</summary>
public sealed record PetCell(string Binding, ItemInfoSlot Slot = null, bool Sealed = false, int Count = 0)
{
    /// <summary>The seconds left of the item's cooldown and its whole length, 0 without one.</summary>
    public float Remain, Total;
}

/// <summary>One row of a pet's talents; <see cref="Press"/> is the callback of its button, null without one.</summary>
public sealed record PetTalent(string Icon, string Name, string About, string Press, string PressTip);

/// <summary>The first page: the pet at the player's side, or another player's.</summary>
public sealed record PetInfoLook(bool Has)
{
    public string Name = "", Level = "", ExpText = "", Options = "", Count = "", NoBag = "", RenameLabel = "";
    public int Rank;
    public double ExpPart;
    /// <summary>The exp bar is full because the pet cannot get further, with the movie's own word on it.</summary>
    public bool Top;
    public bool CanRename, HasBag;
    public PetCell Slot;
    public IReadOnlyList<PetTalent> Talents = [];
    public IReadOnlyList<PetCell> Bag = [];
    /// <summary>What the row of the slot with the pet says when no pet is out.</summary>
    public string Hint = "";
}

/// <summary>The pet window without its movie: the own pet with its talents and its bag, the fusion, the evolution, the talents'
/// remaking and the album, and the small window of another player's pet, which has the first page alone. The pages of the
/// controller fill it (<see cref="PetSystemTab.FillNative"/>); the window of the desktop and the page of the phone draw it.</summary>
public sealed partial class PetSystemView : WindowView
{
    public Action<PetChange> Moved = static _ => { };

    // ---- the pages

    public bool Own { get; private set; } = true;
    public string Title { get; private set; } = "";
    public IReadOnlyList<(string Name, string Label)> Tabs { get; private set; } = [];
    public int Tab { get; private set; }
    /// <summary>The name of the page that is shown.</summary>
    public string Page => (uint)Tab < (uint)Tabs.Count ? Tabs[Tab].Name : "";
    /// <summary>An answer of the server is awaited: nothing can be pressed but the way out.</summary>
    public bool Waits { get; private set; }

    public void SetTitle(string title, bool own) { if (Title == title && Own == own) return; (Title, Own) = (title, own); Moved(PetChange.Tabs); }
    public void SetTabs(IReadOnlyList<(string, string)> tabs) { Tabs = tabs; Moved(PetChange.All); }
    public void SetTab(string name)
    {
        for (int i = 0; i < Tabs.Count; i++) if (Tabs[i].Name == name) { if (Tab != i) { Tab = i; Moved(PetChange.All); } return; }
    }
    public void SetWaits(bool waits) { if (Waits == waits) return; Waits = waits; Moved(PetChange.Page); }

    /// <summary>A text without the colours it is written in: the field of the talents and options shows its own, the sizes stay.</summary>
    public static string OneColour(string html)
    {
        var made = new System.Text.StringBuilder(html.Length);
        var kept = new Stack<bool>();
        for (int i = 0; i < html.Length;)
        {
            int end = html[i] == '<' ? html.IndexOf('>', i) : -1;
            if (end < 0) { made.Append(html[i++]); continue; }
            string tag = html[i..(end + 1)];
            i = end + 1;
            bool keeps = true;
            if (tag.StartsWith("<font", StringComparison.OrdinalIgnoreCase)) kept.Push(keeps = !tag.Contains("color", StringComparison.OrdinalIgnoreCase));
            else if (tag.StartsWith("</font", StringComparison.OrdinalIgnoreCase)) keeps = kept.Count > 0 && kept.Pop();
            if (keeps) made.Append(tag);
        }
        return made.ToString();
    }

    public void PickTab(int tab)
    {
        if (tab == Tab || (uint)tab >= (uint)Tabs.Count) return;
        Tell("OnRemoveTab");
        Tell("OnChangeTab", Tabs[tab].Name);
    }

    // ---- the slots

    readonly Dictionary<ItemInfoSlot, PetCell> cells = new(ReferenceEqualityComparer.Instance);

    /// <summary>The item in the slot of that name, 0 for none.</summary>
    public long ItemIn(string slot)
    {
        foreach (var c in cells.Values) if (c.Binding == slot) return c.Slot.Item?.Uid ?? 0;
        return 0;
    }

    /// <summary>A slot's cell, known by its item to <see cref="Members"/>.</summary>
    PetCell Known(PetCell cell) { if (cell?.Slot is { } slot) cells[slot] = cell; return cell; }
    IReadOnlyList<PetCell> Known(IReadOnlyList<PetCell> list) { foreach (var c in list) Known(c); return list; }

    public override bool Members(ItemInfoSlot slot, List<(string Name, object Value)> into)
    {
        if (!base.Members(slot, into)) return false;
        if (!cells.TryGetValue(slot, out var cell)) return true;
        if (cell.Sealed) into.Add(("itemSeal", 1));
        if (cell.Count > 1) into.Add(("itemCount", cell.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return true;
    }

    /// <summary>The tooltip of a slot by its name.</summary>
    public Func<string, IDictionary<string, object>> SlotTip = static _ => null;

    /// <summary>A press on a slot: 0 = the second click of a double click, 1 = the right button.</summary>
    public void UseSlot(PetCell cell, int button) { if (cell?.Slot != null) Tell("notifyslotuse", cell.Binding, button); }

    // ---- the pet itself

    public PetInfoLook Info { get; private set; } = new(false);
    /// <summary>The pet that is drawn beside the page, null without one, and the grade of the frame behind it (0 = none).</summary>
    public PetPreviewAvatar Avatar { get; private set; }
    public int AvatarGrade { get; private set; }

    public void SetInfo(PetInfoLook info)
    {
        cells.Clear();
        Known(info.Slot);
        Known(info.Bag);
        Info = info;
        Moved(PetChange.Page);
    }

    public void SetAvatar(PetPreviewAvatar avatar, int grade)
    {
        if (Avatar == avatar && AvatarGrade == grade) return;
        (Avatar, AvatarGrade) = (avatar, grade);
        Moved(PetChange.Picture);
    }

    public void Rename() { if (Info.CanRename) Tell("OnChangeName"); }
    public void PressTalent(int i) { if ((uint)i < (uint)Info.Talents.Count && Info.Talents[i].Press is { } press) Tell(press); }

    // ---- turning the pet: the window's calls carry how far the mouse is from where the button went down

    double turned;
    public void TakePet() { turned = 0; Tell("onAvatarMouseDown", 1); }
    public void TurnPet(double byX) => Tell("onAvatarMouseMove", turned += byX, 0.0, 1);
    public void ZoomPet(int notches) { if (Avatar != null) Tell("onAvatarMouseWheel", notches); }
}
