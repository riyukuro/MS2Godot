using System;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>What plays over the field by itself, drawn by the engine in place of its movies, and when a movie is shown instead: with the
/// option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    MailPictures fameNotifyArt;
    MailPictures FameNotifyArt => fameNotifyArt ??= new(Native.FameNotifyCanvas.Movie, Native.FameNotifyCanvas.Ask, notice: true);

    MovieDialog NewFameNotify()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        var art = FameNotifyArt.Finish(assets);
        var dialog = new MovieDialog(assets, FameNotify, NewModel(), window, native: art == null ? null : NativeFameNotify.NewHost(FameNotify));
        if (art == null || FameNotify.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        dialog.View.AddNative(part.Root, () => new Native.FameNotifyCanvas(part, assets, art, dialog.View.ResolveImage, what =>
        {
            FameNotifyArt.Refuse(what);
            if (IsInsideTree()) ShowFameNotify();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: a banner that shows goes on in the other form.</summary>
    void ShowFameNotify()
    {
        if (fameNotifyMovie is not { } m || !IsInstanceValid(m)) return;
        if (FameNotifyArt.Finish(assets) != null == (FameNotify.PartHost != null)) return;
        FameNotify.KeepBanner();
        fameNotifyMovie = m.ReplacedBy(NewFameNotify);
        fameFit = default;
    }

    MailPictures eventIntroduceArt;
    MailPictures EventIntroduceArt => eventIntroduceArt ??= new(Native.EventIntroduceCanvas.Movie, Native.EventIntroduceCanvas.Ask, notice: true);

    /// <summary>What introduces a round is there with the field, and its pictures, unless they are ready, only when it shows.</summary>
    MovieDialog NewEventIntroduce()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        var dialog = new MovieDialog(assets, eventIntroduce, hudModel, window, native: EventIntroduceArt.Chosen ? NativeEventIntroduce.NewHost(eventIntroduce) : null);
        if (eventIntroduce.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        AddShow(dialog, part, EventIntroduceArt, art => new Native.EventIntroduceCanvas(part, assets, art, dialog.View.ResolveImage, RefuseEventIntroduce), RefuseEventIntroduce);
        return dialog;
    }

    void RefuseEventIntroduce(string what)
    {
        EventIntroduceArt.Refuse(what);
        if (IsInsideTree()) ShowEventIntroduce();
    }

    void ShowEventIntroduce()
    {
        if (eventIntroduceMovie is not { } m || !IsInstanceValid(m) || EventIntroduceArt.Chosen == (eventIntroduce.PartHost != null)) return;
        eventIntroduceMovie = m.ReplacedBy(NewEventIntroduce);
    }

    MailPictures massiveEventArt;
    MailPictures MassiveEventArt => massiveEventArt ??= new(Native.MassiveEventCanvas.Movie, Native.MassiveEventCanvas.Ask, notice: true);

    /// <summary>The banner of a mass event is there with the field as well.</summary>
    MovieDialog NewMassiveEvent()
    {
        var window = ScreenMode.PixelSize(GetWindow());
        massiveEventFit = default;
        var dialog = new MovieDialog(assets, massiveEvent, hudModel, window, native: MassiveEventArt.Chosen ? NativeMassiveEvent.NewHost(massiveEvent) : null);
        if (massiveEvent.Native is not { } part) return dialog;
        dialog.PlacedByOwner = true;
        AddShow(dialog, part, MassiveEventArt, art => new Native.MassiveEventCanvas(part, assets, art, dialog.View.ResolveImage, RefuseMassiveEvent), RefuseMassiveEvent);
        return dialog;
    }

    void RefuseMassiveEvent(string what)
    {
        MassiveEventArt.Refuse(what);
        if (IsInsideTree()) ShowMassiveEvent();
    }

    void ShowMassiveEvent()
    {
        if (massiveEventMovie is not { } m || !IsInstanceValid(m) || MassiveEventArt.Chosen == (massiveEvent.PartHost != null)) return;
        massiveEventMovie = m.ReplacedBy(NewMassiveEvent);
    }

    (float By, Vector2I Screen) massiveEventFit;
    /// <summary>The banner's motion and its size on a phone. A notice that comes behind a loading screen is played after it.</summary>
    void TickMassiveEvent()
    {
        if (massiveEvent?.Native is not { } part || massiveEventMovie is not { Released: false } m) return;
        part.Tick(!Flow.GameFlow.IsLoading && ViewShown(m));
        if (part.Root.visible) part.SetLarger(ShowAsLarge(m, ref massiveEventFit, NativeMassiveEvent.Letters, NativeMassiveEvent.Down, NativeMassiveEvent.Reach));
    }

    /// <summary>The canvas of what shows over the field, made with its pictures the first time something does.</summary>
    void AddShow<T>(MovieDialog dialog, NativeShow part, MailPictures pictures, Func<Native.NativeWindowArt, T> make, Action<string> failed) where T : Native.NativeWindowCanvas =>
        AddNotice(dialog, part, () => part.Root.visible, () => make(pictures.Finish(assets) ?? throw new InvalidOperationException("its pictures are missing")), failed);

    /// <summary>A notice whose dialog stands empty in the field. Its canvas is made, and its atlases are read, when it shows; some time
    /// after it is gone both go too.</summary>
    sealed class FieldNotice(MovieDialog dialog, NativeHudPart part, Func<bool> shows, Action add)
    {
        const long StaysMs = 10_000;        // the next talk or reward often comes right behind the last
        long goneAt = -1;
        bool there;

        public void Start() => part.OnceShown(shows, Add);

        void Add()
        {
            (there, goneAt) = (true, -1);
            add();
        }

        /// <summary>False when its dialog is gone.</summary>
        public bool Tick(long now)
        {
            if (!IsInstanceValid(dialog) || dialog.Released) return false;
            if (!there) return true;
            if (shows()) goneAt = -1;
            else if (goneAt < 0) goneAt = now;
            else if (now - goneAt > StaysMs)
            {
                there = false;
                dialog.View.RemoveNative(part.Root);
                Start();
            }
            return true;
        }
    }

    readonly List<FieldNotice> fieldNotices = [];

    void AddNotice<T>(MovieDialog dialog, NativeHudPart part, Func<bool> shows, Func<T> make, Action<string> failed = null) where T : Native.NativeWindowCanvas
    {
        var notice = new FieldNotice(dialog, part, shows, () => dialog.View.AddNative(part.Root, make, failed));
        fieldNotices.Add(notice);
        notice.Start();
    }

    void TickFieldNotices()
    {
        if (fieldNotices.Count == 0) return;
        long now = System.Environment.TickCount64;
        for (int i = fieldNotices.Count - 1; i >= 0; i--) if (!fieldNotices[i].Tick(now)) fieldNotices.RemoveAt(i);
    }

    (float By, Vector2I Screen) fameFit;
    /// <summary>The banner's motion, and its size on a phone: as large as its words can be read, and no larger than the screen holds. One that
    /// comes in a cut scene is played after it.</summary>
    void TickFameNotify()
    {
        if (FameNotify?.Native is not { } part || fameNotifyMovie is not { Released: false } m) { fameFit = default; return; }
        part.Step(ViewShown(m));
        if (fameNotifyMovie != m) return;       // that was its last frame
        ShowAsLarge(m, ref fameFit, NativeFameNotify.Letters, NativeFameNotify.Down, NativeFameNotify.Lowest);
    }

    /// <summary>On a phone a banner is as large as its words can be read, around its place on the screen, and no larger than the screen
    /// holds. Gives how much larger that is.</summary>
    /// <param name="letters">The height of its letters in the movie.</param>
    /// <param name="down">Its middle, of the screen's height.</param>
    /// <param name="reach">How far it reaches from there, up or down.</param>
    float ShowAsLarge(MovieDialog m, ref (float By, Vector2I Screen) fit, double letters, double down, double reach)
    {
        var screen = ScreenMode.PixelSize(GetWindow());
        float by = PhoneHelps ? Math.Clamp(PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth).Small / (float)letters, 1, Math.Max(1, screen.Y / 2f / (float)reach)) : 1;
        if ((by, screen) == fit) return by;
        fit = (by, screen);
        m.FitTo(by == 1 ? null : new FitPlace(by, screen.X / 2f * (1 - by), screen.Y * (float)down * (1 - by)));
        return by;
    }
}
