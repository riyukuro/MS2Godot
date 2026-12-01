using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's talk with a far-reaching npc (MS2_LIVE_COMBAT_STEP): talkfar:&lt;npc id&gt;[:&lt;distance&gt;] puts the own pc in front
/// of the field's npc of that id, opens the talk, then moves the pc the distance away (3000 by default, far past TalkableDistance)
/// and logs whether the talk is still open. A row with ignore_talk_distance (CNpcData::Load tag 26, npcdata.cpp:1367-1387) keeps
/// the talk open at any distance (NpcTalkRange.InRange); any other row ends it.
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> TalkFarStep(string step, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (!step.StartsWith("talkfar:")) return false;
        var a = step.Split(':');
        int id = int.Parse(a[1]);
        float far = a.Length > 2 ? float.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture) : 3000f;
        var tfc = player?.GetTree().GetFirstNodeInGroup(Ms2Godot.World.FieldContents.Group) as Ms2Godot.World.FieldContents;
        Ms2Godot.World.FieldNpcs.Placed n = null;
        await until(() => (n = TalkNpcs.FirstOrDefault(x => x.Row.Id == id && x.Root != null && GodotObject.IsInstanceValid(x.Root))) != null, 60 * 30);
        check($"{step}: the npc in the field", n != null);
        if (n == null || tfc?.Talk == null || player == null || !GodotObject.IsInstanceValid(player)) return true;
        GD.Print($"live: talkfar {id}: ignore_talk_distance {n.Row.IgnoreTalkDistance}, tags {string.Join(",", n.Row.PropertyTags)}");
        bool found = false;
        for (int t = 0; t < 8 && !found; t++)
        {
            double y = n.Root.Rotation.Y + t * Math.PI / 4;
            var side = new Vector3((float)Math.Sin(y), 0, (float)Math.Cos(y));
            player.GlobalPosition = n.Position + side * 110 + new Vector3(0, 20, 0);
            player.Velocity = Vector3.Zero;
            player.Face(-side);
            await frames(30);
            found = tfc.Talk.FindTalkable() == n;
            GD.Print($"live: talkfar {id}: spot {t}: talk key finds it {found}, {(n.Position - player.GlobalPosition).Length():0} away");
        }
        check($"{step}: the talk key finds the npc", found);
        if (!found) return true;
        shot($"talkfar_{id}_before.png");
        tfc.Talk.ActionKey();
        await until(() => tfc.Talk.Open, 60 * 5);
        check($"{step}: the talk opened", tfc.Talk.Open);
        if (!tfc.Talk.Open) return true;
        await frames(30);
        var off = player.GlobalPosition - n.Position; off.Y = 0;
        player.GlobalPosition += (off.LengthSquared() > 1 ? off.Normalized() : Vector3.Right) * far;
        player.Velocity = Vector3.Zero;
        await frames(120);
        GD.Print($"live: talkfar {id}: the pc {(n.Position - player.GlobalPosition).Length():0} from the npc, talk open {tfc.Talk.Open}");
        shot($"talkfar_{id}_after.png");
        check($"{step}: the talk stays open {far:0} away (ignore_talk_distance {n.Row.IgnoreTalkDistance})", tfc.Talk.Open == n.Row.IgnoreTalkDistance);
        if (tfc.Talk.Open) tfc.Talk.End();
        return true;
    }
}
