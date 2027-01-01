namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The item data a described window needs. An item's file can take a while to read, so it is read beside the frame, and from when the
/// server sent the window or its notice stands, not from its first drawing. One read for all items of a window.
/// </summary>
public sealed class ServerItemReads(GameTables tables, Func<IReadOnlyList<int>, Task> read)
{
    /// <summary>The ids that are remembered; more than any window names, so that a server cannot make it grow.</summary>
    const int Most = 20000;
    WindowDescription ofShown, ofNotice;
    Task reading;
    bool ended;
    readonly HashSet<int> asked = [];

    /// <summary>Each frame: reads what the open window and the one its notice stands for show and is not there, once for each state of them.</summary>
    public void Follow(HeldWindow shown, HeldWindow notice)
    {
        if (shown?.Now == ofShown && notice?.Now == ofNotice || Reads()) return;
        if (shown?.Now != ofShown && Begin(ofShown = shown?.Now)) return;
        if (notice?.Now != ofNotice) Begin(ofNotice = notice?.Now);
    }

    bool Begin(WindowDescription window)
    {
        if (window == null) return false;
        if (asked.Count > Most) asked.Clear();
        var ids = Items(window).Where(id => !tables.Items.HasLoaded(id) && asked.Add(id)).ToArray();
        if (ids.Length > 0) reading = read(ids);
        return ids.Length > 0;
    }

    bool Reads()
    {
        if (reading is { IsCompleted: true }) (reading, ended) = (null, true);
        return reading != null;
    }

    /// <summary>Whether the item's data can be asked for without a wait. What was read and is not there does not exist.</summary>
    public bool Has(int id) => tables.Items.HasLoaded(id) || !Reads() && asked.Contains(id);

    /// <summary>True once after a read has ended.</summary>
    public bool Ended()
    {
        Reads();
        bool did = ended;
        ended = false;
        return did;
    }

    static IEnumerable<int> Items(WindowDescription window)
    {
        foreach (var part in window.All)
            if (part is ServerPart.Items items) foreach (var i in items.Cells) yield return i.Id;
            else if (part is ServerPart.Image { Picture.Item: > 0 and var one }) yield return one;
            else if (part is ServerPart.List list)
                foreach (var row in list.Rows)
                {
                    foreach (var i in row.Items) yield return i.Id;
                    if (row.Picture is { Item: > 0 and var its }) yield return its;
                }
    }
}
