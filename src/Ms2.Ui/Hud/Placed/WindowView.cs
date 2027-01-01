using Ms2.Avm2;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// What a controller tells its window and what the window reports, apart from how it is drawn: the window with a mouse and the page of
/// the phone both hold one, so the rules of a window are written once. The host that joins it says the rest.
/// </summary>
public abstract class WindowView
{
    /// <summary>Puts the window on the stage of the dialogs.</summary>
    public Func<UiHost, AsObject> Opening;
    public AsObject Open(UiHost host) => Opening?.Invoke(host);
    /// <summary>The size the window is centred by.</summary>
    public (double Width, double Height) CentredSize;
    /// <summary>The same at the size it is drawn now.</summary>
    public (double Width, double Height) Counted => (CentredSize.Width * Fit, CentredSize.Height * Fit);
    /// <summary>How far a box of the window reaches over its right edge: a small stage keeps that on it too.</summary>
    public double Beside;
    /// <summary>It opens at the left edge of the stage, halfway down.</summary>
    public bool AtLeft;
    /// <summary>It opens so far under the stage's upper edge, instead of halfway down.</summary>
    public double? Top;
    /// <summary>It opens so far over the stage's lower edge, instead of halfway down.</summary>
    public double? FromBottom;
    /// <summary>The original centres it with parts so wide at its right that never show, and so it opens left of the stage's middle.</summary>
    public double UnseenWide;
    /// <summary>How far left of the middle that is on a stage so wide, which the window never leaves for it.</summary>
    public int Left(double stageW)
    {
        int From(double wide) => Math.Max(0, (int)((stageW - wide * Fit) / 2));
        return From(CentredSize.Width) - From(CentredSize.Width + UnseenWide);
    }
    /// <summary>It fills the screen: nothing centres or drags it.</summary>
    public bool CoversStage;
    /// <summary>Closes the innermost box that is open over it; whether there was one.</summary>
    public Func<bool> Back = static () => false;
    public bool StepBack() => Back();
    /// <summary>Reports as the movie's callbacks do, and gives the controller's answer.</summary>
    public Func<string, object[], object> Report = static (_, _) => null;
    protected object Tell(string name, params object[] args) => Report(name, args);

    // ---- the items it shows

    public UiModel Model;
    /// <summary>What a slot shows of its item (<see cref="BagSlotLook.Read"/>); false for an empty one.</summary>
    public virtual bool Members(ItemInfoSlot slot, List<(string Name, object Value)> into)
    {
        into.Clear();
        return slot != null && Model != null && slot.Members(into, Model, Model.ItemSlotSources);
    }
    public IDictionary<string, object> TipOf(ItemInfoSlot slot) => Model != null && slot?.Tooltip(Model) is { Count: > 0 } tip ? tip : null;

    // ---- its place

    /// <summary>What stands out over the window's upper edge; the window is placed with it.</summary>
    public double Above;
    /// <summary>Ours: on a stage smaller than the window (a small screen, a large interface) the original's hides its title or its last
    /// rows. This one is drawn as much smaller as it has to be.</summary>
    public double Fit { get; private set; } = 1;
    /// <summary><see cref="Fit"/> is another one.</summary>
    public Action Fitted = static () => { };
    const double FitMargin = 4;
    double laidFit = 1;   // of the last layout

    /// <summary>Ours: a window beside an npc's talk stands on the line the talk leaves free, and the original's goes over the stage's upper
    /// edge with its bar and its close button where it is higher than that room. This one is drawn smaller to stay in it; where that would
    /// make it smaller than <see cref="LeastBesideTalk"/>, it has the whole height of the stage and stands over the talk.</summary>
    public bool OverTalk { get; private set; }
    /// <summary><see cref="OverTalk"/> changed: the talk goes behind the windows, or comes back.</summary>
    public Action<bool> CoversTalk = static _ => { };
    const double LeastBesideTalk = .8;

    void StandOverTalk(bool over)
    {
        if (OverTalk == over) return;
        OverTalk = over;
        CoversTalk(over);
    }
    /// <summary>The window is gone from the stage.</summary>
    internal void Left() => StandOverTalk(false);

    /// <summary>Takes the size for a stage; <paramref name="talkLine"/>: the line an npc's talk leaves free above it, -1 without one.</summary>
    internal void FitTo(double stageW, double stageH, int talkLine = -1)
    {
        bool beside = talkLine > 0 && talkLine < stageH && !CoversStage;
        bool over = beside && talkLine < LeastBesideTalk * (CentredSize.Height + Above + 2 * Math.Max(Above, FitMargin));
        if (beside && !over) stageH = talkLine;
        Fits(stageW, stageH);
        StandOverTalk(over);
    }

    void Fits(double stageW, double stageH)
    {
        var (w, h) = (CentredSize.Width + Beside, CentredSize.Height);
        double now = CoversStage || stageW <= 0 || stageH <= 0 || w <= 0 || h <= 0 ? 1
            : Math.Min(1, Math.Min(stageW / (w + 2 * FitMargin), stageH / (h + Above + 2 * Math.Max(Above, FitMargin))));
        if (now == Fit) return;
        Fit = now;
        Fitted();
    }

    /// <summary>Puts the window in its place on the stage of the dialogs, its middle unless it says otherwise.</summary>
    public bool Align(UiHost host, double stageW, double stageH)
    {
        if (CoversStage) return true;
        double x = AtLeft ? 0 : (stageW - CentredSize.Width * Fit) / 2;
        if (Beside > 0) x = Math.Min(x, stageW - (CentredSize.Width + Beside) * Fit);
        Put(host, x, Top ?? (FromBottom is { } up ? stageH - up : (stageH - (CentredSize.Height + Above) * Fit) / 2));
        return true;
    }

    /// <summary>A controller's layout for a stage: a window that is drawn smaller to fit it stays whole on it, unless the
    /// player put it where it is: that place is the original's, which lets a window's lower half go below the stage.</summary>
    public void Layout(UiController controller, Action<double, double> own, double stageW, double stageH, int talkLine = -1)
    {
        FitTo(stageW, stageH, talkLine);
        bool other = Fit != laidFit;
        laidFit = Fit;
        if (CoversStage)
        {       // a phone's page counts the screen's pixels, the stage its own units: its size says nothing about a place on the stage
            if (controller.Host is { Entity: not null } page) Put(page, 0, 0);
            return;
        }
        own(stageW, stageH);
        if (controller.Host is not { Entity: not null } host || Fit == 1 && !other && !OverTalk || controller.KeepsPlace(stageW, stageH)) return;
        (double x, double y) = controller.Position();
        double top = Above * Fit;
        if (OverTalk) y = top + (stageH - top - CentredSize.Height * Fit) / 2;
        var (nx, ny) = (Math.Clamp(x, 0, Math.Max(0, stageW - (CentredSize.Width + Beside) * Fit)), Math.Clamp(y, top, Math.Max(top, stageH - CentredSize.Height * Fit)));
        if ((nx, ny) != controller.Position()) Put(host, nx, ny);
    }

    static void Put(UiHost host, double x, double y)
    {
        host.Set(host.Entity, "x", x);
        host.Set(host.Entity, "y", y);
    }
}
