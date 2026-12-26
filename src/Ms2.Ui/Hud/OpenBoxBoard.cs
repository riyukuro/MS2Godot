using System.Globalization;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>The boxes that open before the player's eyes.</summary>
public enum OpenBoxKind
{
    /// <summary>The capsule machine (uiitemgachaboxdialog).</summary>
    Capsule,
    /// <summary>uiitemlulluboxdialog.</summary>
    Lullu,
    /// <summary>uiitempetboxdialog.</summary>
    Pet,
}

/// <summary>An item that came out of a box: its slot, its name with how many there are, and whether it is one of the rare ones.</summary>
public readonly record struct OpenBoxItem(string Slot, string Name, bool Special);

/// <summary>A pet that came out, as its card says it: its picture is that of the controller's card <paramref name="Avatar"/>, -1 for no pet.</summary>
public readonly record struct OpenBoxCard(string Name, string Frame, int Avatar);

/// <summary>What a window that opens such a box shows, for every layout.</summary>
public sealed record OpenBoxBoard
{
    public OpenBoxKind Kind { get; init; }
    public string Title { get; init; } = "";
    /// <summary>Until when the capsules are sold; empty for no end.</summary>
    public string Until { get; init; } = "";
    /// <summary>What stands over the items that can come out.</summary>
    public string Heading { get; init; } = "";
    public string Explains { get; init; } = "";
    /// <summary>Which of the capsule machine's looks (1 to 4), and the picture of the Lullu box.</summary>
    public int Look { get; init; } = 1;
    public string Theme { get; init; } = "default";
    /// <summary>The slots of what can come out: in a capsule machine <see cref="CapsuleBag"/> of them in each of its three rows.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];
    public const int CapsuleBag = 14;
    /// <summary>Each of them once, the rarest of a machine first: its rows hold them more than once.</summary>
    public IReadOnlyList<string> Listed { get => listed ?? Items; init => listed = value; }
    readonly IReadOnlyList<string> listed;
    /// <summary>The bar beside the items is there even when all of them show.</summary>
    public bool Bar { get; init; }
    public IReadOnlyList<OpenBoxItem> Result { get; init; } = [];
    /// <summary>A rare item came out: the box has its fireworks.</summary>
    public bool Fireworks { get; init; }
    public IReadOnlyList<OpenBoxCard> Cards { get; init; } = [];
    /// <summary>The boxes: the opening is skipped, and missing boxes are paid for (null where that is not offered).</summary>
    public bool Skip { get; init; }
    public bool? Pays { get; init; }
    public bool Coins { get; init; }
    public bool Break { get; init; }
    public bool Styles { get; init; }
    public bool Guide { get; init; }

    public const int MostResults = 10;

    /// <summary>Makes the slots of what came out, up to ten, with the names the movie's slots have.</summary>
    internal static List<OpenBoxItem> Bind(UiModel model, string prefix, IReadOnlyList<ItemScriptBoxItem> result, Func<ItemScriptBoxItem, bool> special,
        int iconType, int flags, List<string> binds, int gachaId = 0)
    {
        var made = new List<OpenBoxItem>();
        for (int i = 0; i < result.Count && i < MostResults; i++)
        {
            var e = result[i];
            if (Item.Create(model.Tables.Items, e.ItemId, e.Rank) is not { } item) continue;
            item.SetCountClamped(e.Count);
            if (gachaId != 0) item.MadeGachaId = gachaId;
            string key = prefix + (i + 1).ToString(CultureInfo.InvariantCulture);
            model.ItemSlots[key] = new ItemInfoSlot(key, item, i, iconType, flags);
            binds.Add(key);
            made.Add(new(key, ClientFormat.Format("{0} X {1}", new ItemTooltip(model, 0).Name(item), item.Count), special(e)));
        }
        return made;
    }
}

/// <summary>What a window of such a box asks of its dialog.</summary>
public interface IOpenBox
{
    string Movie { get; }
    OpenBoxKind Kind { get; }
    OpenBoxFilm Film { get; }
    IRewardWindow<OpenBoxBoard> Native { get; set; }
    /// <summary>One press opens one box, or ten.</summary>
    void Open(bool ten);
    void SetSkip(bool on);
    void SetPays(bool on);
    /// <summary>What the machine's or the box's other buttons open.</summary>
    void Link(OpenBoxLink link);
    void CloseCards();
    /// <summary>
    /// The server's word on a used box (CSceneStateGame::OnItemBox @0x141739e40, scenestategame.cpp:8407). The client tells it to the
    /// window of many boxes only; for these a refusal has no other answer, so the drawn window takes it and can be pressed again.
    /// </summary>
    void OnItemBox(ItemBoxResult n);
    /// <summary>What a press on the button asks for, in words; null for nothing.</summary>
    string ButtonTip(bool ten);
}

public enum OpenBoxLink { Coins, Break, Styles, Guide }
