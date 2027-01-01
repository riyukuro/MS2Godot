using System;
using System.Collections.Generic;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The guide's lines, tip and arrows drawn by the engine in place of their movie, and when the movie is shown instead: with the
/// option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt guideArt;
    Task<Native.NativeWindowArt> guideArtStarted;
    bool guideArtBroken;

    /// <summary>The pictures are flattened on a worker while the rest of the display is made.</summary>
    void PrepareGuideArt()
    {
        if (!Settings.OriginalInventory && assets != null && !guideArtBroken && guideArt == null)
            guideArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.GuideCanvas.Movie, Native.GuideCanvas.Ask);
    }

    Native.NativeWindowArt GuideArt() =>
        PartArt(ref guideArt, ref guideArtStarted, ref guideArtBroken, Native.GuideCanvas.Movie, Native.GuideCanvas.Ask, "guide");

    MovieDialog NewGuideEvent()
    {
        // the HUD's model: the key table (the bindings a key token names, CKeyTable::GetActionKeyName, uiguideeventarrow.cpp:389-460)
        // and the own player's name (ReplaceValueWords); a model of its own had the empty key table, so each keyAction key drew blank
        var window = ScreenMode.PixelSize(GetWindow());
        if (GuideArt() == null) return new MovieDialog(assets, GuideEvent, hudModel, window);
        var dialog = new MovieDialog(assets, GuideEvent, hudModel, window, native: NativeGuide.NewHost(GuideEvent));
        if (GuideEvent.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.GuideCanvas(part, assets, guideArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref guideArt, ref guideArtBroken, "guide", what);
            if (IsInsideTree()) ShowGuideEvent();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: what the guide shows comes again in the other form.</summary>
    void ShowGuideEvent()
    {
        if (guideEvent == null || !IsInstanceValid(guideEvent)) return;
        if (GuideArt() != null == (GuideEvent.PartHost != null)) return;
        guideEvent = guideEvent.ReplacedBy(NewGuideEvent);
        GuideEvent.ShowAgain();
        guideSeen = 0;
    }

    // ---- a phone. Port extension, not in the client: the tutorial's band is as wide as a PC's screen, and its lines and tips lie where
    // a phone has the stick, the skills and the chat. There they stand at the upper edge, clear of all the player holds.

    /// <summary>The widths a line's rows are tried at, in its own units: the widest one that has room makes the lowest pane.</summary>
    static readonly double[] GuideRows = [900, 680, 500, 380];
    const float GuideLineLetter = 30, GuideTipLetter = 22, GuideBalloonLetter = 24;
    /// <summary>How much smaller a line may get before its rows are broken once more.</summary>
    const float GuideSmaller = .95f;

    readonly List<FitBox> guideTaken = [];
    long guideSeen;
    int lineTurn = -1, tipTurn = -1, guideScreen;
    double lineRows;
    FitPlace lineAt, tipAt;

    void TickPhoneGuide()
    {
        if (GuideEvent?.Native is not { Any: true } part || guideEvent is not { View: not null, Released: false } m) { guideSeen = 0; return; }
        if (!PhoneHelps)
        {
            part.Phone = false;
            guideSeen = 0;
            return;
        }
        part.Phone = true;
        TakePhoneHelpRoom();
        if (m.Host.Entity is not AsDisplayObject e) return;
        var stage = m.View.GetGlobalTransformWithCanvas();
        var (x0, y0) = e.LocalToGlobal(0, 0);
        var (x1, y1) = e.LocalToGlobal(1, 0);
        var origin = stage * new Vector2((float)x0, (float)y0);
        float unit = (stage * new Vector2((float)x1, (float)y1)).X - origin.X;
        if (unit <= 0f) return;
        long now = Seen();
        if (now == guideSeen) return;

        var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        float gap = metrics.Gap;
        var area = new FitBox(metrics.SafeLeft + gap, metrics.SafeTop + gap, metrics.SafeRight - metrics.SafeLeft - 2 * gap, metrics.SafeBottom - metrics.SafeTop - 2 * gap);
        int screen = HashCode.Combine(PhoneUi.ScreenOf(GetWindow()).Layout, Settings.TextSize, area.W, area.H);
        guideTaken.Clear();
        guideTaken.AddRange(helpTaken);
        Take(SmallTalkBox);
        foreach (var box in sideTalkBoxes) Take(box);
        for (var timer = PhoneTop.Clock; timer <= PhoneTop.Prize; timer++) Take(PhoneTimerBox(timer));
        FitPlace line = default, tip = default;
        if (part.Shown != null)
        {
            float most = metrics.Least / GuideLineLetter;
            FitPlace? at = null;
            FitBox own = default;
            if (part.Shown.Turn == lineTurn && Stands(own = Of(part.LineBox(lineRows, metrics.Tap / most)), lineAt)) at = lineAt;
            else foreach (double rows in GuideRows)
            {
                own = Of(part.LineBox(lineRows = rows, metrics.Tap / most));
                if ((at = WindowFit.Upper(own, area, guideTaken, gap, most, most * GuideSmaller)) != null) break;
            }
            line = at ?? WindowFit.Clear(own, area, guideTaken, gap, most) ?? WindowFit.One(own, own, area, most);
            (lineTurn, lineAt) = (part.Shown.Turn, line);
            var lies = line.Of(own);
            Take(new Rect2(lies.X, lies.Y, lies.W, lies.H));
        }
        if (part.ShownTip != null)
        {
            var own = Of(part.TipBox);
            float most = metrics.Least / GuideTipLetter;
            tip = part.ShownTip.Turn == tipTurn && Stands(own, tipAt) ? tipAt
                : WindowFit.Upper(own, area, guideTaken, gap, most, metrics.Tap / (float)NativeGuide.PhoneClosePress.H)
                ?? WindowFit.Clear(own, area, guideTaken, gap, most) ?? WindowFit.One(own, own, area, most);
            (tipTurn, tipAt) = (part.ShownTip.Turn, tip);
        }
        part.SeatAt(To(line), To(tip), Math.Max(1, metrics.Least / GuideBalloonLetter / unit));
        guideScreen = screen;
        guideSeen = Seen();

        (double, double, double) To(FitPlace at) => ((at.X - origin.X) / unit, (at.Y - origin.Y) / unit, at.Scale / unit);
        static FitBox Of(RectD box) => new((float)box.X, (float)box.Y, (float)box.W, (float)box.H);
        // it does not jump from under a finger because something beside it has gone: it moves when something comes where it stands
        bool Stands(FitBox own, FitPlace at)
        {
            var b = at.Of(own);
            if (screen != guideScreen || b.X < area.X || b.Y < area.Y || b.X + b.W > area.X + area.W + 1 || b.Y + b.H > area.Y + area.H + 1) return false;
            foreach (var o in guideTaken) if (b.X < o.X + o.W && o.X < b.X + b.W && b.Y < o.Y + o.H && o.Y < b.Y + b.H) return false;
            return true;
        }
        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) guideTaken.Add(new FitBox(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y)); }

        long Seen()
        {
            var seen = new HashCode();
            seen.Add(helpRooms);
            seen.Add(origin);
            seen.Add(unit);
            seen.Add(PhoneUi.ScreenOf(GetWindow()).Layout);
            seen.Add(Settings.TextSize);
            seen.Add(SmallTalkBox);
            foreach (var box in sideTalkBoxes) seen.Add(box);
            for (var timer = PhoneTop.Clock; timer <= PhoneTop.Prize; timer++) seen.Add(PhoneTimerBox(timer));
            seen.Add(part.Shown?.Turn ?? 0);
            seen.Add(part.ShownTip?.Turn ?? 0);
            return (uint)seen.ToHashCode() | 1L << 40;
        }
    }
}
