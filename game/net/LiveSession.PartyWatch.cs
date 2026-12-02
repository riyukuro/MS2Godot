using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Net;

// The party and watch steps of the scripted live runs, shared by the emote run (MS2_LIVE_EMOTE) and the combat run
// (MS2_LIVE_COMBAT_STEP), so a two-client run can party up and watch the other player from either.
public partial class LiveSession
{
    /// <summary>
    /// "partyask:&lt;name&gt;": once that player is in the field, the chat link's party invite, then the join waited for.
    /// "partyanswer": the party invite box answered yes, then the join waited for.
    /// "watchpc:&lt;name&gt;:&lt;s&gt;": that player's state, emotion and head offsets each half second (with its position), and
    /// with a shot folder a shot each 2 s as watch_&lt;n&gt;_&lt;s&gt;s.png. False for any other step.
    /// </summary>
    public async Task<bool> PartyWatchStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        string shots, int n)
    {
        if (step.StartsWith("partyask:"))
        {
            string who = step[9..];
            await until(() => FieldPcs.Any(p => p.Name == who), 60 * 120);
            await frames(120);
            hud.PartyLinkClick("inviteParty," + who);
            await until(() => Party.IsInParty && Party.Members.Count > 1, 60 * 60);
            GD.Print($"live: emote party {n}: {who} invited, in a party {Party.IsInParty} with {Party.Members.Count}");
            return true;
        }
        if (step == "partyanswer")
        {
            await until(() => MessageBoxLayer.Instance?.Shown == true, 60 * 180);
            bool shown = MessageBoxLayer.Instance?.Shown == true;
            if (shown) { await frames(60); MessageBoxLayer.Instance?.Click(0); }
            await until(() => Party.IsInParty && Party.Members.Count > 1, 60 * 60);
            GD.Print($"live: emote party {n}: invite box {(shown ? "answered yes" : "never shown")}, in a party {Party.IsInParty} with {Party.Members.Count}");
            return true;
        }
        if (step.StartsWith("watchpc:"))
        {
            var parts = step.Split(':');
            int secs = parts.Length > 2 && int.TryParse(parts[2], out var w) ? w : 10;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int half = 1; half <= secs * 2; half++)
            {
                while (clock.ElapsedMilliseconds < half * 500) await frames(1);
                var pc = FieldPcs.FirstOrDefault(p => p.Name == parts[1]);
                string at = pc.Root != null && IsInstanceValid(pc.Root) ? $" at {FieldPortals.ToMs2(pc.Root.GlobalPosition)}" : "";
                GD.Print($"live: watch {n} {half * 0.5:0.0}s: {parts[1]} {(pc.ObjectId != 0 ? RemoteWatchLine(pc.ObjectId) + at : "not in the field")}");
                if (half % 4 == 0 && !string.IsNullOrEmpty(shots))
                    hud.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shots, $"watch_{n}_{half / 2:000}s.png"));
            }
            return true;
        }
        return false;
    }
}
