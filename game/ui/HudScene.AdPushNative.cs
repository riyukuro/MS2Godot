using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The minimized limited offers drawn by the engine in place of their movie, and when the movie is shown instead: with the option
/// "Original windows", or when the player's UI packs lack a part. On a phone a card is large enough for a finger and stands in the menu
/// beside the events' widgets.</summary>
public partial class HudScene
{
    Native.NativeWindowArt adPushArt;
    Task<Native.NativeWindowArt> adPushArtStarted;
    bool adPushArtBroken;
    /// <summary>The row's width as the touch layout has seen it.</summary>
    double adPushRow;

    void PrepareAdPushArt()
    {
        if (!Settings.OriginalInventory && adPushArt == null && adPushArtStarted == null && !adPushArtBroken)
            adPushArtStarted = Native.NativeWindowArt.StartPart(assets, Native.AdPushCanvas.Movie, Native.AdPushCanvas.Ask);
    }

    Native.NativeWindowArt AdPushArt() =>
        PartArt(ref adPushArt, ref adPushArtStarted, ref adPushArtBroken, Native.AdPushCanvas.Movie, Native.AdPushCanvas.Ask, "limited offers");

    /// <summary>The stack has the HUD's model: it stands in the HUD's row of widgets (table/alignwidget.xml).</summary>
    MovieDialog NewAdPush(AdPushDialogController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (AdPushArt() == null) return new MovieDialog(assets, c, hudModel, window);
        var dialog = new MovieDialog(assets, c, hudModel, window, native: NativeAdPushBadges.NewHost(c));
        if (c.Native is not { } part) return dialog;
        part.PhoneSize = AdPushPhoneSize(dialog);
        dialog.View.AddNative(part.Root, () => new Native.AdPushCanvas(part, assets, adPushArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref adPushArt, ref adPushArtBroken, "limited offers", what);
            if (IsInsideTree()) ShowAdPush();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: the offers come again in the other form.</summary>
    void ShowAdPush()
    {
        if (adPushMovie == null || !IsInstanceValid(adPushMovie) || adPush is not { IsClosed: false } c || (AdPushArt() != null) == (c.PartHost != null)) return;
        adPushMovie = adPushMovie.ReplacedBy(() => NewAdPush(c));
        FoldTouchMovies();
        MeasureTouchPlacesAgain();
    }

    double AdPushPhoneSize(MovieDialog m)
    {
        if (!PhoneHelps || m?.View == null) return 0;
        float unit = Mathf.Abs(m.View.GetGlobalTransformWithCanvas().Scale.X);
        if (unit <= 0f) return 0;
        double tap = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth).Tap;
        return Math.Max(1.0, Math.Ceiling(tap / NativeAdPushBadges.PhonePress / unit * 20) / 20);
    }

    /// <summary>The cards' size follows the screen, and the touch layout the number of cards.</summary>
    void SizeAdPush()
    {
        double row = 0;
        if (adPushMovie != null && adPush?.Native is { } part)
        {
            double size = AdPushPhoneSize(adPushMovie);
            if (size != part.PhoneSize) part.PhoneSize = size;
            row = part.Row * Math.Max(1, size);
        }
        if (row == adPushRow) return;
        adPushRow = row;
        MeasureTouchPlacesAgain();
    }

    readonly List<MovieDialog> widgetRow = new();

    /// <summary>What stands in the row of widgets beside the minimap and goes along with it: the events' widgets and the minimized
    /// offers.</summary>
    List<MovieDialog> WidgetRow()
    {
        widgetRow.Clear();
        if (eventWidgets != null) foreach (var m in eventWidgets) widgetRow.Add(m);
        if (adPushMovie != null && IsInstanceValid(adPushMovie) && adPush is { IsClosed: false, HasBadges: true }) widgetRow.Add(adPushMovie);
        return widgetRow;
    }

    /// <summary>The event board (0x4f01) as the offers look for it: its left edge and its width once it is loaded.</summary>
    (bool Loaded, double X, double Width)? AdPushEventBoard()
    {
        if (!DtEventOpen) return null;
        if (!dtEventMovie.Loaded || dtEvent.Host?.Entity is not Ms2.Avm2.Flash.AsDisplayObject clip) return (false, 0, 0);
        return (true, clip.LocalToGlobal(0, 0).X, clip.width);
    }
}
