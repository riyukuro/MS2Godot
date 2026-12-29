using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>One of the day's items of the premium club. <paramref name="Free"/>: a member has not taken it today.</summary>
public sealed record VipRow(int Id, ItemInfoSlot Item, string Name, bool Free);

/// <summary>The premium club as its window holds it: how long the membership goes on, the day's items, and what a press reports. For the
/// window with a mouse and the page of the phone alike.</summary>
public sealed class VipView : WindowView
{
    public Action Moved = static () => { };
    /// <summary>The answer to an item that was asked for is still out.</summary>
    public Func<int, bool> Waiting = static _ => false;
    /// <summary>What the original's tooltips say of an item and of the club's effect.</summary>
    public Func<int, IDictionary<string, object>> ItemTip = static _ => null;
    public Func<IDictionary<string, object>> EffectTip = static () => null;

    /// <summary>What is said of the membership's time, with markup.</summary>
    public string Remains { get; private set; } = "";
    public IReadOnlyList<VipRow> Rows { get; private set; } = [];
    public string EffectIcon { get; private set; } = "";

    public void SetTime(string html) { if (html == Remains) return; Remains = html; Moved(); }
    public void SetRows(IReadOnlyList<VipRow> rows, string effectIcon) { (Rows, EffectIcon) = (rows, effectIcon); Moved(); }
    public void Again() => Moved();

    public bool CanTake(int row) => row >= 0 && row < Rows.Count && Rows[row].Free && !Waiting(Rows[row].Id);
    public void Take(int row)
    {
        if (!CanTake(row)) return;
        Tell("OnClickGetItem", Rows[row].Id);
        Moved();
    }
    public void Buy() => Tell("onClickBuyGoods");
}
