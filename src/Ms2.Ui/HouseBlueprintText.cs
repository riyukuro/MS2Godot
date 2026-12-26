using System.Text;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>
/// The texts of the house layout file feature (our feature, <see cref="HouseBlueprint"/>): the message box after a save or
/// a load, and the chat lines that list every missing item. The box and the chat log both draw html text, so the layout's
/// name (from the file) and the item names are escaped.
/// </summary>
public static class HouseBlueprintText
{
    /// <summary>How many missing items the message box names before "and N more" (the chat log has them all).</summary>
    public const int BoxItems = 5;

    public static string NoHouse => OwnWords.Of("Enter a house to save its layout.");
    public static string Empty => OwnWords.Of("This house has no placed cubes to save.");
    public static string Cleared => OwnWords.Of("The house layout plan was cleared.");
    public static string NoPlan => OwnWords.Of("There is no house layout plan to clear.");

    public static string Saved(int cubes, int skipped, string fileName)
    {
        var sb = new StringBuilder();
        sb.Append(cubes == 1 ? OwnWords.Of("House layout saved: {0} cube.", cubes) : OwnWords.Of("House layout saved: {0} cubes.", cubes));
        if (skipped > 0) sb.Append('\n').Append(skipped == 1 ? OwnWords.Of("{0} cube outside the area was left out.", skipped) : OwnWords.Of("{0} cubes outside the area were left out.", skipped));
        if (!string.IsNullOrEmpty(fileName)) sb.Append('\n').Append(PlayerText.Escape(fileName));
        return sb.ToString();
    }

    public static string SaveFailed(string reason) => OwnWords.Of("The house layout could not be saved.") + "\n" + PlayerText.Escape(reason ?? "");

    public static string LoadFailed(string reason) => OwnWords.Of("This file is not a house layout that can be loaded.") + "\n" + PlayerText.Escape(reason ?? "");

    /// <summary>
    /// The box after a load: the layout's name, the cells by state (or only the total while the player is not in their
    /// own house), the entries the reader left out, the attached cubes whose support the file does not list
    /// (<paramref name="unsupported"/>, <see cref="BlueprintReadResult.Unsupported"/>), and the missing items, the first
    /// <see cref="BoxItems"/> by name.
    /// </summary>
    public static string Loaded(HouseBlueprintPlan plan, bool inOwnHouse, int rejected, IReadOnlyList<BlueprintNeed> needs,
                                Func<int, string> itemName, int unsupported = 0)
    {
        var sb = new StringBuilder();
        string name = plan.Blueprint.Name;
        sb.Append(OwnWords.Of("House layout loaded"));
        if (!string.IsNullOrEmpty(name)) sb.Append(": ").Append(PlayerText.Escape(name));
        sb.Append('\n');
        int total = plan.Count;
        if (inOwnHouse)
        {
            var (pending, built, wrong, occupied, outside) = plan.Counts();
            var states = new List<string> { OwnWords.Of("{0} built", built), OwnWords.Of("{0} to place", pending) };
            if (wrong > 0) states.Add(OwnWords.Of("{0} to turn", wrong));
            if (occupied > 0) states.Add(OwnWords.Of("{0} where other items stand", occupied));
            if (outside > 0) states.Add(OwnWords.Of("{0} outside this house", outside));
            string all = string.Join(", ", states);
            sb.Append(total == 1 ? OwnWords.Of("{0} cube: {1}.", total, all) : OwnWords.Of("{0} cubes: {1}.", total, all));
        }
        else
            sb.Append(total == 1 ? OwnWords.Of("{0} cube. The plan shows in your own house.", total) : OwnWords.Of("{0} cubes. The plan shows in your own house.", total));
        if (rejected > 0)
            sb.Append('\n').Append(rejected == 1 ? OwnWords.Of("{0} entry of the file was left out.", rejected) : OwnWords.Of("{0} entries of the file were left out.", rejected));
        if (unsupported > 0)
            sb.Append('\n').Append(unsupported == 1
                ? OwnWords.Of("{0} attached cube hangs on a cube the file does not list (it may be the house's own).", unsupported)
                : OwnWords.Of("{0} attached cubes hang on a cube the file does not list (it may be the house's own).", unsupported));
        int missingKinds = 0;
        foreach (var n in needs) if (n.Missing > 0) missingKinds++;
        if (missingKinds == 0)
        {
            if (needs.Count > 0) sb.Append('\n').Append(OwnWords.Of("Your furnishing storage holds every item still needed."));
            return sb.ToString();
        }
        sb.Append('\n').Append(OwnWords.Of("Missing items:"));
        int shown = 0;
        foreach (var n in needs)
        {
            if (n.Missing <= 0) continue;
            if (shown == BoxItems) break;
            sb.Append('\n').Append(PlayerText.Escape(NameOf(n.ItemId, itemName))).Append(" x").Append(n.Missing);
            shown++;
        }
        if (missingKinds > shown) sb.Append('\n').Append(OwnWords.Of("and {0} more (see the chat log)", missingKinds - shown));
        return sb.ToString();
    }

    /// <summary>The chat lines of a load's missing items: a header, then one line per item (missing, needed, in storage);
    /// none when nothing is missing.</summary>
    public static List<string> MissingLines(IReadOnlyList<BlueprintNeed> needs, Func<int, string> itemName)
    {
        var lines = new List<string>();
        foreach (var n in needs)
        {
            if (n.Missing <= 0) continue;
            if (lines.Count == 0) lines.Add(OwnWords.Of("House layout: items missing from your furnishing storage"));
            lines.Add($"{PlayerText.Escape(NameOf(n.ItemId, itemName))} x{n.Missing} {OwnWords.Of("(needs {0}, stored {1})", n.Needed, n.Stored)}");
        }
        return lines;
    }

    static string NameOf(int itemId, Func<int, string> itemName)
    {
        string s = itemName?.Invoke(itemId);
        return string.IsNullOrEmpty(s) ? OwnWords.Of("Item {0}", itemId) : s;
    }
}
