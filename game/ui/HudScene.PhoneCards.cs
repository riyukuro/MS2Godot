using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>Where the small cards of a phone stand (<see cref="PhoneCardWindow"/>): clear of what the thumbs need, of the bars and of the other
/// windows for fingers, and beside the quests, the chat and the minimap where there is room for that.</summary>
public partial class HudScene
{
    readonly List<PhoneRect> cardTaken = new();
    /// <summary>What a finger taps, and what is mostly read, of the parts beside the fight's own.</summary>
    static readonly TouchHudPart[] cardPanels = [TouchHudPart.QuestStrip, TouchHudPart.Party, TouchHudPart.Quests, TouchHudPart.Minimap],
        cardSigns = [TouchHudPart.Buffs, TouchHudPart.ChatLine, TouchHudPart.Navigator];
    readonly SeenBox topBarSeen = new(), bossBarSeen = new(), minimapSeen = new();

    /// <summary>The card that is open now, the first one of several; null for none.</summary>
    PhoneCardWindow PhonePlayCard { get { foreach (var look in progressLooks) if (look.Page is PhoneCardWindow card) return card; return null; } }
    Rect2 PhonePlayCardBox => PhonePlayCard is { Stands: { Empty: false } box } ? Of(box) : default;

    /// <summary>Per frame: a card is only placed anew when something moved.</summary>
    void TickPhoneCards()
    {
        foreach (var look in progressLooks)
        {
            if (look.Page is not PhoneCardWindow card) continue;
            look.Shown().Raise(Ms2.Ui.CommonDepth.Dialog - 1);     // under the pages: one that fills the screen covers it
            PlacePhoneCard(card);
        }
    }

    void PlacePhoneCard(PhoneCardWindow card)
    {
        var m = card.M;
        cardTaken.Clear();
        // the windows for fingers that leave the field in view, and the cards before this one
        bool before = true;
        foreach (var look in progressLooks)
        {
            if (look.Page is not { } page) continue;
            if (page == card) { before = false; continue; }
            if (page is PhoneCardWindow other) { if (before && !other.Stands.Empty) cardTaken.Add(other.Stands); }
            else if (!page.Dims && !page.Touched.Empty) cardTaken.Add(page.Touched);
        }
        Take(PhoneRevivalBox);      // the revival's card, which keeps its own place
        int needed = cardTaken.Count;
        if (touchPlaced)
        {
            Take(touchMenuBox);
            float r = touchLayout.StickRadius;
            Take(new Rect2(touchLayout.StickX - r, touchLayout.StickY - r, 2 * r, 2 * r));
            for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
                if (touchLayout.Radius(b) is > 0f and var at) Take(new Rect2(touchLayout.X(b) - at, touchLayout.Y(b) - at, 2 * at, 2 * at));
            Take(TouchPlaceBox(TouchHudPart.BossBar));
            Take(TouchPlaceBox(TouchHudPart.StatBar));
            Take(TouchPlaceBox(TouchHudPart.CastBar));
            foreach (var part in cardPanels) Take(TouchPlaceBox(part));
            needed = cardTaken.Count;
            foreach (var part in cardSigns) Take(TouchPlaceBox(part));
        }
        else
        {
            // the desktop's HUD, as with a gamepad: its buttons at the upper edge and a boss's bar
            Take(topBarSeen.On(upperHud));
            Take(bossBarSeen.On(targetBar));
            needed = cardTaken.Count;
            Take(minimapSeen.On(minimap));
        }
        int top = System.Math.Max(m.SafeTop, Mathf.CeilToInt(Mathf.Max(FirstRunScaleBanner.Bottom, UpdateNoticeBanner.Bottom))) + m.Gap;
        card.Place(new PhoneRect(m.SafeLeft + m.Gap, top, m.SafeRight - m.SafeLeft - 2 * m.Gap, m.SafeBottom - m.Gap - top), cardTaken, needed);

        void Take(Rect2 box) { if (box.Size.X > 0f && box.Size.Y > 0f) cardTaken.Add(Whole(box)); }
    }
}
