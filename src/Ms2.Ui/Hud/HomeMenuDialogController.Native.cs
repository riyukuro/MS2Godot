using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The menu over a house in the window drawn by the engine.</summary>
public partial class HomeMenuDialogController
{
    /// <summary>The window drawn by the engine; null while the movie shows the menu.</summary>
    public HomeMenuView Native { get; set; }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();

    public override void Layout(double stageW, double stageH)
    {
        if (Native != null) Native.Layout(this, (w, _) => Native.Stand(Host, w), stageW, stageH); else base.Layout(stageW, stageH);
    }

    /// <summary>The row of tools is longer or shorter than before.</summary>
    internal void StandAgain() { if (Host is { Entity: not null, Player: { } p }) Layout(p.StageW, p.StageH); }

    void FillNative()
    {
        if (Native == null) return;
        var tools = ToolsOf(GetStateFrameName());
        var items = new HomeMenuView.Item[tools.Count];
        for (int i = 0; i < items.Length; i++)
        {
            var (selected, enabled) = StateOf(tools[i].Button);
            items[i] = new(tools[i], selected == true, enabled != false);
        }
        Native.Show(items);
    }

    /// <summary>The menu takes its other form (<paramref name="change"/>): the camera that flies goes on.</summary>
    public void InOtherForm(Action change)
    {
        bool flies = FreeCamera;
        change();
        if (IsClosed || !flies) return;
        FreeCamera = true;
        UpdateButtons();
    }
}
