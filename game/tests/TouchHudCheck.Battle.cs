using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part battle-cards</c>: the cards a battle against other players lays over the field (the ranking, the team score, a
/// guild battle's bar), each one alone, two at once, and with the revival's card and a trigger's clock that come in the middle of a
/// fight. For both hands none of them lies on a button, on another part or on another card, none of them leaves the window, and a
/// finger on any of them reaches the card and not the field behind it. Beside a dead player's revival not every screen has room for
/// both cards of a team battle, or for one in large letters: there a card may lie on the effects, which are only read, or stay away
/// until the revival's card is gone. Once more with the desktop's HUD, as a gamepad has it.</summary>
public partial class TouchHudDriver
{
    IEnumerator<int> BattleCards()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        Buffs(9, 3);
        GiveMembers(4);
        GiveList(mission: false);
        yield return Settle();
        Check(Get("compactOn") is true, "the quests and the party are no panel");
        var windows = Settings.TouchWindows;
        Settings.TouchWindows = TouchOptions.Mode.On;
        foreach (bool left in new[] { false, true })
        {
            Settings.TouchLeftHanded = left;
            string hand = left ? "left" : "right";
            Panel?.OpenList(false);
            yield return Settle(6000);      // no news is left on the strip
            foreach (string what in new[] { "ranking", "score", "guild", "ranking+score", "ranking+clock", "score+clock", "guild+clock", "ranking+revival", "ranking+score+revival", "guild+revival" })
            {
                string when = $"{hand}-{what}";
                var parts = what.Split('+');
                var open = parts.Select(Open).ToList();
                yield return Settle(1500);
                var cards = Cards();
                int battle = parts.Count(p => p is "ranking" or "score" or "guild");
                bool large = Settings.TextSize > 100, crowded = parts.Contains("revival") && (battle == 2 || large);
                Check(cards.Count == battle || crowded && (large || cards.Count == battle - 1), $"{when}: {cards.Count} cards stand, not {battle}");
                foreach (var box in cards)
                {
                    if (!crowded || On(box, buttonsOnly: false) != "Buffs") Clear(when, box);
                    Check(Call("PhoneCardAt", box.GetCenter()) is true, $"{when}: a finger on the card at {box} reaches the field");
                }
                if (parts.Contains("revival"))
                {
                    var its = (Rect2)typeof(HudScene).GetProperty("PhoneRevivalBox", Private)!.GetValue(hud)!;
                    Check(its.HasArea(), $"{when}: the revival's card does not stand");
                    cards.Add(its);
                }
                if (parts.Contains("clock"))
                {
                    var its = Shows("triggerTimerMovie") ?? default;
                    Check(its.HasArea(), $"{when}: the clock does not stand");
                    cards.Add(its);
                }
                for (int a = 0; a < cards.Count; a++)
                    for (int b = a + 1; b < cards.Count; b++)
                        Check(!cards[a].Intersects(cards[b]), $"{when}: {cards[a]} lies on {cards[b]}");
                Say($"{when}: {string.Join("  ", cards)}");
                Shot("battle-" + when);
                yield return 1;
                if (parts.Contains("revival"))
                {
                    hudDead = false;
                    open[^1].CloseAtOnce();
                    yield return Settle(600);
                    var back = Cards();
                    Check(back.Count == battle, $"{when}: {back.Count} cards stand after the revival, not {battle}");
                    foreach (var box in back) Clear(when + "-after", box);
                }
                foreach (var c in open) c.CloseAtOnce();
                yield return Settle(600);
                Check(Cards().Count == 0, $"{when}: a card stays");
            }
        }
        Settings.TouchLeftHanded = false;
        Settings.TouchMode = TouchOptions.Mode.Off;
        yield return Settle();
        var shown = new[] { "ranking", "score" }.Select(Open).ToList();
        yield return Settle(1500);
        var bar = Shows("upperHud") ?? default;
        var desk = Cards();
        Say($"desktop: bar {bar}, cards {string.Join("  ", desk)}");
        Check(bar.HasArea() && desk.Count == 2, "desktop: the bar or a card does not stand");
        foreach (var box in desk) Check(!box.Intersects(bar), $"desktop: the card at {box} lies on the bar at {bar}");
        Shot("battle-desktop");
        yield return 1;
        foreach (var c in shown) c.CloseAtOnce();
        Settings.TouchWindows = windows;

        UiController Open(string what)
        {
            switch (what)
            {
                case "ranking": return (UiController)Call("HostPvpRanking", PvpStock.RankingOf(PvpStock.Ranking(14)));
                case "score": return (UiController)Call("HostTeamScore", PvpStock.ScoreOf(PvpStock.Teams(5)));
                case "guild":
                    var field = new PvpStock.Battlefield();
                    Call("HostGuildTeam", field.C);
                    field.Round(1, 90);
                    return field.C;
                case "clock":
                    var timer = new WorldTimer();
                    timer.Set(0, 90_000, 0);
                    Call("OpenTriggerTimer", timer);
                    var clock = (TriggerTimerDialogController)Get("triggerTimer");
                    clock.ServerTick = static () => 1000;
                    return clock;
                default:
                    hudDead = true;
                    typeof(HudScene).GetField("ownPlayerDead", Private)!.SetValue(hud, (Func<bool>)(() => hudDead));
                    var c = new RevivalDialogController();
                    var e = c.Env;
                    var model = (UiModel)Get("hudModel");
                    e.FieldId = () => 2000001;
                    e.FieldName = id => model.Tables.MapName(id);
                    e.Field = () => new RevivalField(2000001, 1, false, false);
                    e.RevivalBlocked = e.HasCoupon = e.MeratRevivalOff = () => false;
                    e.MesoRevivalRemaining = () => 3;
                    e.Level = () => 60;
                    e.Meso = () => 10_000_000;
                    e.Send = static _ => { };
                    Call("ShowRevival", c);
                    return c;
            }
        }

        // read from the windows themselves, not from what the display says of them
        List<Rect2> Cards()
        {
            var all = new List<Rect2>();
            foreach (var look in (IEnumerable)Get("progressLooks"))
                if (look.GetType().GetProperty("Page")!.GetValue(look) is PhoneCardWindow { Stands: { Empty: false } s }) all.Add(new Rect2(s.X, s.Y, s.W, s.H));
            return all;
        }
    }

    bool hudDead;
}
