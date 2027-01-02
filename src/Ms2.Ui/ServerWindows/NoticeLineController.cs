using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.ServerWindows;

/// <summary>
/// The dialog of one <see cref="NativeServerNotice"/> (ours): a part of the field's display at the ticker's place, or under the lines
/// that stand there already. It borrows the ticker's movie for its panel, and has no form of its own as a movie.
/// </summary>
public abstract class NoticeLineController : UiController
{
    public const string MovieName = "uicommunitypopup";
    /// <summary>The ticker's place from the top, and the step to the next line under it.</summary>
    public const int Top = -200, Below = 49;

    public override string Movie => MovieName;
    protected override string EntityMethod => "";
    protected override bool IsDialog => false;
    public override int LoadLayer => CommonDepth.Damage;

    public override AsObject FindEntity() => PartHost?.Placed();

    /// <summary>How many lines stand above this one.</summary>
    public Func<int> Above = static () => 0;

    public NativeServerNotice Native { get; private set; }

    int above;

    /// <summary>The small line in the client's own words, and the large one; the second empty: nothing stands there.</summary>
    protected abstract (string From, string Text) Line();
    /// <summary>The number the part's tooltips are known by.</summary>
    protected abstract int TooltipId { get; }
    protected abstract void Take();
    protected abstract void Leave();

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Native = PartHost == null ? null : new NativeServerNotice(Host, PartHost.Entity, TooltipId) { Taken = Take, Left = Leave };
        Tick();
    }

    /// <summary>Once a frame while the part stands.</summary>
    public void Tick()
    {
        if (Native is not { } part) return;
        var (from, text) = Line();
        part.Say(from, text);
        int now = Above();
        if (now == above) return;
        above = now;
        Place();
    }

    public override void Layout(double stageW, double stageH) => Place();
    void Place()
    {
        if (Host?.Entity != null) Host.Align(Host.Entity, 3, 0, Top + above * Below);
    }

    /// <summary>The part goes with the field's display.</summary>
    public void Gone() => Native = null;
}
