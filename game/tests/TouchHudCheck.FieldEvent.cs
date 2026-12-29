using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part field-event</c>: what a field event brings beside the compact controls while the chat is closed. Its entrance
/// (one, two and three buttons) stands clear of the round buttons and of each other part for both hands, and so does an NPC's
/// side talk (for the left hand where the screen is wide enough). On a phone the entrance and the card of a play window stand beside each other too.</summary>
public partial class TouchHudDriver
{
    byte fieldEvents;

    IEnumerator<int> FieldEvent()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        Buffs(9, 3);
        GiveMembers(4);
        GiveList(mission: false);
        yield return Settle();
        Check(Get("compactOn") is true, "the quests and the party are no panel");
        var windows = Settings.TouchWindows;
        // as a phone has it, and once with a computer's windows beside the buttons: this computer has no touch screen
        foreach (var (left, phone) in new[] { (false, true), (true, true), (false, false) })
        {
            Settings.TouchLeftHanded = left;
            Settings.TouchWindows = phone ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
            string hand = left ? "left" : phone ? "right" : "window";
            Panel?.OpenList(false);
            yield return Settle(6000);      // no news is left on the strip
            foreach (int buttons in new[] { 1, 2, 3 })
            {
                string when = $"{hand}-entrance{buttons}";
                var portal = (GlobalPortalController)Call("GlobalPortal");
                portal.RetryDelay = () => 0;
                portal.OnPacket(new GlobalPortalPacket.Notice(++fieldEvents, 1, "s_massive_event_name_oxquiz", "", "s_massive_event_name_oxquiz",
                    buttons > 1 ? "s_massive_event_name_oxquiz" : "", buttons > 2 ? "s_massive_event_name_oxquiz" : ""));
                // from its first frame: it may not stand over a button while it opens. The movie's opening springs past its own box
                // for a few frames, a tenth of a second
                bool seen = false;
                ulong since = 0;
                string crossed = null;
                for (ulong end = Time.GetTicksMsec() + 1500; Time.GetTicksMsec() < end;)
                {
                    yield return 1;
                    if (Shows("globalPortalMovie") is not { } r) continue;
                    seen = true;
                    if (On(r, buttonsOnly: true) is not { Length: > 0 } b) since = 0;
                    else if (since == 0) since = Time.GetTicksMsec();
                    else if (Time.GetTicksMsec() - since > 200) crossed ??= $"{b} at {r}";
                }
                Check(seen, $"{when}: the entrance does not show");
                Check(crossed == null, $"{when}: while it opens the entrance lies on {crossed}");
                if (Shows("globalPortalMovie") is { } box)
                {
                    Clear(when, box);
                    if (phone && !Settings.OriginalInventory)
                        Check(Get("portalBox") is RectD { W: > 0 } card && box.Position.DistanceTo(new((float)card.X, (float)card.Y)) < 2f && Mathf.Abs(box.Size.Y - (float)card.H) < 2f, $"{when}: the phone's card is at {box}, not where {Get("portalBox")} says");
                }
                Shot("field-event-" + when);
                yield return 1;
                portal.OnPacket(new GlobalPortalPacket.End());
                yield return Settle(800);
                Check(Shows("globalPortalMovie") == null, $"{when}: the entrance stays");
            }
            if (phone && !Settings.OriginalInventory)
            {
                // a play window's card over the field and the entrance, whichever comes first
                Entrance();
                yield return Settle(1500);
                hud.OpenSystemShopDialog(4);
                yield return Settle(800);
                Apart($"{hand}: the card came to the entrance");
                Shot($"field-event-{hand}-card-second");
                yield return 1;
                Tell(new GlobalPortalPacket.End());
                yield return Settle(800);
                Entrance();
                yield return Settle(1500);
                Apart($"{hand}: the entrance came to the card");
                Shot($"field-event-{hand}-card-first");
                yield return 1;
                Tell(new GlobalPortalPacket.End());
                hud.CloseSystemShopDialog();
                yield return Settle(800);

                void Tell(GlobalPortalPacket p) => ((GlobalPortalController)Call("GlobalPortal")).OnPacket(p);
                void Entrance() => Tell(new GlobalPortalPacket.Notice(++fieldEvents, 1, "s_massive_event_name_oxquiz", "", "s_massive_event_name_oxquiz", "s_massive_event_name_oxquiz", "s_massive_event_name_oxquiz"));
                void Apart(string when)
                {
                    var its = Get("portalBox") is RectD e ? new Rect2((float)e.X, (float)e.Y, (float)e.W, (float)e.H) : default;
                    var card = (Rect2)typeof(HudScene).GetProperty("PhonePlayCardBox", Private)!.GetValue(hud)!;
                    Say($"{when}: entrance {its}, card {card}");
                    Check(its.HasArea() && card.HasArea() && !its.Intersects(card), $"{when}: the entrance {its} and the card {card} do not both stand free");
                    if (its.HasArea()) Clear(when, its);
                    if (card.HasArea()) Clear(when, card);
                }
            }
            if (phone)
            {
                string when = $"{hand}-sidetalk";
                Say($"{when}: places popup {PlaceBox(TouchHudPart.SidePopup)}, quests {PlaceBox(TouchHudPart.QuestStrip)}, menu {MenuBox}");
                ((SidePopupTalkController)Get("sidePopup")).ShowPopup(new SidePopupTalkParam(4, "", "Neirin_normal", 3000, "", "", "A long line of the side popup that an NPC speaks, and a second sentence of the same length that comes after it, so that the words fill four lines."));
                Rect2 all = default;
                var on = new SortedDictionary<string, int>();
                var from = new Dictionary<string, ulong>();
                for (ulong end = Time.GetTicksMsec() + 5000; Time.GetTicksMsec() < end;)
                {
                    yield return 6;
                    if (Shows("sidePopupMovie") == null) continue;
                    var one = new SortedDictionary<string, int>();
                    var now = Drawn((MovieDialog)Get("sidePopupMovie"), one);
                    foreach (string gone in from.Keys.Where(k => !one.ContainsKey(k)).ToList()) from.Remove(gone);
                    foreach (var (k, v) in one)
                    {
                        if (from.TryAdd(k, Time.GetTicksMsec()) || Time.GetTicksMsec() - from[k] < 1000) continue;    // its opening sweeps wider
                        on[k] = Math.Max(v, on.GetValueOrDefault(k));
                    }
                    if (now.Size.X > all.Size.X && now.Size.X > 200f) Shot("field-event-" + when);
                    all = all.HasArea() ? now.HasArea() ? all.Merge(now) : all : now;
                }
                Check(all.Size.X > 200f, $"{when}: the side talk does not show");
                string under = string.Join(", ", on.Select(o => $"{o.Key} ({o.Value})"));
                Say($"{when}: {all.Position.X:0} {all.Position.Y:0} {all.Size.X:0} {all.Size.Y:0}: {(under == "" ? "clear" : under)}");
                // a left-handed player's opens at the other edge, which a short screen has no room at
                if (!left || layout.Width > 2 * layout.Height) Check(under == "", $"{when}: the side talk lies on {under}");
                yield return Settle(6000);
            }
        }
        Settings.TouchWindows = windows;
    }

    /// <summary>The npc's words at the side, drawn without a movie: the boxes they take on a phone. None while the movie shows them.</summary>
    Rect2? SideTalkBox()
    {
        if (((SidePopupTalkController)Get("sidePopup"))?.Native is null) return null;
        Rect2 all = default;
        foreach (var b in (Rect2[])Get("sideTalkBoxes")) if (b.HasArea()) all = all.HasArea() ? all.Merge(b) : b;
        return all;
    }

    Rect2? Shows(string movie) => movie == "sidePopupMovie" && SideTalkBox() is { } talk
        ? talk.HasArea() && Get(movie) is MovieDialog at && IsInstanceValid(at) && !at.Released && ViewShown(at) ? talk : null
        : Get(movie) is MovieDialog m && IsInstanceValid(m) && !m.Released && ViewShown(m)
        && m.Host?.Entity is AsDisplayObject { EffectivelyVisible: true } e && OnScreen(m, e) is { Size: { X: > 1f, Y: > 1f } } r ? r : null;

    /// <summary>What of the open side talk is to be seen, in the movie's units from the window's left edge: the picture and the
    /// bubble. Its shapes reach further, to 735, but only with the clear edge of the picture's light.</summary>
    const float SideTalkSeen = 600f;

    /// <summary>The box round the shapes a movie draws in the window, and what the part to be seen lies on with the most points.</summary>
    Rect2 Drawn(MovieDialog m, SortedDictionary<string, int> on)
    {
        Rect2 box = default;
        var now = new Dictionary<string, int>();
        float scale = Mathf.Abs(m.View.GetGlobalTransformWithCanvas().Scale.X), from = (float)(double)Get("touchPopupAcross") * scale, seen = from + SideTalkSeen * scale;
        var talk = SideTalkBox();
        if (talk is { } whole) (from, seen) = (whole.Position.X, whole.End.X);
        for (float y = 4f; y < layout.Height; y += 8f)
            for (float x = 4f; x < layout.Width; x += 8f)
            {
                var at = new Vector2(x, y);
                if (!(talk?.HasPoint(at) ?? m.View.HitsShapesAt(at))) continue;
                var cell = new Rect2(at - new Vector2(4f, 4f), new Vector2(8f, 8f));
                box = box.HasArea() ? box.Merge(cell) : cell;
                if (x >= from && x < seen && On(new Rect2(at, new Vector2(1.5f, 1.5f)), buttonsOnly: false) is { Length: > 0 } name) now[name] = now.GetValueOrDefault(name) + 1;
            }
        foreach (var (name, n) in now) on[name] = Math.Max(n, on.GetValueOrDefault(name));
        return box;
    }

    void Clear(string when, Rect2 r)
    {
        string on = On(r, buttonsOnly: false);
        Say($"{when}: {r.Position.X:0} {r.Position.Y:0} {r.Size.X:0} {r.Size.Y:0}: {(on == "" ? "clear" : on)}");
        Check(on == "", $"{when}: {r} lies on {on}");
        Check(r.Position.X >= -3f && r.Position.Y >= -3f && r.End.X <= layout.Width + 3f && r.End.Y <= layout.Height + 3f, $"{when}: {r} leaves the window");
    }

    /// <summary>The names of what a box lies on.</summary>
    string On(Rect2 r, bool buttonsOnly)
    {
        var all = Enumerable.Range((int)TouchButton.Slot1, TouchButton.Cancel - TouchButton.Slot1).Select(b => (TouchButton)b)
            .Where(b => layout.Shown(b) && Meets(r, new Vector2(layout.X(b), layout.Y(b)), layout.Radius(b))).Select(b => b.ToString());
        if (!buttonsOnly)
        {
            var own = PanelBoxes().Select(b => ("Panel " + b.Name, b.Box)).Append(("Menu", MenuBox));
            foreach (var p in new[] { TouchHudPart.Minimap, TouchHudPart.Buffs, TouchHudPart.StatBar, TouchHudPart.BossBar, TouchHudPart.ChatLine })
                own = own.Append((p.ToString(), PlaceBox(p)));
            all = all.Concat(own.Where(o => o.Item2.HasArea() && o.Item2.Intersection(r) is { Size: { X: > 1f, Y: > 1f } }).Select(o => o.Item1));
        }
        return string.Join(", ", all);
    }
}
