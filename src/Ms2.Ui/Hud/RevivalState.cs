using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What <see cref="RevivalDialogController"/> tells a revival dialog that is drawn by the engine.</summary>
public interface IRevivalWindow
{
    AsObject Open(UiHost host);
    /// <summary>The stage's size, at opening and after every change of it.</summary>
    void Place(double stageW, double stageH);
    double Height { get; }
    /// <summary>It finds its own place on the screen: the controller moves it for nothing, not for the boss's bar either.</summary>
    bool PlacesItself { get; }
    /// <summary>The second way back, which costs merat or meso, is offered.</summary>
    void SetPaid(bool on);
    /// <summary>What the first (1) or second (2) button says, the price in it.</summary>
    void SetLabel(int button, string text);
    void SetMessage(string text, bool dark);
    void SetCoupon(bool selected, bool enabled);
    /// <summary>A request is out: the button takes no press until its answer had time to come.</summary>
    void SetWaiting(bool free, bool paid);
}

/// <summary>What the revival dialog shows and what a press does, the same on a PC and on a phone. The controller says everything again
/// each second and some of it each frame: only a change is drawn.</summary>
public abstract class RevivalState : IRevivalWindow
{
    [Flags]
    public enum Dirty { None = 0, Panel = 1, Message = 2, Free = 4, Paid = 8, Coupon = 16, All = 31 }

    /// <summary>The dialog's own words: what it is about, the same with the darkened grave, and the coupon's line.</summary>
    public const string TitleKey = "$s_revival_main", DarkTitleKey = "$s_revival_main_dark", CouponKey = "$s_revival_dialog_use_coupon";

    public Func<UiHost, AsObject> Opening = static _ => null;
    AsObject IRevivalWindow.Open(UiHost host) => Opening(host);
    public abstract void Place(double stageW, double stageH);
    public abstract double Height { get; }
    public virtual bool PlacesItself => false;
    protected abstract void Mark(Dirty what);

    /// <summary>1 is the free way back, 2 the one that costs.</summary>
    public Action<int> ReviveAsked = static _ => { };
    public Action<bool> CouponAsked = static _ => { };

    readonly string[] labels = ["", ""];
    readonly bool[] waits = new bool[2];

    public bool Paid { get; private set; }
    public string Message { get; private set; } = "";
    /// <summary>No way back stands open here: the grave is dark.</summary>
    public bool Dark { get; private set; }
    public bool CouponOn { get; private set; }
    public bool CouponEnabled { get; private set; }
    public string LabelOf(int button) => labels[button - 1];
    public bool Offers(int button) => button == 1 || button == 2 && Paid;
    public bool Takes(int button) => Offers(button) && !waits[button - 1];

    static Dirty DirtyOf(int button) => button == 1 ? Dirty.Free : Dirty.Paid;

    public void SetPaid(bool on)
    {
        if (on == Paid) return;
        Paid = on;
        Resized();
        Mark(Dirty.All);
    }

    /// <summary>The dialog has a button more or less, or another message.</summary>
    protected virtual void Resized() { }

    public void SetLabel(int button, string text)
    {
        if (button is not (1 or 2) || labels[button - 1] == (text ??= "")) return;
        labels[button - 1] = text;
        Mark(DirtyOf(button));
    }

    public void SetMessage(string text, bool dark)
    {
        text ??= "";
        if (text == Message && dark == Dark) return;
        (Message, Dark) = (text, dark);
        Resized();
        Mark(Dirty.Message);
    }

    public void SetCoupon(bool selected, bool enabled)
    {
        if (selected == CouponOn && enabled == CouponEnabled) return;
        (CouponOn, CouponEnabled) = (selected, enabled);
        Mark(Dirty.Coupon);
    }

    public void SetWaiting(bool free, bool paid)
    {
        SetWaiting(1, free);
        SetWaiting(2, paid);
    }

    void SetWaiting(int button, bool on)
    {
        if (waits[button - 1] == on) return;
        waits[button - 1] = on;
        Mark(DirtyOf(button));
    }

    protected void PressRevive(int button)
    {
        if (Takes(button)) ReviveAsked(button);
    }

    protected void PressCoupon()
    {
        if (CouponEnabled) CouponAsked(!CouponOn);
    }
}
