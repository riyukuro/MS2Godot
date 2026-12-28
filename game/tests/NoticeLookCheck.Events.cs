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
}
