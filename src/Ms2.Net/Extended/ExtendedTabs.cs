namespace Ms2.Net.Extended;

/// <summary>
/// The two bag tabs only the extended dialect has, after the stock ones: instruments (wire 17) and music scores (wire 18). The book keeps
/// them as the tabs 16 and 17, which stay empty on every other server.
/// </summary>
public static class ExtendedTabs
{
    /// <summary>The book's numbers: right after the GMS2 survival tab.</summary>
    public const int Instrument = 16, Score = 17;
    public const int Count = 2;
    const int WireInstrument = 17, WireScore = 18;

    /// <summary>The tabs in the order they stand, right after the life tab.</summary>
    public static readonly IReadOnlyList<int> All = [Instrument, Score];

    /// <summary>The constants.xml keys of their slot counts, which that server's client reads as the stock tabs' (48 and 48 without the row).</summary>
    public static readonly string[] SlotKeys = ["bagSlotTabInstrumentCount", "bagSlotTabScoreCount"];

    public static bool Is(int tab) => tab is Instrument or Score;

    /// <summary>The book's tab of a wire tab, -1 for any other number.</summary>
    public static int FromWire(int wire) => wire switch { WireInstrument => Instrument, WireScore => Score, _ => -1 };

    public static int ToWire(int tab) => tab == Instrument ? WireInstrument : WireScore;

    /// <summary>
    /// The wire tab an item is filed in: its client hooks the stock rule's result (the hook @0x180017e90 of its client DLL) and, unless the
    /// stock tab is survival (14) or piece (16), refiles by the file's type: 6 -> misc 7; 10 with subtype 20 and property@category
    /// "instrument" -> instrument 17; 12 (music scores) -> score 18; 16 with category "fish" -> 4, the life tab its strings name the
    /// fishing tab. Every other item keeps the stock tab. The category compares are exact (a length check, then a byte compare).
    /// </summary>
    public static int Refile(int stockTab, int type, int subtype, string category)
    {
        if (stockTab is 14 or 16) return stockTab;
        return type switch
        {
            6 => 7,
            10 when subtype == 20 && category == "instrument" => WireInstrument,
            12 => WireScore,
            16 when category == "fish" => 4,
            _ => stockTab,
        };
    }
}
