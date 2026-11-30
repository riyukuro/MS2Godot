using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's birthday card and wedding billboard steps (MS2_LIVE_COMBAT_STEP): bdaytalk:&lt;npc id&gt; puts the own pc in front of
/// the birthday npc and presses the talk key (UIBirthdayCardDialog opens, 0xA6 mode 0 goes out, 0x111 mode 1 comes back);
/// bdaysee shows the card's state, bdayclose closes it; wedopen opens UIWeddingBillboardDialog (0xBB mode 4, 0x12A back),
/// wedshot shows its state, wedclose closes it.
/// </summary>
public partial class LiveSession
{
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
        return false;
    }
}
