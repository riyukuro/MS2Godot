#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's steps (MS2_LIVE_COMBAT_STEP) for two players who play and fight each other, with real presses and the server's answers:
/// play:notes:&lt;instrument item&gt;[:touch]  the instrument out of the bag, a chord of keys (or of fingers), a note let go and pressed in
///              one frame, and the focus lost with a key held; at the end nothing sounds
/// play:listen:&lt;s&gt;  counts the notes of the others that sound within that time, and that none goes on
/// play:arena   the arena window: waits for a match at the server and takes it back, then registers and cancels in the same moment
/// play:duel:stay|leave  the ranked fight: registers, answers the match, enters; who leaves warps out, who stays sees the result
/// play:closed  no window or box of these is left
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> PlayStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until, Action<string> shot, Action<string, bool> check)
    {
        if (!step.StartsWith("play:")) return false;
        var p = step.Split(':');
        void Key(Key key, bool down) => Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = down });
        switch (p[1])
        {
            case "notes":
            {
                int item = int.Parse(p[2]);
                bool touch = p.Length > 3;
                if (!Items.All.Any(i => i.Id == item)) { hud.SubmitChatLine($"/item {item}"); await until(() => Items.All.Any(i => i.Id == item), 60 * 5); }
                await frames(30);
                hud.BagUseScripted(hud.BagSlotScripted(item, Items.TabOf(item)));
                await until(() => hud.InstrumentIsOpen, 60 * 10);
                hud.CloseInventoryScripted();
                await frames(60);
                check($"{step}: the instrument opens", hud.InstrumentIsOpen);
                if (!hud.InstrumentIsOpen) break;
                async Task Hold(int[] keys, bool down)
                {
                    for (int i = 0; i < keys.Length; i++)
                        if (touch) FightFinger(i, hud.InstrumentKeyAtScripted(keys[i]), down);
                        else Key(new[] { Godot.Key.Z, Godot.Key.C, Godot.Key.B }[i], down);
                    await frames(3);
                }
                var chord = new[] { 1, 5, 8 };
                for (int n = 0; n < 8; n++)
                {
                    await Hold(chord, true);
                    if (n == 0) { check($"{step}: three keys are held: {hud.InstrumentHeldScripted}", hud.InstrumentHeldScripted == 3); shot("play_notes.png"); }
                    await frames(20);
                    await Hold(chord, false);
                    check($"{step}: all are let go: {hud.InstrumentHeldScripted}", hud.InstrumentHeldScripted == 0);
                    await frames(10);
                }
                if (!touch)
                {
                    await Hold([1], true);
                    Key(Godot.Key.Z, false); Key(Godot.Key.Z, true);
                    await frames(10);
                    check($"{step}: a key pressed again within a frame sounds on", hud.InstrumentHeldScripted == 1);
                }
                else await Hold(chord, true);
                hud._Notification((int)Node.NotificationApplicationFocusOut);
                await frames(2);
                hud._Notification((int)Node.NotificationApplicationFocusIn);
                await frames(20);
                check($"{step}: nothing sounds after the focus was lost: {hud.InstrumentHeldScripted}", hud.InstrumentHeldScripted == 0);
                await Hold(chord, false);
                GD.Print($"live: play {step}: {hud.InstrumentState}");
                await Hold(chord, true);
                hud.InstrumentCloseScripted();      // with the keys held
                await until(() => !hud.InstrumentIsOpen, 60 * 5);
                await Hold(chord, false);
                check($"{step}: closed with keys held", !hud.InstrumentIsOpen);
                break;
            }
            case "listen":
            {
                long before = hud.InstrumentAudioNotes;
                int most = 0;
                for (int f = 60 * int.Parse(p[2]); f > 0; f--) { await frames(1); most = Math.Max(most, hud.InstrumentVoicesScripted); }
                GD.Print($"live: play {step}: {hud.InstrumentAudioNotes - before} notes heard, {most} voices at most, now {hud.InstrumentVoicesScripted}");
                shot("play_listen.png");
                check($"{step}: the other player's notes sound here", hud.InstrumentAudioNotes - before >= 20);
                check($"{step}: and none goes on", hud.InstrumentVoicesScripted == 0);
                break;
            }
            case "arena":
            {
                hud.OpenArenaDialog();
                await until(() => hud.ArenaDialog?.Host?.Entity != null, 300);
                await frames(30);
                if (hud.ArenaDialog is not { } d) { check($"{step}: the window opens", false); break; }
                int row = Enumerable.Range(1, 3).FirstOrDefault(i => d.Native is { } v && v.Has(i) && !v.IsShut(i));
                d.OnClickArena(row);
                await frames(10);
                d.Native?.Press();
                await until(() => PvpManager.State == 1, 300);
                await frames(20);
                shot("play_arena_waits.png");
                check($"{step}: the server takes the player into arena {row} (state {PvpManager.State}, box '{MessageBoxQueue.Current()?.Msg}')", PvpManager.State == 1);
                d.Native?.Press();
                await until(() => PvpManager.State == 0, 300);
                check($"{step}: and out again (state {PvpManager.State})", PvpManager.State == 0);
                await frames(70);
                d.OnRegister(); d.OnRegister(); d.OnUnregister();      // pressed twice and taken back before any answer
                await frames(120);
                GD.Print($"live: play {step}: twice and back: state {PvpManager.State}, act {d.Native?.Act}");
                if (PvpManager.State == 1) { d.OnUnregister(); await until(() => PvpManager.State == 0, 300); }
                check($"{step}: the wait ends", PvpManager.State == 0 && d.Native?.Act == ArenaAct.Register);
                d.Close();
                await frames(60);
                break;
            }
            case "duel":
            {
                bool leaves = p[2] == "leave";
                int from = FieldId ?? 0;
                hud.OpenRankDuelDialog();
                await until(() => hud.RankDuelDialog?.Host?.Entity != null, 300);
                await frames(30);
                bool sent = hud.RankDuelDialog?.Register() == true;
                await until(() => PvpManager.RankDuel.State != 0, 300);
                check($"{step}: waits for a match (sent {sent}, state {PvpManager.RankDuel.State})", PvpManager.RankDuel.State != 0);
                shot("play_duel_waits.png");
                await until(() => PvpManager.RankDuel.State == 2, 60 * 90);
                await frames(20);
                shot("play_duel_matched.png");
                var box = hud.ShownBoxScripted();
                check($"{step}: the match is found, the box asks '{box?.Msg}'", PvpManager.RankDuel.State == 2 && box != null);
                if (box == null) break;
                hud.BagBoxAnswerScripted(box, 0, box.Extra ?? "");
                await until(() => FieldId != from && player != null && GodotObject.IsInstanceValid(player), 60 * 30);
                await frames(120);
                check($"{step}: in the field of the fight {FieldId}, windows left: {(hud.RankDuelDialog != null ? "the register window" : "none")}", FieldId != from && hud.RankDuelDialog == null);
                shot("play_duel_field.png");
                if (leaves) { await frames(60 * 20); hud.SubmitChatLine($"/warp {from}"); await until(() => FieldId == from, 60 * 30); }
                else
                {
                    await until(() => hud.RankDuelResultDialog != null, 60 * 90);
                    await frames(60);
                    shot("play_duel_result.png");
                    check($"{step}: the result comes: winner {hud.RankDuelResultDialog?.Result?.WinnerId}", hud.RankDuelResultDialog?.Result?.WinnerId == CharacterId);
                    hud.RankDuelResultDialog?.Close();
                    await frames(60);
                    await until(() => FieldId == from, 60 * 60);
                }
                await frames(120);
                GD.Print($"live: play {step}: back in {FieldId}, state {PvpManager.RankDuel.State}, rating {PvpManager.RankDuel.Rating}");
                break;
            }
            case "closed":
                await frames(60);
                check($"{step}: nothing is left standing (box '{hud.ShownBoxScripted()?.Msg}')", hud.RankDuelDialog == null && hud.RankDuelResultDialog == null && hud.ArenaDialog == null
                    && hud.PvpObserver == null && !hud.InstrumentIsOpen && !hud.FishingFloatOpenScripted && hud.ShownBoxScripted() == null);
                shot("play_closed.png");
                break;
            default: return false;
        }
        return true;
    }
}
#endif
