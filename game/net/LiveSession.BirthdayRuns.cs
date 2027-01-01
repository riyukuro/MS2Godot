#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's birthday card and wedding billboard steps (MS2_LIVE_COMBAT_STEP): bdaytalk:&lt;npc id&gt; puts the own pc in front of
/// the birthday npc and presses the talk key (UIBirthdayCardDialog opens, 0xA6 mode 0 goes out, 0x111 mode 1 comes back);
/// bdaysee shows the card's state, bdayclose closes it; wedopen opens UIWeddingBillboardDialog (0xBB mode 4, 0x12A back),
/// wedshot shows its state, wedclose closes it; wedhall / wedinv / wedguest / wedresv:<mode> open the hall list, the invitation card, its guest picker and the
/// reservation wizard through their openers (state line and picture each), wedhallclose / wedinvclose close them;
/// wedpropose:&lt;name&gt; proposes to a player in the field, wedcouple opens or closes the couple's window.
/// </summary>
public partial class LiveSession
{
    /// <summary>The steps of a run, one by one. from:&lt;file&gt; goes on with the lines written to that file while the client runs, until a line
    /// says end: two clients that stay logged in can so be led in step with each other.</summary>
    static async System.Collections.Generic.IAsyncEnumerable<string> Listed(string steps, Func<int, Task> frames)
    {
        foreach (string step in steps.Split(','))
        {
            if (!step.StartsWith("from:")) { yield return step; continue; }
            for (int next = 0; ; )
            {
                // the last line counts only with its line end: it may still be being written
                string[] lines = System.IO.File.Exists(step[5..]) ? System.IO.File.ReadAllText(step[5..]).Split('\n') : [];
                if (next >= lines.Length - 1) { await frames(15); continue; }
                string line = lines[next++].Trim();
                if (line == "end") break;
                if (line != "") yield return line;
            }
        }
    }

    internal async Task<bool> BirthdayStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (step.StartsWith("bdaytalk:"))
        {
            int id = int.Parse(step[9..]);
            Ms2Godot.World.FieldNpcs.Placed n = null;
            await until(() => (n = TalkNpcs.FirstOrDefault(x => x.Row.Id == id && x.Root != null && GodotObject.IsInstanceValid(x.Root))) != null, 60 * 30);
            check($"{step}: the birthday npc in the field", n != null);
            if (n == null || player == null || !GodotObject.IsInstanceValid(player)) return true;
            var tfc = player.GetTree().GetFirstNodeInGroup(Ms2Godot.World.FieldContents.Group) as Ms2Godot.World.FieldContents;
            bool found = false;
            for (int t = 0; t < 8 && !found && tfc?.Talk != null; t++)
            {
                double y = n.Root.Rotation.Y + t * Math.PI / 4;
                var side = new Vector3((float)Math.Sin(y), 0, (float)Math.Cos(y));
                player.GlobalPosition = n.Position + side * 120 + new Vector3(0, 20, 0);
                player.Velocity = Vector3.Zero;
                player.Face(-side);
                await frames(90);
                found = tfc.Talk.FindTalkable() == n;
                GD.Print($"live: birthday {step}: spot {t}: talk key finds it {found}");
            }
            shot("bday_npc.png");
            tfc?.Talk?.ActionKey();
            await until(() => hud.BirthdayCardIsOpen, 60 * 8);
            await frames(120);
            GD.Print($"live: birthday card after the talk: {hud.BirthdayCardState}");
            shot("bday_card.png");
            check($"{step}: the card opened", hud.BirthdayCardIsOpen);
            return true;
        }
        if (step == "bdayopen") { check("birthday card opened", hud.BirthdayCardOpenScripted()); await frames(120); GD.Print($"live: birthday card: {hud.BirthdayCardState}"); return true; }
        if (step == "bdaysee") { await frames(30); GD.Print($"live: birthday card: {hud.BirthdayCardState} own birthday {Me.User?.Birthday} given {OwnBirthdayGiven}"); shot("bday_card_now.png"); return true; }
        if (step == "bdayclose") { hud.BirthdayCardCloseScripted(); await frames(60); GD.Print($"live: birthday card closed: {hud.BirthdayCardState}"); return true; }
        if (step == "wedopen")
        {
            check("wedding billboard opened", hud.WeddingBillboardOpenScripted());
            await until(() => hud.WeddingBillboardTickets > 0, 60 * 8);
            await frames(60);
            GD.Print($"live: wedding billboard: {hud.WeddingBillboardState}");
            shot("wedding_billboard.png");
            return true;
        }
        if (step == "wedshot") { await frames(30); GD.Print($"live: wedding billboard: {hud.WeddingBillboardState}"); shot("wedding_billboard_now.png"); return true; }
        if (step == "wedclose") { hud.WeddingBillboardCloseScripted(); await frames(60); GD.Print($"live: wedding billboard closed: {hud.WeddingBillboardState}"); return true; }
        if (step == "wedhall") { check("wedding hall list opened", hud.WeddingHallListOpenScripted()); await frames(120); GD.Print($"live: wedding hall list: {hud.WeddingHallListState}"); shot("wedding_hall_list.png"); return true; }
        if (step == "wedhallclose") { hud.WeddingHallListCloseScripted(); await frames(60); return true; }
        if (step == "wedinv") { check("wedding invitation opened", hud.WeddingInvitationOpenScripted()); await frames(120); GD.Print($"live: wedding invitation: {hud.WeddingInvitationState}"); shot("wedding_invitation.png"); return true; }
        if (step == "wedguest") { bool ok = hud.WeddingGuestOpenScripted(); GD.Print($"live: wedding guest dialog open={ok} (it opens only in wedding proxy state 1)"); await frames(120); GD.Print($"live: wedding invitation: {hud.WeddingInvitationState}"); shot("wedding_guest.png"); return true; }
        if (step == "wedinvclose") { hud.WeddingInvitationCloseScripted(); await frames(60); GD.Print($"live: wedding invitation closed: {hud.WeddingInvitationState}"); return true; }
        if (step.StartsWith("wedpropose:")) { hud.WeddingProposeScripted(step[11..]); await frames(60); shot("wedding_propose.png"); return true; }
        if (step == "wedcouple") { hud.WeddingCoupleScripted(); await frames(120); shot("wedding_couple.png"); return true; }
        if (step.StartsWith("wedresv:"))
        {
            check($"{step}: reservation opened", hud.WeddingReservationOpenScripted(step[8..]));
            await frames(120);
            GD.Print($"live: wedding reservation: {hud.WeddingReservationState}");
            shot("wedding_reservation.png");
            return true;
        }
        return false;
    }
}
#endif
