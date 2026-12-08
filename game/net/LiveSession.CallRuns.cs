#if MS2_TESTHOOKS
using Godot;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// The recall's and the air and ground taxis' scripted chat-run lines (MS2_LIVE_CHAT), for a run with two characters:
/// "@partyinvite:&lt;name&gt;" asks that character into the party (the request the popup menu's invite sends) and waits for the
/// party (at most 60 s); "@partyaccept" waits for the invite box (at most 120 s), presses its accept and waits for the party;
/// "@partyrecall" presses the party window's recall button and waits for the cast to end (at most 15 s);
/// "@recallwait" waits for a recall notice (at most 120 s); "@recallclick" clicks it and waits for the confirm box;
/// "@recallyes" presses the box's yes and waits for a field change (at most 30 s);
/// "@airtaxi:&lt;field&gt;" opens the world map and asks for the air taxi to that field (the movie's onCashTaxi), then waits
/// for a box (at most 5 s); "@boxyes" presses the shown box's first button; "@cashcall" waits for the air taxi call
/// (at most 5 s), then for a field change (at most 40 s); "@tostation" sends the GM coord line to 60 less on y than the field's
/// first taxi station and waits 3 s; "@groundtaxi:&lt;field&gt;" asks the world map for the ground taxi to that field (the
/// movie's onTaxi), then waits for a box (at most 5 s); "@taxicall" waits for the ground taxi call (at most 5 s), then for a
/// field change (at most 40 s); "@ride:&lt;item&gt;" gets the ride item with the GM item line, uses it (the bag's use route) and
/// waits for the mount (at most 15 s); "@callitem:&lt;item&gt;" gets a medic, black market or bank call item with the GM item
/// line, double clicks it in the bag and logs the box that answers (at most 3 s) and the player's state.
/// </summary>
public partial class LiveSession
{
    /// <summary>One chat-run line if it is a recall line (true), else false and nothing is done.</summary>
    static async Task<bool> CallChatStep(string line, Ui.HudScene hud, int n, Func<int, Task> frames, Func<Func<bool>, int, Task> until)
    {
        if (line.StartsWith("@partyinvite:"))
        {
            string name = line.Substring("@partyinvite:".Length);
            Instance?.Send(new PartyInviteRequest(name));
            GD.Print($"live: party invite {n}: {name} asked");
            await until(() => Instance == null || Instance.Party.IsInParty, 60 * 60);
            GD.Print($"live: party invite {n}: {(Instance?.Party.IsInParty == true ? $"in a party of {Instance.Party.Members.Count}" : "no party")}");
            await frames(120);
            return true;
        }
        if (line == "@partyaccept")
        {
            await until(() => Ui.MessageBoxLayer.Instance?.Shown == true, 60 * 120);
            bool shown = Ui.MessageBoxLayer.Instance?.Shown == true;
            GD.Print($"live: party accept {n}: {(shown ? "a box is shown" : "no box came")}");
            if (shown) { await frames(60); Ui.MessageBoxLayer.Instance.Click(0); }
            await until(() => Instance == null || Instance.Party.IsInParty, 60 * 10);
            GD.Print($"live: party accept {n}: {(Instance?.Party.IsInParty == true ? $"in a party of {Instance.Party.Members.Count}" : "no party")}");
            await frames(120);
            return true;
        }
        if (line == "@partyrecall")
        {
            GD.Print($"live: party recall {n}: button {(hud.PressPartyRecall() ? "pressed" : "not pressed (no window)")}");
            await frames(30);
            bool cast = Instance?.RecallCast.IsCasting == true;
            GD.Print($"live: party recall {n}: {(cast ? "the cast runs" : "no cast")}");
            await until(() => Instance == null || !Instance.RecallCast.IsCasting, 60 * 15);
            GD.Print($"live: party recall {n}: cast {(Instance?.RecallCast.IsCasting == true ? "still runs" : "ended")}");
            await frames(120);
            return true;
        }
        if (line == "@recallwait")
        {
            await until(() => hud.RecallNoticeSlot() >= 0, 60 * 120);
            GD.Print($"live: recall wait {n}: notice slot {hud.RecallNoticeSlot()}");
            await frames(120);
            return true;
        }
        if (line == "@recallclick")
        {
            int slot = hud.RecallNoticeSlot();
            GD.Print($"live: recall click {n}: slot {slot}, clicked {slot >= 0 && hud.ClickRecallNotice(slot)}");
            await until(() => Ui.MessageBoxLayer.Instance?.Shown == true, 60 * 5);
            GD.Print($"live: recall click {n}: {(Ui.MessageBoxLayer.Instance?.Shown == true ? "the confirm box is shown" : "no box")}");
            await frames(60);
            return true;
        }
        if (line == "@recallyes")
        {
            int before = Instance?.FieldId ?? 0;
            Ui.MessageBoxLayer.Instance?.Click(0);
            await until(() => Instance == null || (Instance.FieldId ?? 0) != before, 60 * 30);
            GD.Print($"live: recall yes {n}: field {before} -> {Instance?.FieldId ?? 0}");
            await frames(240);
            return true;
        }
        if (line.StartsWith("@airtaxi:") && int.TryParse(line.AsSpan("@airtaxi:".Length), out int to))
        {
            GD.Print($"live: air taxi {n}: to {to}, request {(hud.AirTaxiTo(to) ? "sent to the world map" : "not sent (no map)")}");
            await until(() => Ui.MessageBoxLayer.Instance?.Shown == true, 60 * 5);
            GD.Print($"live: air taxi {n}: {(Ui.MessageBoxLayer.Instance?.Shown == true ? "a box is shown" : "no box")}");
            await frames(60);
            return true;
        }
        if (line == "@tostation")
        {
            // the GM coord line to a point 60 in front of the field's first taxi station (client space), so the client's and the
            // server's station checks both hold; waits a second for the move
            if (Instance == null || Instance.TaxiAction.Stations.Count == 0) { GD.Print($"live: to station {n}: no taxi station in the field"); return true; }
            var st = Instance.TaxiAction.Stations[0];
            string coord = string.Format(System.Globalization.CultureInfo.InvariantCulture, "/coord {0:0} {1:0} {2:0} -f", st.X, st.Y - 60, st.Z);
            GD.Print($"live: to station {n}: station at {st.X:0} {st.Y:0} {st.Z:0} rot {Instance.TaxiAction.StationRotations[0].Z:0}, {coord} {(hud.SubmitChatLine(coord) ? "sent" : "no chat window")}");
            await frames(180);
            return true;
        }
        if (line.StartsWith("@groundtaxi:") && int.TryParse(line.AsSpan("@groundtaxi:".Length), out int gto))
        {
            GD.Print($"live: ground taxi {n}: to {gto}, request {(hud.GroundTaxiTo(gto) ? "sent to the world map" : "not sent (no map)")}");
            await until(() => Ui.MessageBoxLayer.Instance?.Shown == true, 60 * 5);
            GD.Print($"live: ground taxi {n}: {(Ui.MessageBoxLayer.Instance?.Shown == true ? "a box is shown" : "no box")}");
            await frames(60);
            return true;
        }
        if (line == "@taxicall")
        {
            await until(() => Instance == null || Instance.TaxiCalling, 60 * 5);
            int before = Instance?.FieldId ?? 0;
            GD.Print($"live: taxi call {n}: {(Instance?.TaxiCalling == true ? "runs" : "did not start")}");
            await until(() => Instance == null || (Instance.FieldId ?? 0) != before, 60 * 40);
            GD.Print($"live: taxi call {n}: field {before} -> {Instance?.FieldId ?? 0}");
            await frames(240);
            return true;
        }
        if (line.StartsWith("@taxihit:"))
        {
            // the taxi call runs: send the GM line (an npc skill on the own player) and wait for the call to end or run on
            await until(() => Instance == null || Instance.TaxiCalling, 60 * 5);
            bool sent = hud.SubmitChatLine(line.Substring("@taxihit:".Length));
            GD.Print($"live: taxi hit {n}: taxi call {(Instance?.TaxiCalling == true ? "runs" : "not running")}, '{line.Substring("@taxihit:".Length)}' {(sent ? "sent" : "no chat window")}");
            await until(() => Instance == null || !Instance.TaxiCalling, 60 * 10);
            GD.Print($"live: taxi hit {n}: taxi call {(Instance?.TaxiCalling == true ? "still runs" : "ended")}, field {Instance?.FieldId ?? 0}");
            await frames(120);
            return true;
        }
        if (line.StartsWith("@ride:") && int.TryParse(line.AsSpan("@ride:".Length), out int rideItem))
        {
            if (Instance == null) return true;
            bool sent = hud.SubmitChatLine($"/item {rideItem}");
            await until(() => Instance == null || Instance.Items.All.Any(i => i.Id == rideItem), 60 * 5);
            var held = Instance?.Items.All.FirstOrDefault(i => i.Id == rideItem);
            GD.Print($"live: ride {n}: item {rideItem} {(sent ? "asked for" : "not asked for (no chat window)")}, {(held != null ? "in the bag" : "not in the bag")}");
            if (held != null) Instance.UseRideeItem(held.Uid);
            await until(() => Instance == null || Instance.player?.Mount != null, 60 * 15);
            GD.Print($"live: ride {n}: {(Instance?.player?.Mount != null ? "mounted" : "not mounted")}");
            await frames(120);
            return true;
        }
        if (line.StartsWith("@callitem:") && int.TryParse(line.AsSpan("@callitem:".Length), out int callItem))
        {
            if (Instance == null) return true;
            bool sent = hud.SubmitChatLine($"/item {callItem}");
            await until(() => Instance == null || Instance.Items.All.Any(i => i.Id == callItem), 60 * 5);
            long uid = 0;
            for (int i = 0; i < 300 && (uid = hud.UseItemScripted(callItem)) <= 0; i++)
            {
                if (i % 30 == 0) GD.Print($"live: call item {n}: try {i}: {hud.UseItemWhy}");
                await frames(uid < 0 ? 10 : 60);
            }
            GD.Print($"live: call item {n}: {callItem} {(sent ? "asked for" : "not asked for (no chat window)")}, {(uid > 0 ? $"double clicked ({uid})" : "not in the bag")}: {hud.UseItemWhy}");
            await until(() => Ui.MessageBoxLayer.Instance?.Shown == true, 60 * 3);
            GD.Print($"live: call item {n}: box {(Ui.MessageBoxLayer.Instance?.Shown == true ? "shown" : "not shown")}, field {Instance?.FieldId ?? 0}, cash call {(Instance?.CashCalling == true ? "runs" : "not running")}");
            await frames(60);
            return true;
        }
        if (line == "@boxyes")
        {
            bool shown = Ui.MessageBoxLayer.Instance?.Shown == true;
            if (shown) Ui.MessageBoxLayer.Instance.Click(0);
            GD.Print($"live: box yes {n}: {(shown ? "pressed" : "no box")}");
            await frames(30);
            return true;
        }
        if (line == "@cashcall")
        {
            int before = Instance?.FieldId ?? 0;
            await until(() => Instance == null || Instance.CashCalling, 60 * 5);
            GD.Print($"live: cash call {n}: {(Instance?.CashCalling == true ? $"runs, kind {Instance.cashCall.Kind}" : "did not start")}");
            await until(() => Instance == null || (Instance.FieldId ?? 0) != before, 60 * 40);
            GD.Print($"live: cash call {n}: field {before} -> {Instance?.FieldId ?? 0}");
            await frames(240);
            return true;
        }
        return false;
    }
}
#endif
