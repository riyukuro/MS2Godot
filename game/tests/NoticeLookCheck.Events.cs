using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>What a mass event shows over the field, in both forms.</summary>
public partial class NoticeLookDriver
{
    int entrances;

    /// <summary>The entrance: it comes, stands under the mouse, and goes.</summary>
    async Task Entrance(string how, bool all)
    {
        var c = (GlobalPortalController)hud.GetType().GetMethod("GlobalPortal", Private).Invoke(hud, null);
        c.NowMs = () => (uint)tick;
        c.RetryDelay = () => 0;
        var slot = hud.GetType().GetField("globalPortalMovie", Private);
        var part = new Part("entrance", "globalPortalMovie", "ShowGlobalPortal", () => c.PartHost != null, () => c.Native?.Step(), () =>
        {
            if (slot.GetValue(hud) is MovieDialog up && IsInstanceValid(up)) { up.Host.Unload(); up.Free(); }
            slot.SetValue(hud, null);
        }, Late: true);
        const string One = "s_massive_event_name_oxquiz", Two = "s_massive_event_name_trap_master", Three = "s_massive_event_name_christmas_dancedance_stop";
        Action<int> Opened(string a, string b, string d, string text = One) => Once(() =>
        {
            c.OnPacket(new GlobalPortalPacket.Notice(++entrances, 1, text, "", a, b, d));
            c.Update();
            Own(part);
        });
        hud.SetProcess(false);
        await Case(part, "portal" + how, f => { Opened(One, Two, Three)(f); if (f == 80) c.Close(); }, all ? [2, 6, 12, 14, 16, 18, 21, 30, 60, 82, 86, 89, 92, 95] : [60]);
        if (all)
        {
            await Case(part, "portal-one", Opened(One, "", ""), 60);
            await Case(part, "portal-last", Opened("", "", Three), 60);
            await Case(part, "portal-long", Opened(One, "", Three, "s_massive_event_message"), 60);      // the movie loses the end of the question
        }
        hud.SetProcess(true);
    }

    /// <summary>The pad's menu bar: its groups come one by one, the cursor goes through a list and to other groups, an entry is off.</summary>
    async Task PadMenu(string how, bool all)
    {
        const int Up = 0x92, Left = 0x94, Right = 0x95;
        var open = hud.GetType().GetMethod("OpenGamePadMenu", Private);
        GamePadMenuController c = null;
        var slot = hud.GetType().GetField("gamePadMenuMovie", Private);
        var part = new Part("pad menu", "gamePadMenuMovie", "ShowGamePadMenu", () => c.PartHost != null, () => { c?.Tick((long)tick); c?.Native?.Step(); }, () =>
        {
            if (slot.GetValue(hud) is MovieDialog up && IsInstanceValid(up)) { up.Host.Unload(); up.Free(); }
            slot.SetValue(hud, null);
        }, Late: true);
        open.Invoke(hud, null);
        c = (GamePadMenuController)Get(hud, "gamePadMenu");
        c.Close();
        c.Clock = () => (long)tick;
        c.FilterPasses = _ => false;
        Action<int> Opened(params (int Frame, int Key)[] keys) => f =>
        {
            if (f == 0)
            {
                foreach (string at0 in (ReadOnlySpan<string>)["page", "item"]) c.GetType().GetField(at0, Private).SetValue(c, 0);      // both forms begin at the same group
                open.Invoke(hud, null);
                Own(part);
            }
            // the client's cursor is on no row after it went round the end: the key up brings it to the last one, where ours is already
            foreach (var (at, key) in keys) if (at == f && (c.Native == null || f != 61)) c.MoveCursor(key);
        };
        hud.SetProcess(false);
        await Case(part, "pad-menu" + how, Opened(), all ? [2, 6, 10, 14, 18, 22, 24, 26, 28, 30, 34, 40, 55, 70, 100] : [100]);
        if (all)
        {
            await Case(part, "pad-up", Opened((60, Up), (100, Up)), 64, 70, 90, 120);
            await Case(part, "pad-group", Opened((60, Left), (61, Up), (120, Left), (180, Right)), 66, 90, 122, 126, 140, 175, 182, 240);
            await Case(part, "pad-long", Opened((60, Left), (61, Up), (90, Left), (120, Left), (150, Left)), 145, 170);
            // the character's list has a picture that moves
            await Case(part, "pad-loop", Opened((62, Right), (160, Up)), 75, 90, 110, 130, 150, 165, 180, 200, 230, 260, 290);
            // the movie shows that an entry is off when its list opens the next time
            var off = Opened((62, Right), (90, Left));
            await Case(part, "pad-off", f =>
            {
                off(f);
                if (f == 60) c.SetMenuEnable(c.Table.TopItems(GamePadMenuController.MenuSet)[0].Children[0].Id, 0);
            }, 130);
        }
        hud.SetProcess(true);
    }
}
