using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Tables;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part offer</c>: the offer that comes by itself while the player goes on, beside the compact controls. For both hands,
/// as a phone's card, as a computer's window and as the original window, it stands further from each button of a fight and from the stick than a thumb
/// reaches, also with a fight going on; it does not cover the own character and does not come under a finger that is down, and with a window over the whole screen it waits.</summary>
public partial class TouchHudDriver
{
    /// <summary>What a thumb covers beside the button it is on: the least size of anything a finger is to hit.</summary>
    const float ThumbMm = 7f;

    static readonly string[] TheOffer = { "smartRecommendNotifyMovie" };

    Rect2? OfferBox() => Shows(TheOffer[0]) is not { } shown ? null
        : Get("phoneOffer") is PhoneOfferWindow { Offer.Box: { Empty: false } b } ? new Rect2(b.X, b.Y, b.W, b.H) : shown;

    /// <summary>What of a fight is nearer to a box than a thumb's reach, with the distance in millimetres.</summary>
    string Near(Rect2 r)
    {
        var all = Enumerable.Range((int)TouchButton.Slot1, TouchButton.Cancel - TouchButton.Slot1).Select(b => (TouchButton)b).Where(b => layout.Radius(b) > 0f)
            .Select(b => (b.ToString(), new Vector2(layout.X(b), layout.Y(b)), layout.Radius(b))).Append(("Stick", new Vector2(layout.StickX, layout.StickY), layout.StickRadius));
        return string.Join(", ", all.Where(p => Meets(r, p.Item2, p.Item3 + ThumbMm * layout.PxPerMm - 1f))
            .Select(p => $"{p.Item1} {(p.Item2.DistanceTo(p.Item2.Clamp(r.Position, r.End)) - p.Item3) / layout.PxPerMm:0.0} mm"));
    }

    void OfferClear(string when, Rect2 r)
    {
        Clear(when, r);
        string near = Near(r);
        Check(near == "", $"{when}: the offer at {r} is in a thumb's reach of {near}");
        // the camera looks at the own character: its head and feet are about the middle of the screen
        var screen = GetViewport().GetVisibleRect().Size;
        var figure = new Rect2(screen.X * .5f - screen.Y * .04f, screen.Y * .43f, screen.Y * .08f, screen.Y * .11f);
        Check(!r.Intersects(figure), $"{when}: the offer at {r} covers the own character at {figure}");
    }

    void OfferGoes()
    {
        if (Get("smartRecommendNotify") is SmartRecommendNotifyDialogController { IsClosed: false } c) c.CloseAtOnce();
    }

    IEnumerator<int> Offer()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        Buffs(9, 3);
        GiveMembers(4);
        GiveList(mission: false);
        yield return Settle();
        var windows = Settings.TouchWindows;
        var model = (UiModel)Get("hudModel");
        var item = new SmartRecommendItem(1, model.Tables.Vip.BenefitItems[0].ItemId, 1, 5, "Potions for a long fight", "Five potions at once", "Look", 0, 100, 0, 1, 0);
        foreach (var (left, phone, original) in new[] { (false, true, false), (true, true, false), (false, false, false), (true, false, false), (false, false, true) })
        {
            Settings.TouchLeftHanded = left;
            Settings.TouchWindows = phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
            string hand = $"offer-{(left ? "left" : "right")}{(original ? "-original" : phone ? "" : "-window")}";
            hud.OriginalWindowsScripted(original);
            yield return Settle(6000);      // no news is left on the strip
            hud.OpenSmartRecommendNotifyItem(item);
            Check(OfferBox() == null || Near(OfferBox()!.Value) == "", $"{hand}: it opens in a thumb's reach of {Near(OfferBox() ?? default)}");
            yield return Settle(1500);
            var first = OfferBox();
            Check(first != null, $"{hand}: the offer does not show");
            if (first is not { } stood) continue;
            OfferClear(hand, stood);
            Shot(hand);
            yield return 1;
            OfferGoes();
            yield return Settle(500);

            // where it stood a finger is down now, and the thumb of a fight on the stick
            Finger(0, new(layout.StickX, layout.StickY), true);
            Finger(1, stood.GetCenter(), true);
            yield return 6;
            hud.OpenSmartRecommendNotifyItem(item);
            for (int i = 0; i < 40; i++)
            {
                yield return 2;
                if (OfferBox() is not { } now) continue;
                if (!now.HasPoint(stood.GetCenter())) continue;
                Check(false, $"{hand}: it comes at {now} under the finger at {stood.GetCenter()}");
                break;
            }
            Shot(hand + "-finger");
            yield return 1;
            Finger(1, stood.GetCenter(), false);
            Finger(0, new(layout.StickX, layout.StickY), false);
            yield return Settle(1500);
            Check(OfferBox() != null, $"{hand}: it does not come after the finger");
            if (OfferBox() is { } after) OfferClear(hand + "-after", after);

            // a fight begins while it stands there
            MakeBoss();
            Cast();
            yield return Settle(2500);
            if (OfferBox() is { } fight) OfferClear(hand + "-fight", fight);
            else Check(false, $"{hand}: the fight takes the offer away");
            Shot(hand + "-fight");
            yield return 1;
            OfferGoes();
            yield return Settle(500);
            if (!phone) continue;

            // a window over the whole screen: it waits behind that
            hud.OpenSmartRecommendBilling(item);
            yield return Settle(800);
            Check(PhoneWindows.Covers, $"{hand}: the bill covers no screen");
            hud.OpenSmartRecommendNotifyItem(item);
            yield return Settle(800);
            Check(OfferBox() == null, $"{hand}: it comes over a window of the whole screen");
            if (Get("smartRecommendBilling") is SmartRecommendBillingDialogController bill) bill.CloseAtOnce();
            yield return Settle(1500);
            Check(OfferBox() != null, $"{hand}: it does not come after the window");
            // what is bought from a bill takes its own offer away, whether that stands there or waits, and no other
            var other = item with { Code = 2 };
            hud.OpenSmartRecommendNotifyItem(other);
            yield return Settle(800);
            Call("SmartRecommendBought", item);
            yield return Settle(800);
            Check(OfferBox() != null, $"{hand}: what was bought takes the offer of something else away");
            Call("SmartRecommendBought", other);
            yield return Settle(800);
            Check(OfferBox() == null, $"{hand}: the offer stays after it was bought");
            hud.OpenSmartRecommendBilling(item);
            yield return Settle(800);
            hud.OpenSmartRecommendNotifyItem(item);
            yield return 2;
            Call("SmartRecommendBought", item);
            (Get("smartRecommendBilling") as SmartRecommendBillingDialogController)?.CloseAtOnce();
            yield return Settle(1500);
            Check(OfferBox() == null, $"{hand}: an offer that waited comes after it was bought");
            hud.OpenSmartRecommendNotifyItem(item);
            yield return Settle(1500);
            // and a tap on its button opens the bill
            if (Get("phoneOffer") is PhoneOfferWindow page && page.Offer.Parts.FirstOrDefault(p => p.Name == "buy") is { } buy)
            {
                foreach (int w in Tap(new Vector2(buy.Box.X + buy.Box.W * .5f, buy.Box.Y + buy.Box.H * .5f))) yield return w;
                yield return Settle(500);
                Check(Get("smartRecommendBilling") is SmartRecommendBillingDialogController { IsClosed: false }, $"{hand}: a tap on its button opens no bill");
                (Get("smartRecommendBilling") as SmartRecommendBillingDialogController)?.CloseAtOnce();
            }
            else Check(false, $"{hand}: the card has no button");
            OfferGoes();
            yield return Settle(500);
        }
        hud.OriginalWindowsScripted(false);
        (Settings.TouchWindows, Settings.TouchLeftHanded) = (windows, false);
    }
}
