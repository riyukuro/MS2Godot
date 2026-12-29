using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The field's screen mask drawn by the engine in place of its movies, and when they are shown instead: with the option
/// "Original windows", or when the player's UI packs lack the picture.</summary>
public partial class HudScene
{
    // a mask's pictures stay for the next field: nearly all fields that have one have the same
    readonly Dictionary<string, DrawnLook> maskLooks = new(StringComparer.OrdinalIgnoreCase);

    DrawnLook MaskLook(string bgMask)
    {
        string movie = Native.ScreenMaskCanvas.MovieOf(bgMask);
        if (!maskLooks.TryGetValue(movie, out var look)) maskLooks[movie] = look = new DrawnLook(movie, Native.ScreenMaskCanvas.Ask);
        return look;
    }

    /// <summary>A field without a mask needs no picture and no movie.</summary>
    bool DrawsMask(string bgMask) => !Settings.OriginalInventory && (bgMask.Length == 0 || BoardArt(MaskLook(bgMask)) != null);

    MovieDialog NewScreenMask(ScreenMaskController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (!DrawsMask(c.BgMask)) return new MovieDialog(assets, c, hudModel, window);
        var m = new MovieDialog(assets, c, hudModel, window, native: NativeScreenMask.NewHost(c));
        if (c.BgMask.Length == 0 || c.Native is not { } part) return m;
        var look = MaskLook(c.BgMask);
        m.View.AddNative(part.Root, () => new Native.ScreenMaskCanvas(part, look.Movie, assets, look.Art, m.View.ResolveImage, what =>
        {
            RefuseBoardArt(look, what);
            if (IsInsideTree()) ShowScreenMask();
        }));
        return m;
    }

    /// <summary>The option was switched, or the picture is missing.</summary>
    void ShowScreenMask()
    {
        if (screenMask == null || !IsInstanceValid(screenMask) || screenMask.Host.Controller is not ScreenMaskController c) return;
        if (DrawsMask(c.BgMask) != (c.PartHost != null)) screenMask = screenMask.ReplacedBy(() => NewScreenMask(c));
    }
}
