using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The housing points in the window drawn by the engine, and what keeps one press to one request in either window.</summary>
public partial class HousingPointDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the points.</summary>
    public HousingPointView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) Native.Layout(this, base.Layout, stageW, stageH); else base.Layout(stageW, stageH);
    }

    /// <summary>The window is higher or lower than before: on a small stage it has another size.</summary>
    internal void StandAgain() { if (Host is { Entity: not null, Player: { } p } && Native != null) Native.Layout(this, static (_, _) => { }, p.StageW, p.StageH); }

    // what is refreshed in several parts at once is filled once
    bool later, filled;

    void FillNative()
    {
        filled = true;
        if (later) return;
        var m = new Dictionary<string, object>();
        foreach (var (key, value) in InfoMembers()) m[key] = value;
        long Number(string key) => m.TryGetValue(key, out var v) ? Convert.ToInt64(v) : 0;
        bool player = HasPlayer();
        Native.Show(new()
        {
            Grade = (int)Number("interiorLevel"), Title = (string)m["interiorTitle"], Exp = Number("interiorExp"), Need = Number("interiorMaxExp"), Master = m["interiorMaster"] is true,
            Point = Number("interiorPoint"), MostPoints = Number("interiorMaxPoint"), Reward = m["receiveItem"] is true,
            Icon = m.GetValueOrDefault("iconPath") as string ?? "", About = m.GetValueOrDefault("itemDesc") as string ?? "",
            Places = player ? PlaceText() : "", Area = player ? AreaLine : "", Height = player ? HeightLine : "", Shrinks = player && ShrinkEnabled,
        }, player ? ListRows() : []);
    }

    /// <summary>The request for the day's reward, until the points come again.</summary>
    readonly OnceEach asked = new();
    /// <summary>The clock of <see cref="asked"/> (tests).</summary>
    public Func<long> Clock { set => asked.Now = value; }

    /// <summary>The window takes its other form (<paramref name="change"/>): a folded one stays folded.</summary>
    public void InOtherForm(Action change)
    {
        bool folded = Folded;
        change();
        if (IsClosed) return;
        Fold(folded);
    }

    /// <summary>Folds the window or opens it, as its own button does.</summary>
    public void Fold(bool on)
    {
        if (Native != null) Native.Fold(on);
        else if (Host?.Entity != null && Host.Child("m_fold") is { } fold) Host.Set(fold, "selected", on);
    }

    /// <summary>Only the grade and the points show.</summary>
    public bool Folded => Native != null ? Native.Folded : Host?.Entity != null && Host.Child("m_fold") is { } fold && Host.Get(fold, "selected") is true;
}
