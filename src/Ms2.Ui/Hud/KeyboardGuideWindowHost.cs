namespace Ms2.Ui.Hud;

/// <summary>The key guide drawn by the engine, on the stage of the dialogs, over <see cref="KeyboardGuideDialogController"/>.</summary>
public sealed class KeyboardGuideWindowHost : PlacedWindowHost
{
    public readonly KeyboardGuideWindow Window;

    public KeyboardGuideWindowHost(KeyboardGuideDialogController controller, string sheet) : this(controller, new KeyboardGuideWindow(new(sheet))) { }

    KeyboardGuideWindowHost(KeyboardGuideDialogController controller, KeyboardGuideWindow window)
        : base(controller.Movie, window, GuildWindowHost.StageWidth, GuildWindowHost.StageHeight)
    {
        Window = window;
        Join(window.Model, () => { if (controller.Native == window.Model) controller.Native = null; });
        window.Model.Resized = Resize;
        controller.Native = window.Model;
    }
}
