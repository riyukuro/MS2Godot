using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's talk with a walking npc (MS2_LIVE_COMBAT_STEP): talkwalk:&lt;npc id&gt; waits until the field's npc of that id
/// plays its walk, puts the own pc in front of it, presses the talk key, logs the npc's state, sequence and place through the
/// talk and after its end, with shots before the key, during the talk and after it ended. The server's talk block (state 0x16,
/// velocity 0) enters StateTalkNpc, whose vfunc_4 plays TALK_IDLE (statetalk.cpp:265-283); the talk's end hands the npc back to
/// the server's next block.
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> TalkWalkStep(string step, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (!step.StartsWith("talkwalk:")) return false;
        int id = int.Parse(step[9..]);
        var tfc = player?.GetTree().GetFirstNodeInGroup(Ms2Godot.World.FieldContents.Group) as Ms2Godot.World.FieldContents;
        Ms2Godot.World.FieldNpcs.Placed n = null;
        (byte State, string Sequence) Motion() => n == null ? ((byte)0, null) : remote?.NpcMotion(n.ObjectId) ?? ((byte)0, null);
        bool Walking() => Motion().Sequence?.StartsWith("Walk", StringComparison.OrdinalIgnoreCase) == true;
        await until(() => (n = TalkNpcs.Where(x => x.Row.Id == id && x.Root != null && GodotObject.IsInstanceValid(x.Root))
            .FirstOrDefault(x => { var m = remote?.NpcMotion(x.ObjectId); return m?.Sequence?.StartsWith("Walk", StringComparison.OrdinalIgnoreCase) == true; })) != null, 60 * 90);
        check($"{step}: a walking npc {id} in the field", n != null);
        if (n == null || tfc?.Talk == null || player == null || !GodotObject.IsInstanceValid(player)) return true;
        string Line()
        {
            var m = Motion();
            return $"state 0x{m.State:x}, sequence {m.Sequence ?? "none"}, at {n.Position.X:0} {n.Position.Y:0} {n.Position.Z:0}, yaw {Mathf.RadToDeg(n.Root.Rotation.Y):0}";
        }
        // the pc beside the npc, facing it; the talk key must find it while it still walks. A talk that ends within its first
        // 3 s (the pc's place not yet taken by the server, so out of talk range) is tried again from the next spot.
        bool found = false, held = false;
        string during = null; byte duringState = 0; Vector3 atDuring = default, at0 = default, at1 = default;
        string Away() => $"pc {(n.Position - player.GlobalPosition).Length():0} away";
        for (int t = 0; t < 8 && !held; t++)
        {
            found = false;
            await until(Walking, 60 * 30);
            double y = n.Root.Rotation.Y + t * Math.PI / 4;
            var side = new Vector3((float)Math.Sin(y), 0, (float)Math.Cos(y));
            player.GlobalPosition = n.Position + side * 110 + new Vector3(0, 20, 0);
            player.Velocity = Vector3.Zero;
            player.Face(-side);
            await frames(20);
            var face = n.Position - player.GlobalPosition; face.Y = 0;
            if (face.LengthSquared() > 1) player.Face(face.Normalized());
            await frames(2);
            found = tfc.Talk.FindTalkable() == n && Walking();
            GD.Print($"live: talkwalk {id}: spot {t}: talk key finds it {found}, npc {Line()}, {Away()}");
            if (!found) continue;
            shot($"talkwalk_{id}_before.png");
            at0 = n.Position;
            GD.Print($"live: talkwalk {id}: before the key: {Line()}, {Away()}");
            tfc.Talk.ActionKey();
            await until(() => tfc.Talk.Open, 60 * 5);
            if (!tfc.Talk.Open) { GD.Print($"live: talkwalk {id}: spot {t}: the talk did not open"); continue; }
            at1 = n.Position;
            int k = 1;
            for (; k <= 18 && tfc.Talk.Open; k++)   // 3 s of the talk, a line every 10 frames
            {
                await frames(10);
                GD.Print($"live: talkwalk {id}: talk +{k * 10} frames: {Line()}, {Away()}");
                if (k == 6) shot($"talkwalk_{id}_during.png");
                if (k == 12) { var m = Motion(); during = m.Sequence; duringState = m.State; atDuring = n.Position; }
            }
            held = k > 18;
            if (!held) { GD.Print($"live: talkwalk {id}: spot {t}: the talk ended after {(k - 1) * 10} frames ({Away()}), next spot"); await frames(30); }
        }
        check($"{step}: the talk key finds the npc while it walks", found);
        check($"{step}: the talk opened and stayed open for 3 s", held);
        if (!held) return true;
        shot($"talkwalk_{id}_during2.png");
        float moved = new Vector2(n.Position.X - atDuring.X, n.Position.Z - atDuring.Z).Length();
        GD.Print($"live: talkwalk {id}: moved {new Vector2(at1.X - at0.X, at1.Z - at0.Z).Length():0} until the talk opened, {moved:0} in the last second of it");
        check($"{step}: during the talk the npc is in the talk state (0x{duringState:x}) on its talk or idle sequence ({during}) and stands (moved {moved:0})",
            duringState == Ms2.Net.Replay.NpcTalkFacing.TalkState && during != null && !during.StartsWith("Walk", StringComparison.OrdinalIgnoreCase) && moved < 5);
        // a real walk away: the pc 600 units off ends the open talk by the range rule (NpcTalkRange.InRange)
        if (tfc.Talk.Open)
        {
            var off = player.GlobalPosition - n.Position; off.Y = 0;
            player.GlobalPosition += (off.LengthSquared() > 1 ? off.Normalized() : Vector3.Right) * 600;
            player.Velocity = Vector3.Zero;
            await until(() => !tfc.Talk.Open, 60);
            check($"{step}: a pc that walks away ends the talk", !tfc.Talk.Open);
        }
        if (tfc.Talk.Open) tfc.Talk.End();
        bool left = false; string afterSeq = null;
        for (int k = 1; k <= 48; k++)   // 8 s after the end
        {
            await frames(10);
            var m = Motion();
            if (m.State != Ms2.Net.Replay.NpcTalkFacing.TalkState && !left) { left = true; afterSeq = m.Sequence; GD.Print($"live: talkwalk {id}: left the talk state {k * 10} frames after the end"); }
            if (k % 3 == 0) GD.Print($"live: talkwalk {id}: after the end +{k * 10} frames: {Line()}");
            if (k == 3) shot($"talkwalk_{id}_end.png");
            if (k == 30) shot($"talkwalk_{id}_after.png");
        }
        GD.Print($"live: talkwalk {id}: after the talk: left the talk state {left} ({afterSeq ?? "-"}), now {Line()}");
        return true;
    }
}
