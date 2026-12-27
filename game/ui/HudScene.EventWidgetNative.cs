using System;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The events' small widgets drawn by the engine in place of their movie, and when the movie is shown instead: with the option
/// "Original windows", or when the player's UI packs lack a part. On a phone they are large enough for a finger.</summary>
public partial class HudScene
{
    Native.NativeWindowArt eventWidgetArt;
    Task<Native.NativeWindowArt> eventWidgetArtStarted;
    bool eventWidgetArtBroken;

    void PrepareEventWidgetArt()
    {
        if (!Settings.OriginalInventory && eventWidgetArt == null && eventWidgetArtStarted == null && !eventWidgetArtBroken)
            eventWidgetArtStarted = Native.NativeWindowArt.StartPart(assets, Native.EventWidgetCanvas.Movie, Native.EventWidgetCanvas.Ask);
    }

    Native.NativeWindowArt EventWidgetArt() =>
        PartArt(ref eventWidgetArt, ref eventWidgetArtStarted, ref eventWidgetArtBroken, Native.EventWidgetCanvas.Movie, Native.EventWidgetCanvas.Ask, "event widget");

    void AddEventWidget(EventWidgetController c)
    {
        c.Unloaded += () =>
        {
            // the dialog of now: the option may have changed it
            if (eventWidgets.Find(o => o.Host.Controller == c) is { } open) { eventWidgets.Remove(open); open.Host.Unload(); open.QueueFree(); }
            if (burningWidget == c) burningWidget = null;
        };
        var m = NewEventWidget(c);
        eventWidgets.Add(m);
        eventWidgetRoot.AddChild(m);
    }

    MovieDialog NewEventWidget(EventWidgetController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (EventWidgetArt() == null) return new MovieDialog(assets, c, hudModel, window);
        var dialog = new MovieDialog(assets, c, hudModel, window, native: NativeEventWidget.NewHost(c));
        if (c.Native is not { } part) return dialog;
        part.PhoneSize = EventWidgetPhoneSize(dialog);
        dialog.View.AddNative(part.Root, () => new Native.EventWidgetCanvas(part, assets, eventWidgetArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref eventWidgetArt, ref eventWidgetArtBroken, "event widget", what);
            if (IsInsideTree()) ShowEventWidgets();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: the widgets that are open come again in the other form.</summary>
    void ShowEventWidgets()
    {
        if (eventWidgets == null) return;
        bool drawn = EventWidgetArt() != null, any = false;
        // an event that ended meanwhile closes its widget as it opens again, which takes it out of the list
        foreach (var m in eventWidgets.ToArray())
        {
            if (!IsInstanceValid(m) || m.Host.Controller is not EventWidgetController c || drawn == (c.PartHost != null)) continue;
            var made = m.ReplacedBy(() => NewEventWidget(c));
            if (eventWidgets.IndexOf(m) is >= 0 and var at) eventWidgets[at] = made;
            else if (made != m && IsInstanceValid(made)) made.QueueFree();
            any = true;
        }
        if (!any) return;
        FoldTouchMovies();
        MeasureTouchPlacesAgain();
    }

    /// <summary>How much larger a widget is on this phone, so that a finger meets its button and its slot: 0 on a PC.</summary>
    double EventWidgetPhoneSize(MovieDialog m)
    {
        if (!PhoneHelps || m?.View == null) return 0;
        float unit = Mathf.Abs(m.View.GetGlobalTransformWithCanvas().Scale.X);
        if (unit <= 0f) return 0;
        double tap = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth).Tap;
        return Math.Max(1.0, Math.Ceiling(tap / NativeEventWidget.PhonePress / unit * 20) / 20);
    }

    /// <summary>The widgets' size follows the screen.</summary>
    void SizeEventWidgets()
    {
        if (eventWidgets == null) return;
        foreach (var m in eventWidgets)
        {
            if (m.Host?.Controller is not EventWidgetController { Native: { } part }) continue;
            double size = EventWidgetPhoneSize(m);
            if (size == part.PhoneSize) continue;
            part.PhoneSize = size;
            MeasureTouchPlacesAgain();
        }
    }
}
