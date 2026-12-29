namespace Ms2.Ui;

/// <summary>
/// Where a docking part of the main display stands while the mouse moves it (ours, measured on the running movies: the quest tracker,
/// the party's frames, the minimap, the event widgets, the chat): whole on the stage and above the exp bars, and an edge draws it to itself from
/// a thirtieth of the stage, for a small part from half its own size.
/// </summary>
public static class DockPolicy
{
    const double PullShare = 30;

    /// <summary>What stays free below for the exp bars; without the adventure level's bar one less than the bars' own height
    /// (Common.getBottomMarginOfStage, <see cref="StageMargins.BottomOfStage"/>).</summary>
    public static double Below(UiModel model) =>
        model?.IsFeatureEnabled(StageMargins.AdventureLevelFeature) == true ? StageMargins.BottomOfStage(true) : StageMargins.BottomOfStage(false) - 1;

    /// <summary>The place of a part of this size that the mouse takes to (x, y).</summary>
    public static (double X, double Y) Place(double x, double y, double w, double h, double stageW, double stageH, double below) =>
        (Along(x, w, stageW, stageW - w), Along(y, h, stageH, stageH - below - h));

    static double Along(double at, double size, double stage, double far)
    {
        if (far <= 0) return 0;
        double pull = Math.Min(stage / PullShare, size / 2), left = far - at;
        if (at < pull && at <= left) return 0;
        return left < pull ? far : Math.Clamp(at, 0, far);
    }
}
