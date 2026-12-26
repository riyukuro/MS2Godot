#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>
/// The live harness's steps of the Esc menu and the revival windows, by real presses (a mouse on the PC layout, a finger on the phone's):
/// escmenu:&lt;pc|phone&gt;:&lt;channel|other&gt;  the Esc key opens the menu, the channel is pressed twice in a row; checks: one request went
///              out, the character stands on that channel, a menu that stays open shows it. "other": the next channel of the server's list.
/// revival:&lt;pc|phone&gt;:&lt;free|paid|coupon&gt;[:reopen]  the own character killed by the GM command, then that way back pressed twice in a
///              row and the question it asks (if any) answered with its first button; checks: one request, alive again, no window and no
///              question left. reopen: the first question (when the way asks one) is refused and the way pressed again.
/// revival:&lt;pc|phone&gt;:wait  killed the same way, nothing pressed for up to 2 min: another player hits the tomb.
/// revival:&lt;pc|phone&gt;:tomb  the other player's side: waits up to 4 min for a tomb to stand (then tombhit:N).
/// </summary>
public partial class LiveSession
{
    async Task LayoutFor(string layout, Func<int, Task> frames)
    {
        Settings.TouchMode = Settings.TouchWindows = layout == "phone" ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
        await frames(90);
    }

    async Task PressAt(Vector2 at, bool finger, int times, Func<int, Task> frames)
    {
        if (!finger)
        {
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await frames(3);
        }
        for (int i = 0; i < times; i++)
            foreach (bool down in new[] { true, false })
            {
                if (finger) FightFinger(0, at, down);
                else Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
                await frames(2);
            }
    }

    async Task<bool> EscMenuStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        var a = step.Split(':');
        bool phone = a[1] == "phone";
        await LayoutFor(a[1], frames);
        int from = CurrentChannel;
        await until(() => channelTabs.Any(c => c != from), 60 * 60);
        int to = a[2] == "other" ? channelTabs.Select(c => (int)c).Where(c => c != from).DefaultIfEmpty(0).First() : int.Parse(a[2]);
        check($"{step}: another channel is there ({from} -> {to})", to != 0 && to != from);
        if (to == 0 || to == from) return true;
        for (int i = 0; i < 3 && !hud.SystemMenuOpen; i++)      // an Esc closes what else is open first
        {
            foreach (bool down in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = down });
                await frames(2);
            }
            await frames(60);
        }
        check($"{step}: Esc opens the menu", hud.SystemMenuOpen);
        string shape = hud.SystemMenuShapeScripted();
        check($"{step}: it is drawn for this layout ({shape})", shape == (phone ? "phone" : "window"));
        shot($"escmenu_{a[1]}_open.png");
        if (!phone)
        {
            foreach (string name in new[] { "m_selectChannel", "m_channel" })      // the line opens the box, the box its list
                if (hud.SystemMenuPoint(name) is { } place) { await PressAt(place, false, 1, frames); await frames(20); }
            shot("escmenu_pc_list.png");
        }
        int row = hud.SystemMenuRowScripted(to), asked = 0;
        var at = row < 0 ? null : hud.SystemMenuPoint("m_channel", row);
        check($"{step}: the channel's row is there ({row})", at != null);
        if (at == null) return true;
        void Tap(IOutPacket p) { if (p is ChannelRequest) { asked++; GD.Print($"live: {step}: sends {p}"); } }
        SendTap += Tap;
        await PressAt(at.Value, phone, 2, frames);
        await until(() => CurrentChannel == to && !Migrating && !KeepsField && !Ms2.Ui.FieldMoveCover.Up && player != null && selfObject >= 0, 60 * 90);
        await frames(120);
        SendTap -= Tap;
        hud = GetTree().CurrentScene as Ui.HudScene ?? hud;
        check($"{step}: the channel is {to} ({CurrentChannel})", CurrentChannel == to);
        check($"{step}: one request for two presses ({asked})", asked == 1);
        check($"{step}: a menu that stays shows the new channel ({hud.SystemMenuChannelScripted()})", !hud.SystemMenuOpen || hud.SystemMenuChannelScripted() == to);
        shot($"escmenu_{a[1]}_after.png");
        return true;
    }

    async Task<bool> RevivalStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        var a = step.Split(':');
        bool phone = a[1] == "phone", reopen = a.Length > 3 && a[3] == "reopen";
        string way = a[2], name = step.Replace(':', '_');
        await LayoutFor(a[1], frames);
        if (way == "tomb")
        {
            await until(() => remote?.StandingTomb() != null, 60 * 240);
            check($"{step}: another player's tomb stands", remote?.StandingTomb() != null);
            await frames(120);
            return true;
        }
        if (!Me.Dead) hud.SubmitChatLine("/kill player " + Me.User?.Name);
        await until(() => Me.Dead && hud.RevivalUiUp(), 60 * 20);
        await frames(120);
        GD.Print($"live: {step}: field {FieldId}, {hud.RevivalState()}, mesos {Me.Meso}, used {Me.MesoRevivalsUsed}");
        check($"{step}: dead with the way back open", Me.Dead && hud.RevivalUiUp());
        string shape = hud.RevivalShapeScripted();
        check($"{step}: it is drawn for this layout ({shape})", shape == (phone ? "phone" : "window"));
        shot(name + "_dead.png");
        int asked = 0, field = FieldId ?? 0;
        long mesos = Me.Meso;
        void Tap(IOutPacket p) { if (p is RevivalRequest) { asked++; GD.Print($"live: {step}: sends {p}"); } }
        SendTap += Tap;
        if (way != "wait")
        {
            bool ticks = hud.RevivalPointScripted("coupon") != null;
            GD.Print($"live: {step}: the coupon's box is {(ticks ? "there" : "not there")}, ticked {hud.RevivalTickedScripted()}");
            if (ticks && hud.RevivalTickedScripted() != (way == "coupon")) { await PressAt(hud.RevivalPointScripted("coupon").Value, phone, 1, frames); await frames(20); }
            check($"{step}: the coupon is {(way == "coupon" ? "ticked" : "not ticked")}", hud.RevivalTickedScripted() == (way == "coupon"));
            for (int i = reopen ? 0 : 1; i < 2; i++)
            {
                var at = hud.RevivalPointScripted(way == "free" ? "free" : "paid");
                check($"{step}: the button is there", at != null);
                if (at == null) break;
                await PressAt(at.Value, phone, 2, frames);
                await frames(60);
                var box = hud.ShownBoxScripted();
                GD.Print($"live: {step}: question \"{box?.Msg}\"");
                if (box == null) break;      // asked for at once
                shot($"{name}_question{i}.png");
                Ui.MessageBoxLayer.Instance?.Click(i == 0 ? 1 : 0);
                await until(() => !ReferenceEquals(hud.ShownBoxScripted(), box), 60 * 3);
                await frames(30);
                if (i == 0) check($"{step}: the refused question asks for nothing ({asked})", asked == 0 && Me.Dead);
            }
        }
        bool alive = false;
        await until(() => alive = !Me.Dead, way == "wait" ? 60 * 120 : 60 * 15);
        check($"{step}: alive again", alive);
        await until(() => !Ms2.Ui.FieldMoveCover.Up && player != null && selfObject >= 0, 60 * 60);
        await frames(120);
        SendTap -= Tap;
        hud = GetTree().CurrentScene as Ui.HudScene ?? hud;
        GD.Print($"live: {step}: field {field} -> {FieldId}, mesos {mesos} -> {Me.Meso}, used {Me.MesoRevivalsUsed}, requests {asked}");
        check($"{step}: requests {asked}", asked == (way == "wait" ? 0 : 1));
        check($"{step}: no window and no question is left", !hud.RevivalUiUp() && hud.ShownBoxScripted() == null);
        shot(name + "_alive.png");
        return true;
    }
}
#endif
