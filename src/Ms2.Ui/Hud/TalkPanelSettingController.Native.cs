using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The settings of a chat tab in the window drawn by the engine: the same values as the movie gets, and they are read back when they
/// are applied.</summary>
public partial class TalkPanelSettingController
{
    /// <summary>The window drawn by the engine; null while the movie shows them.</summary>
    public ChatTabView Native { get; set; }

    /// <summary>Another window takes the place of the open one: a tab that was applied before stays when it is closed, and what was changed
    /// but not applied stays in the window.</summary>
    public void ShowAgain()
    {
        appliedBefore = applied;
        if (Native == null && root == null) return;
        bool changed = Native?.CanApply ?? Rt.ToBoolean(Host.Get(Host.Child("m_apply"), "enabled"));
        var panel = new PanelSetting();
        // the reading goes into the settings that all tabs share, too: those only change when it is applied
        var shared = Browser?.GlobalScreen;
        var (entire, alpha, font, damage) = (Browser?.Global ?? false, shared?.BackgroundAlpha ?? 0, shared?.FontSize ?? 0, shared?.ShowDamage ?? 0);
        ReadPanel(panel);
        kept = new(TabName(), panel, Native?.Entire ?? Browser?.Global ?? false, changed);
        if (Browser == null) return;
        Browser.Global = entire;
        (shared.BackgroundAlpha, shared.FontSize, shared.ShowDamage) = (alpha, font, damage);
    }
    bool appliedBefore;

    sealed record Pending(string Name, PanelSetting Panel, bool Entire, bool Changed);
    Pending kept;
    /// <summary>What <see cref="ShowAgain"/> kept, once.</summary>
    Pending TakeKept() { var was = kept; kept = null; return was; }

    public override bool CoversStage => Native is { CoversStage: true };
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    void ShowNative(MessengerController.TalkTab tab, Pending was)
    {
        Native.SetName(was?.Name ?? tab.Name);
        ShowNative(was?.Panel ?? tab.Panel, was);
        if (was == null) Native.NameShown();
        else if (was.Changed) Native.NameTyped();
    }

    void ShowNative(PanelSetting panel, Pending was)
    {
        var screen = was == null && Browser != null ? Browser.ScreenOf(panel) : panel.Screen;
        Native.Show(was?.Entire ?? Browser?.Global ?? false, screen.BackgroundAlpha, screen.FontSize, screen.ShowDamage != 0, s =>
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
