using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The emotes for two in the window drawn by the engine: the same list and packets as the movie gets.</summary>
public partial class CoupleActionDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the emotes.</summary>
    public EmoteView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.NameOf = ActionName;
            value.WordsOf = EmotionKeywords;
            value.Tip = id => GetTooltip([id]);
            value.SetFilter(favoriteOnly, sortFlag, search);
        }
    }
    EmoteView native;

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override float? CountedHeight => Native is { } v ? EmoteWindow.CountedHeight(true, v) : null;
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
}
