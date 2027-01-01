using System.Collections.Generic;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>
/// Port extension, not in the client: where the offer that comes by itself stands beside the controls for fingers. The client's place is
/// the lower right corner, where the buttons of a fight are, and one of its buttons spends merets: it stands clear of the buttons and the
/// stick by a thumb's reach, never comes under a finger that is down, and waits while there is no such place.
/// </summary>
public partial class HudScene
{
    /// <summary>The offer that has no place yet.</summary>
    SmartRecommendItem offerWaits;
    /// <summary>What it takes of the screen beside the controls for fingers, empty while there is none.</summary>
    Rect2 offerBox;
    FitPlace offerAt;
    PhoneMetrics offerSizes;
    (PhoneScreen, int) offerSizesOf;
    ((PhoneScreen, int), bool Page) offerSeen;
    readonly List<FitBox> offerTaken = [], offerTry = [];
    // how much of the list a place is clear of: the controls, the bars of a fight and the cards; all
    readonly int[] offerCounts = new int[2];
    int offerLevel;

    const float OfferSmall = .6f;

    /// <summary>Where the own character stands in the picture, the camera looks at it: in parts of the screen's height from its middle.</summary>
    static readonly Rect2 OfferFigure = new(-.06f, -.09f, .12f, .16f);

    /// <summary>What it is to be as large as, the first that finds a place: at the size it has, then narrow (a page only),
    /// beside less. Over the controls or the bars of a fight it has none, it waits.</summary>
    static readonly (int Level, bool Narrow)[] OfferTries = [(1, false), (1, true), (0, false), (0, true)];

    /// <summary>Per frame while an offer is shown or waits, and when one comes.</summary>
    void PlaceOffer()
    {
        bool open = SmartRecommendNotifyOpen;
        if (!open && offerWaits == null) return;
        if (!touchPlaced)
        {
            offerBox = default;
            if (!open) { ShowWaitingOffer(); return; }
            if (phoneOffer is { } card) card.PutAtFoot((int)FreeAbove(PhoneUi.ScreenOf(GetWindow()), 0).Floor - card.Kit.M.Gap);
            else if (smartRecommendNotifyMovie.PlacedByOwner)
            {
                smartRecommendNotifyMovie.PlacedByOwner = false;
                smartRecommendNotifyMovie.FitTo(null);
            }
            return;
        }
        if (PhoneWindows.Covers || !open && touchOpen != TouchOpen.None) return;
        bool page = open ? phoneOffer != null : PagesFor(OfferLook());
        var now = (PhoneUi.ScreenOf(GetWindow()), Settings.TextSize);
        if (offerSizes == null || offerSizesOf != now) (offerSizes, offerSizesOf) = (PhoneUi.MetricsFor(GetWindow(), PhoneOfferWindow.LayoutWidth), now);
        var m = offerSizes;
        TakeOfferRoom(m);
        var seen = (now, page);
        if (open && offerBox.Size.X > 0f && seen == offerSeen && OfferStays()) { PutOffer(); return; }
        if (open && offerBox.Size.X > 0f && FingerOn(offerBox)) return;
        var found = FindOfferPlace(m, page);
        if (found == OfferPlace.FingerInTheWay) return;
        if (found == OfferPlace.None)
        {
            offerBox = default;
            if (!open) return;
            offerWaits = smartRecommendNotify.Item;
            smartRecommendNotify.CloseAtOnce();
            return;
        }
        offerSeen = seen;
        if (open) PutOffer(); else ShowWaitingOffer();
    }

    void ShowWaitingOffer()
    {
        var item = offerWaits;
        offerWaits = null;
        ShowOffer(item);
        if (touchPlaced && SmartRecommendNotifyOpen) PutOffer();
    }

    void PutOffer()
    {
        if (phoneOffer is { } page) { page.PutAt(Whole(offerBox)); return; }
        if (smartRecommendNotifyMovie is not { Released: false } m || m.Host?.Entity is not Ms2.Avm2.Flash.AsDisplayObject at) return;
        float s = offerAt.Scale;
        m.PlacedByOwner = true;
        // the movie's own figure stands out above its corner, the drawn window begins with it
        m.FitTo(new FitPlace(s, offerBox.Position.X - (float)at.x * s, offerBox.Position.Y - (float)(at.y - (m.IsNative ? 0 : OfferWindow.Over)) * s));
    }

    void TakeOfferRoom(PhoneMetrics m)
    {
        offerTaken.Clear();
        float reach = m.Tap;
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (touchLayout.Radius(b) is > 0f and var r) Round(touchLayout.X(b), touchLayout.Y(b), r);
        if (touchLayout.IsCompact)
            for (int i = 0; i < touchLayout.PageCount; i++) { var (x, y, r) = touchLayout.Dot(i); Round(x, y, r); }
        Round(touchLayout.StickX, touchLayout.StickY, touchLayout.StickRadius);
        Take(touchMenuBox);
        Take(TouchPlaceBox(TouchHudPart.Minimap));
        Take(new Rect2(new Vector2(m.Screen.Width, m.Screen.Height) * .5f + OfferFigure.Position * m.Screen.Height, OfferFigure.Size * m.Screen.Height));
        for (int i = 0; i < PhoneCardBoxes; i++) if (i != OfferCard) Take(PhoneCardBox(i));
        foreach (var look in progressLooks)
            if (look.Page is { Dims: false } other && other != phoneOffer && !other.Touched.Empty) Take(Of(other.Touched));
        Take(PhoneFurnitureBox);
        Take(LabConsoleBox);
        Take(new Rect2((float)portalBox.X, (float)portalBox.Y, (float)portalBox.W, (float)portalBox.H));
        Take(TouchPlaceBox(TouchHudPart.BossBar));
        Take(TouchPlaceBox(TouchHudPart.StatBar));
        Take(TouchPlaceBox(TouchHudPart.CastBar));
        Take(fightBarsBox);
        offerCounts[0] = offerTaken.Count;
        foreach (var part in BesideNotices) Take(TouchPlaceBox(part));
        Take(TouchPlaceBox(TouchHudPart.Buffs));
        Take(TouchPlaceBox(TouchHudPart.Debuffs));
        Take(TouchPlaceBox(TouchHudPart.Meter));
        Take(TouchPlaceBox(TouchHudPart.OwnMeter));
        Take(SmallTalkBox);
        foreach (var box in sideTalkBoxes) Take(box);
        offerCounts[1] = offerTaken.Count;

        void Round(float x, float y, float r)
        {
            if (r > 0f) offerTaken.Add(new FitBox(x - r - reach, y - r - reach, 2 * (r + reach), 2 * (r + reach)));
        }
        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) offerTaken.Add(new FitBox(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y)); }
    }

    /// <summary>Nothing of what its place was clear of lies on it now.</summary>
    bool OfferStays()
    {
        const float Even = .5f;
        for (int i = 0; i < offerCounts[offerLevel]; i++)
        {
            var t = offerTaken[i];
            if (offerBox.Position.X < t.Right - Even && t.X + Even < offerBox.End.X && offerBox.Position.Y < t.Bottom - Even && t.Y + Even < offerBox.End.Y) return false;
        }
        return true;
    }

    OfferPlace FindOfferPlace(PhoneMetrics m, bool page)
    {
        float gap = m.Gap, top = Mathf.Max(m.SafeTop, Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom)) + gap;
        var area = new FitBox(m.SafeLeft + gap, top, m.SafeRight - m.SafeLeft - 2 * gap, m.SafeBottom - gap - top);
        foreach (var (level, narrow) in OfferTries)
        {
            offerTry.Clear();
            for (int i = 0; i < offerCounts[level]; i++) offerTry.Add(offerTaken[i]);
            FitBox own;
            float most = 1f, least = 1f;
            if (page)
            {
                var (w, h) = PhoneOfferWindow.SizeOn(m, narrow);
                own = new FitBox(0, 0, w, h);
            }
            else
            {
                own = new FitBox(0, 0, (float)OfferWindow.W, (float)(OfferWindow.Over + OfferWindow.H));
                (most, least) = (u, u * OfferSmall);
            }
            if (own.W * least > area.W || own.H * least > area.H) continue;
            if (Fit() is not { } p) continue;
            // a finger in the way is gone soon, what is worse than this place stays
            bool fingers = false;
            for (int f = 0; f < TouchFingers; f++)
                if (FingerDown(f)) { offerTry.Add(new FitBox(fingersAt[f].X - m.Tap, fingersAt[f].Y - m.Tap, 2 * m.Tap, 2 * m.Tap)); fingers = true; }
            if (fingers)
            {
                if (Fit() is not { } beside) return OfferPlace.FingerInTheWay;
                p = beside;
            }
            (offerAt, offerLevel) = (p, level);
            offerBox = new Rect2(p.X, p.Y, own.W * p.Scale, own.H * p.Scale);
            return OfferPlace.Found;

            FitPlace? Fit()
            {
                if (WindowFit.Upper(own, area, offerTry, gap, most, least) is { } upper) return upper;
                return WindowFit.Clear(own, area, offerTry, gap, most) is { } side && side.Scale >= least * .999f ? side : null;
            }
        }
        return OfferPlace.None;
    }

    enum OfferPlace { None, FingerInTheWay, Found }

    bool FingerDown(int f) => ((touchDown | pinchDown) & 1u << f) != 0;

    bool FingerOn(Rect2 box)
    {
        for (int f = 0; f < TouchFingers; f++) if (FingerDown(f) && box.HasPoint(fingersAt[f])) return true;
        return false;
    }
}
