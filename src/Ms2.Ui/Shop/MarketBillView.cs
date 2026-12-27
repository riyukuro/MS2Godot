using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Shop;

/// <summary>What of the bill changed.</summary>
[Flags]
public enum BillChange { None = 0, Rows = 1, Sums = 2, Page = 4, Fields = 8, Buttons = 16, All = 31 }

/// <summary>The two texts of a gift.</summary>
public enum BillField { None, Name, Message }

/// <summary>
/// The bill of a purchase without its places: the rows, their packs, the sums and the gift's two texts, the same with a mouse and for
/// fingers. It decides nothing about money: <see cref="MarketBillDialogController"/> sums, asks and buys.
/// </summary>
public sealed class MarketBillView : WindowView
{
    public Action<BillChange> Moved = static _ => { };

    // ---- what the controller says

    /// <summary>1 buy or gift, 3 buy, 4 put into the basket.</summary>
    public int Kind { get; private set; }
    public IReadOnlyList<MarketBillRow> Rows { get; private set; } = [];
    public bool CanGift { get; private set; }
    /// <summary>"n items in all"; empty for the basket.</summary>
    public string Count { get; private set; } = "";
    /// <summary>A line of a running event, empty for none.</summary>
    public string Extra { get; private set; } = "";
    string notice = "", giftNotice = "";
    /// <summary>The notice of the page that shows, as a "$key".</summary>
    public string Notice => Gifting ? giftNotice : notice;

    public void Show(MarketBillParam p, string count, string notice, string giftNotice)
    {
        (Kind, Rows, CanGift, Count, Extra) = (p.Type, p.Rows, p.Type == 1 && p.Gift, count, p.Extra);
        (this.notice, this.giftNotice) = (notice, giftNotice);
        Gifting = false;
        (unseen, restless) = (Seen, 0);
        Moved(BillChange.All);
    }

    public string FeeNames { get; private set; } = "";
    public string Fees { get; private set; } = "";
    /// <summary>What a lucky draw gives back; both empty without one.</summary>
    public string BackNames { get; private set; } = "";
    public string Backs { get; private set; } = "";
    public void ShowSums(string feeNames, string fees, string backNames, string backs)
    {
        (FeeNames, Fees, BackNames, Backs) = (feeNames, fees, backNames, backs);
        Moved(BillChange.Sums);
    }
    public void RowsChanged() => Moved(BillChange.Rows);

    /// <summary>An amount in the currency of a row.</summary>
    public Func<int, long, string> PriceOf = static (_, n) => n.ToString();
    /// <summary>Another pack of a row was picked.</summary>
    public Action<int, int> Chose = static (_, _) => { };

    // ---- what the window reports

    /// <summary>The page with the name and the message of a gift.</summary>
    public bool Gifting { get; private set; }

    public int PackOf(MarketBillRow r)
    {
        for (int i = 0; i < r.Options.Count; i++) if (r.Options[i].Id == r.Option) return i;
        return -1;
    }
    public void PickPack(int row, int pack)
    {
        if ((uint)row >= (uint)Rows.Count || (uint)pack >= (uint)Rows[row].Options.Count || PackOf(Rows[row]) == pack) return;
        if (unseen > 0) { Meant(); return; }
        restless = Quiet;
        Chose(row, pack);
        Moved(BillChange.Buttons);
    }
    /// <summary>The picture of what a row buys, empty for none.</summary>
    public static string IconOf(MarketBillRow r)
    {
        if (r.Icon != null) foreach (var (name, value) in r.Icon) if (name == "iconPath") return value as string ?? "";
        return "";
    }

    /// <summary>A row that nobody can be given is greyed out on the gift's page.</summary>
    public bool Greyed(MarketBillRow r) => Gifting && !r.EnableGift;

    // ---- a press belongs to what shows, and is not the second of a quick two, the first of which opened the page or picked the pack

    const double Seen = 0.6, Quiet = 0.35, LongestStep = 0.1;
    double unseen, restless;
    /// <summary>The buttons are off: the page or its price has just come, or the last press on them was too early.</summary>
    public bool Waits => unseen > 0 || restless > 0;
    /// <summary>Something hides the whole page, as the film of a drawn coupon does whose bill opens under it: no time passes for the page.</summary>
    public Func<bool> Hidden = static () => false;
    /// <summary>Lets time pass while <see cref="Waits"/>. A long frame counts little: nobody saw the page meanwhile, and the presses made in it
    /// come after it.</summary>
    public void Run(double dt)
    {
        if (!Waits || Hidden()) return;
        dt = Math.Min(dt, LongestStep);
        (unseen, restless) = (Math.Max(0, unseen - dt), Math.Max(0, restless - dt));
        if (!Waits) Moved(BillChange.Buttons);
    }
    /// <summary>Whether a press counts. One too early keeps the buttons off until the hand rests, so quick presses never pay.</summary>
    bool Meant()
    {
        if (unseen > 0) unseen = Math.Max(unseen, Quiet);
        else if (restless > 0) restless = Quiet;
        return !Waits;
    }

    public void PickBuy() { if (!Gifting && Meant()) Tell("onClickBuy"); }
    public void PickGift() { if (CanGift && !Gifting && Meant()) Turn(true); }
    /// <summary>From the gift's page back to the bill, what was written stays.</summary>
    public bool LeaveGift()
    {
        if (!Gifting) return false;
        Turn(false);
        return true;
    }
    public void PickGive() { if (Gifting && Meant()) Tell("onClickGiftOk", Name, Message); }

    void Turn(bool gift)
    {
        Leave();
        (Gifting, unseen, restless) = (gift, Seen, 0);
        // the window has its height before the controller asks whether it stands on the stage
        Moved(BillChange.All);
        Tell("onChangeMode", gift);
    }

    // ---- the two texts

    AsTextField name, message;
    Player player;
    public string Name => name?.text ?? "";
    public string Message => message?.text ?? "";
    public BillField Focused { get; private set; }
    public AsTextField Of(BillField f) => f switch { BillField.Name => name, BillField.Message => message, _ => null };

    /// <summary>The fields of the runtime the texts stand in, with its editing, clipboard and input method.</summary>
    public void TakeFields(AsTextField name, AsTextField message, Player player, Action<Ms2.Avm2.AsObject, string, Action<AsMouseEvent>> listen)
    {
        (this.name, this.message, this.player) = (name, message, player);
        (message.multiline, message.wordWrap) = (true, true);
        foreach (var (field, which) in new[] { (name, BillField.Name), (message, BillField.Message) })
        {
            listen(field, "change", _ => Moved(BillChange.Fields));
            listen(field, "focusIn", _ => FocusChanged(which, true));
            listen(field, "focusOut", _ => FocusChanged(which, false));
        }
    }

    /// <summary>A window in the place of <paramref name="was"/> begins where that one stood: on its page, with what was written.</summary>
    public void Resume((bool Gift, string Name, string Message) was)
    {
        if (name == null) return;
        (name.text, message.text) = (was.Name ?? "", was.Message ?? "");
        if (was.Gift && CanGift && !Gifting) Turn(true); else Moved(BillChange.Fields);
    }
    /// <summary>What <see cref="Resume"/> needs. To be read before the window goes.</summary>
    public (bool Gift, string Name, string Message) Written => (Gifting, Name, Message);

    void FocusChanged(BillField f, bool on)
    {
        if (on ? Focused == f : Focused != f) return;
        Focused = on ? f : BillField.None;
        Moved(BillChange.Fields);
    }

    public const int NameChars = 12, MessageChars = 48;
    const string Face = "$Font_SD_Neo_1";

    /// <summary>The size of a text's letters and how far apart its lines are.</summary>
    public void Style(BillField f, double size, double pitch)
    {
        var format = (AsTextFormat)player.RT.GetClass("flash.text.TextFormat").Construct();
        (format.size, format.leading) = (size, pitch - TextMeasure.LineHeight(Face, size, 0));
        Of(f).defaultTextFormat = format;
        Of(f).setTextFormat(format);
    }

    /// <summary>Where a text stands in its box: the name halfway down, a message from the top.</summary>
    public void Place(BillField f, double x, double y, double width, double height, double size)
    {
        if (Of(f) is not { } field) return;
        const double gutter = 2;
        double line = TextMeasure.LineHeight(Face, size, 0);
        Style(f, size, line + gutter);
        if (f == BillField.Name) (y, height) = (y + (height - line) / 2, line);
        (field.x, field.y, field.width, field.height) = (x - gutter, y - gutter, width + 2 * gutter, height + 2 * gutter);
    }
    public void ShowFields(bool on) { if (name != null) (name.visible, message.visible) = (on, on); }

    public Action<BillField> Focusing = static _ => { };
    public void FocusOn(BillField f)
    {
        if (!Gifting || Of(f) is not { } field) return;
        Focusing(f);
        player.SetFocus(field, null);
        int end = field.text.Length;
        field.setSelection(end, end);
    }
    /// <summary>The keys leave the texts; whether one had them.</summary>
    public bool Leave()
    {
        if (Focused == BillField.None) return false;
        player.SetFocus(null, null);
        return true;
    }
    /// <summary>Tab goes from one text to the other.</summary>
    public void Next() => FocusOn(Focused == BillField.Name ? BillField.Message : BillField.Name);
}
