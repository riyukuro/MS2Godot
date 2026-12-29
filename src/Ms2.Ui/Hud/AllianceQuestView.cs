using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>A quest of an alliance: the letter of its rank, what it gives, the cost of ending it by tickets ("" when that cannot be) and why
/// it cannot be taken now, over the row ("" when it can). <see cref="Waits"/>: the server was asked and has not answered.</summary>
public sealed record AllianceRow(int Id, string Name, string Text, string Grade, string Reward, bool HasExp, IReadOnlyList<ItemInfoSlot> Items,
    string Ticket, string Cover, bool Enabled, string Button, bool Waits)
{
    public bool Covered => Cover.Length > 0;
    public bool CanPress => Enabled && !Waits && !Covered;
    public bool CanPay => Ticket.Length > 0 && !Waits && !Covered;
}

[Flags]
public enum AllianceChange { None = 0, Head = 1, Officer = 2, Rows = 4 }

/// <summary>What the window of an alliance's officer shows: the officer with a line, the player's fame there and the quests. For the window
/// with a mouse and the page of the phone alike.</summary>
public sealed class AllianceQuestView : WindowView
{
    public const string TakeAllLabel = "$s_alliance_quest_accept_all", EndAllLabel = "$s_alliance_quest_complete_all", ShopLabel = "$s_alliance_quest_shop";
    public Action<AllianceChange> Moved = static _ => { };

    public string Title { get; private set; } = "";
    /// <summary>The player's grade, the points by it, and how much of the way to the next grade is done.</summary>
    public string Fame { get; private set; } = "";
    public string Points { get; private set; } = "";
    public double Share { get; private set; }
    /// <summary>The alliance's name in the pictures of the movie.</summary>
    public string Symbol { get; private set; } = "";
    public void SetHead(string title, string fame, string points, double share, string symbol)
    {
        (Title, Fame, Points, Share, Symbol) = (title, fame, points, Math.Clamp(share, 0, 1), symbol);
        Moved(AllianceChange.Head);
    }

    /// <summary>How far the stage goes on over and under the 1080 lines the window was made for, in its own units. Ours: the dark edges
    /// of the original's stay on those, which on a taller screen are two bars across the picture.</summary>
    public double Beyond { get; private set; }
    public void SetStage(double height)
    {
        double beyond = CoversStage ? 0 : Math.Max(0, (height / Fit - AllianceQuestWindow.Lines) / 2);
        if (beyond < 1.5) beyond = 0;       // a stage is a pixel larger than the screen on every side
        if (beyond == Beyond) return;
        Beyond = beyond;
        Moved(AllianceChange.Head);
    }

    public string Name { get; private set; } = "";
    public string Says { get; private set; } = "";
    public string Picture { get; private set; } = "";
    public void SetOfficer(string name, string says, string picture)
    {
        (Name, Says, Picture) = (name, says, picture);
        Moved(AllianceChange.Officer);
    }

    public IReadOnlyList<AllianceRow> Rows { get; private set; } = [];
    /// <summary>What the player lacks for any of the quests; it stands alone in the list. "" for nothing.</summary>
    public string Lacks { get; private set; } = "";
    public bool CanTakeAll { get; private set; }
    public bool CanEndAll { get; private set; }
    public void SetRows(IReadOnlyList<AllianceRow> rows, string lacks, bool canTakeAll, bool canEndAll)
    {
        (Rows, Lacks, CanTakeAll, CanEndAll) = (rows, lacks, canTakeAll, canEndAll);
        Moved(AllianceChange.Rows);
    }

    public void Press(int row) { if ((uint)row < (uint)Rows.Count && Rows[row].CanPress) Tell("onAccept", (uint)Rows[row].Id); }
    public void Pay(int row) { if ((uint)row < (uint)Rows.Count && Rows[row].CanPay) Tell("onTicket", (uint)Rows[row].Id); }
    public void TakeAll() { if (CanTakeAll) Tell("onAcceptAll"); }
    public void EndAll() { if (CanEndAll) Tell("onCompleteAll"); }
    public void Shop() => Tell("onShop");
    public void Talk() => Tell("onTalk");
}
