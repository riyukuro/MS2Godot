using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The settings of a chat tab in the window drawn by the engine: the same values as the movie gets, and they are read back when they
/// are applied.</summary>
public partial class TalkPanelSettingController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public ChatTabView Native { get; set; }

    /// <summary>Another window takes the place of the open one: a tab that was applied before stays when it is closed.</summary>
    public void ShowAgain() => appliedBefore = applied;
    bool appliedBefore;

    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void ShowNative(MessengerController.TalkTab tab)
    {
        Native.SetName(tab.Name);
        ShowNative(tab.Panel);
        Native.NameShown();
    }

    void ShowNative(PanelSetting panel)
    {
        var screen = Browser != null ? Browser.ScreenOf(panel) : panel.Screen;
        Native.Show(Browser?.Global ?? false, screen.BackgroundAlpha, screen.FontSize, screen.ShowDamage != 0, s =>
        {
            foreach (var w in Switches) if (w.Switch == s) return Offers(w.Switch, w.Feature) ? panel[w.Element, w.Key] != 0 : null;
            return null;
        });
    }

    /// <summary>The game has this switch: the global version does not tell the news of the community apart (FUN_141b24ee0 there).</summary>
    bool Offers(ChatSwitch s, int feature) => FeatureOn(feature) && (ChatTabView.LineOf(s).Depth < 2 || Model.Tables.Locale != "NA");

    void ReadNative(PanelSetting panel)
    {
        var v = Native;
        int shows = v.ShowsDamage ? 1 : 0;
        (panel.Screen.BackgroundAlpha, panel.Screen.FontSize, panel.Screen.ShowDamage) = (v.Alpha, v.FontSize, shows);
        if (Browser != null)
        {
            Browser.Global = v.Entire;
            (Browser.GlobalScreen.BackgroundAlpha, Browser.GlobalScreen.FontSize, Browser.GlobalScreen.ShowDamage) = (v.Alpha, v.FontSize, shows);
        }
        foreach (var w in Switches) if (Offers(w.Switch, w.Feature)) panel.Set(w.Element, w.Key, v.On(w.Switch) ? 1 : 0);
    }
}
