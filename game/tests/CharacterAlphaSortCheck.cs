using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/char_alpha_sort.tscn, headless or on a display) of <see cref="CharacterAlphaSort.Update"/>: two worn player looks share a
/// view, play idle_a, and the camera moves on some frames and holds on others.
/// <list type="bullet">
/// <item>after every update, each registered mesh's SortingOffset is exactly the offset its inputs give read anew
/// (<see cref="CharacterAlphaSort.FreshOffset"/>: the viewport's camera, each bone's pose, the skeleton's and the mesh's
/// transforms and box);</item>
/// <item>one update reads the one viewport's camera once, each skeleton's transform at most once and each bone's pose at most
/// once, however many of the skeleton's meshes read it;</item>
/// <item>with the camera held and the poses paused, an update writes no offset;</item>
/// <item>each skinned mesh's sort box is the box the rendering server makes for the instance at the pose (its surface's bone
/// boxes moved by the skin's bone matrices), not the mesh's rest box (on a display only);</item>
/// <item>a fade (NodeFade) on one look: its opaque meshes swapped into the blended form are listed with the offsets their inputs
/// give, and the restore takes them out with offset 0 (GitHub issue #226);</item>
/// <item>a look that is hidden, or whose boxes lie past the camera's view, gets no offsets, and has the right ones in the
/// frame it is back, also with the camera's own offsets (<see cref="Camera3D.HOffset"/>);</item>
/// <item>a body that fades again and again follows its skeleton once; a mesh taken out of the tree while its skeleton stays is
/// left alone.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class CharacterAlphaSortCheck : Node3D
{
    public override async void _Ready()
    {
        var fails = new List<string>();
        if (Drawn) RenderingServer.FramePreDraw += CountPreDraw;
        try { await Run(fails); }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (Drawn) RenderingServer.FramePreDraw -= CountPreDraw;
        GD.Print($"char alpha sort: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>
    /// Each skinned mesh's sort box (the box the last update took Godot's sort point from) against the one the rendering server
    /// itself makes for the instance (MeshStorage::mesh_get_aabb): the surface's bone_aabbs moved by the skin's bone matrices
    /// as the server holds them, merged, the mesh's box when none is used. Also how far the mesh's rest box centre lies from
    /// it (the sort point the rest box gave before).
    /// </summary>
    void GodotSkinBoxes(List<string> fails)
    {
        int compared = 0; float worst = 0, restWorst = 0; string worstAt = null, restAt = null;
        for (int i = 0; i < CharacterAlphaSort.Count; i++)
        {
            var (node, _, _) = CharacterAlphaSort.At(i);
            if (!IsAncestorOf(node) || node.Skin == null || node.CustomAabb.Size != Vector3.Zero) continue;
            var skeletonRid = node.GetSkinReference()?.GetSkeleton() ?? default;
            if (!skeletonRid.IsValid) { fails.Add($"godot box: {node.Name} has no skin reference (skeleton {node.Skeleton}, parent {node.GetParent()?.Name})"); continue; }
            var surface = RenderingServer.MeshGetSurface(node.Mesh.GetRid(), 0);
            if (!surface.TryGetValue("bone_aabbs", out var v)) { fails.Add($"godot box: {node.Name}'s surface has no bone boxes"); continue; }
            var boneBoxes = v.AsGodotArray();
            Aabb godot = default; bool any = false;
            for (int j = 0; j < boneBoxes.Count; j++)
            {
                var b = boneBoxes[j].AsAabb();
                if (b.Size == new Vector3(-1, -1, -1)) continue;
                var x = RenderingServer.SkeletonBoneGetTransform(skeletonRid, j) * b;
                godot = any ? godot.Merge(x) : x;
                any = true;
            }
            if (!any || godot.Size == Vector3.Zero) godot = node.Mesh.GetAabb();
            var ours = CharacterAlphaSort.SortBox(i);
            float d = ours.GetCenter().DistanceTo(godot.GetCenter());
            float rest = node.Mesh.GetAabb().GetCenter().DistanceTo(godot.GetCenter());
            compared++;
            if (d > worst) { worst = d; worstAt = node.Name; }
            if (rest > restWorst) { restWorst = rest; restAt = node.Name; }
            if (d > 0.01f) fails.Add($"godot box: {node.Name} sorts at {ours.GetCenter()}, the server's box centre is {godot.GetCenter()}");
        }
        GD.Print($"char alpha sort: posed godot box: {compared} skinned meshes, worst centre difference {worst} ({worstAt}); the rest box centre lay up to {restWorst} off ({restAt})");
        if (compared == 0) fails.Add("godot box: no skinned mesh compared");
    }

    async System.Threading.Tasks.Task Run(List<string> fails)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        int before = CharacterAlphaSort.Count;
        var players = new List<AnimationPlayer>();
        var visuals = new List<Node3D>();
        for (int k = 0; k < 2; k++)
        {
            var (visual, _, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
            visual.Position = new Vector3(k * 60f, 0, 0);
            AddChild(visual);
            visuals.Add(visual);
            var player = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            player.GetAnimationLibrary("").AddAnimation("idle", ModelBuilder.BuildAnimation(builder.LoadKf($"{bodyDir}/idle_a.kf"), md));
            player.Play("idle");
            player.Seek(0.2 * k, true);
            players.Add(player);
        }
        var camera = new Camera3D { Position = new Vector3(30f, 120f, 260f), Far = 5000f };
        AddChild(camera);
        camera.LookAt(new Vector3(30f, 90f, 0), Vector3.Up);
        camera.MakeCurrent();
        await Frames(3);

        int n = CharacterAlphaSort.Count - before;
        var skels = new HashSet<Skeleton3D>();
        var bonesOf = new Dictionary<Skeleton3D, HashSet<int>>();
        int boneReadsPerItem = 0, skinBoxes = 0;
        for (int i = 0; i < CharacterAlphaSort.Count; i++)
        {
            var (node, skel, bones) = CharacterAlphaSort.At(i);
            if (!IsAncestorOf(node) || skel == null) continue;
            skels.Add(skel);
            if (!bonesOf.TryGetValue(skel, out var set)) bonesOf[skel] = set = new HashSet<int>();
            if (bones != null) { set.UnionWith(bones); boneReadsPerItem += bones.Length; }
            // a skinned mesh's Godot box reads its binds' bones too (the same per-frame pose reads)
            if (CharacterAlphaSort.BoxOf(i).boxBones is { } boxBones) { set.UnionWith(boxBones); boneReadsPerItem += boxBones.Length; skinBoxes++; }
        }
        int distinctBones = bonesOf.Values.Sum(s => s.Count);
        GD.Print($"char alpha sort: {n} meshes on {skels.Count} skeletons ({skinBoxes} with a posed Godot box), {boneReadsPerItem} bone reads by mesh, {distinctBones} distinct bones");
        if (skinBoxes == 0) fails.Add("no skinned mesh takes the box the skeleton's pose gives Godot");
        if (n < 2 || skels.Count != 2) { fails.Add($"{n} meshes registered on {skels.Count} skeletons: the looks give nothing to check"); return; }
        if (distinctBones >= boneReadsPerItem) fails.Add("no bone is read by two meshes of one skeleton: the shared read is not checked");

        // moving: the camera turns on even frames, holds on odd ones; the poses run
        int worstFrame = -1; float worst = 0; int checkedOffsets = 0;
        for (int f = 0; f < 40; f++)
        {
            if (f % 2 == 0) camera.Position += new Vector3(1.5f, 0.25f, -1f);
            int cr = CharacterAlphaSort.CameraReads, sr = CharacterAlphaSort.SkeletonReads, pr = CharacterAlphaSort.PoseReads;
            await Frames(1);
            int dc = CharacterAlphaSort.CameraReads - cr, ds = CharacterAlphaSort.SkeletonReads - sr, dp = CharacterAlphaSort.PoseReads - pr;
            if (dc != 1) fails.Add($"frame {f}: {dc} camera reads for one viewport");
            if (ds > skels.Count) fails.Add($"frame {f}: {ds} skeleton transform reads for {skels.Count} skeletons");
            if (dp > distinctBones) fails.Add($"frame {f}: {dp} bone pose reads for {distinctBones} distinct bones");
            for (int i = 0; i < CharacterAlphaSort.Count; i++)
            {
                var (node, _, _) = CharacterAlphaSort.At(i);
                if (!IsAncestorOf(node)) continue;
                float want = CharacterAlphaSort.FreshOffset(i), got = node.SortingOffset;
                checkedOffsets++;
                if (got != want)
                {
                    float d = Math.Abs(got - want);
                    if (d > worst) { worst = d; worstFrame = f; }
                    if (fails.Count < 20) fails.Add($"frame {f}: {node.Name} offset {got}, its inputs give {want}");
                }
            }
        }
        GD.Print($"char alpha sort: moving 40 frames, {checkedOffsets} offsets checked, worst difference {worst} (frame {worstFrame})");

        // held: the camera still and the poses paused; the first frame may still write the last move's offsets
        foreach (var p in players) p.Pause();
        await Frames(2);
        int ow = CharacterAlphaSort.OffsetWrites;
        await Frames(5);
        int held = CharacterAlphaSort.OffsetWrites - ow;
        GD.Print($"char alpha sort: held 5 frames, {held} offsets written");
        if (held != 0) fails.Add($"{held} offsets written over 5 frames with nothing moving");
        if (Drawn) GodotSkinBoxes(fails); else GD.Print("char alpha sort: posed godot box: not compared, the headless server keeps no skeletons");

        await NothingDrawn(fails, visuals, camera);
        await OneMesh(fails, camera);

        // unstarted BakedPlayer (cur == null before Play/Mirror, as when entering a field with baked mount NPCs):
        // BonePose falls back to the skeleton's pose instead of throwing
        var unstartedSkel = skels.First();
        new BakedPlayer(System.Array.Empty<Rid>()).Bind(unstartedSkel);
        camera.Position += new Vector3(1f, 0f, 0f);
        await Frames(1);
        for (int i = 0; i < CharacterAlphaSort.Count; i++)
        {
            var (node, sk, _) = CharacterAlphaSort.At(i);
            if (sk != unstartedSkel || !IsAncestorOf(node)) continue;
            float want = CharacterAlphaSort.FreshOffset(i), got = node.SortingOffset;
            if (got != want) fails.Add($"unstarted baked player: {node.Name} offset {got}, expected {want}");
        }

        // per-frame BonePose interop probe: bounds are checked against cached Pose.Length, never Skel.GetBoneCount()
        var posesType = typeof(CharacterAlphaSort).GetNestedType("Poses", BindingFlags.NonPublic);
        var bonePoseMethod = posesType?.GetMethod("BonePose", BindingFlags.Public | BindingFlags.Instance);
        if (bonePoseMethod == null) fails.Add("interop probe: CharacterAlphaSort.Poses.BonePose not found");
        else
        {
            int boneCountCalls = CountCalls(bonePoseMethod, typeof(Skeleton3D), nameof(Skeleton3D.GetBoneCount));
            int bonePoseCalls = CountCalls(bonePoseMethod, typeof(Skeleton3D), nameof(Skeleton3D.GetBoneGlobalPose));
            GD.Print($"char alpha sort: BonePose IL calls: GetBoneCount={boneCountCalls}, GetBoneGlobalPose={bonePoseCalls}");
            if (bonePoseCalls != 1) fails.Add($"interop probe: expected 1 Skeleton3D.GetBoneGlobalPose call in BonePose, found {bonePoseCalls}");
            if (boneCountCalls != 0) fails.Add($"interop probe: BonePose calls Skeleton3D.GetBoneCount {boneCountCalls} time(s); must use cached Pose.Length");
        }

        // a fade on the first look: SetNodeAlpha turns its opaque meshes' blending on (alphaanimation.cpp:478-545), so each is
        // an alpha object with its own key while faded (NodeFade swaps it into the blended form)
        var faded = visuals[0];
        var swapped = faded.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>()
            .Where(m => m.HasMeta(NodeFade.Swap)).ToHashSet();
        NodeFade.Set(faded, 0.6f, true);
        camera.Position += new Vector3(0.5f, 0f, 0f);
        await Frames(1);
        int listed = 0;
        for (int i = 0; i < CharacterAlphaSort.Count; i++)
        {
            var (node, _, _) = CharacterAlphaSort.At(i);
            if (!swapped.Contains(node)) continue;
            listed++;
            float want = CharacterAlphaSort.FreshOffset(i), got = node.SortingOffset;
            if (got == 0f && !node.IsVisibleInTree()) continue;   // the hair's other form, off under this look
            if (got != want) fails.Add($"faded: {node.Name} offset {got}, its inputs give {want}");
        }
        GD.Print($"char alpha sort: fade: {listed} of {swapped.Count} swapped meshes sorted");
        if (listed < 2) fails.Add($"faded: {listed} of the {swapped.Count} swapped meshes are sorted");
        NodeFade.Set(faded, 1f, true);
        await Frames(1);
        for (int i = 0; i < CharacterAlphaSort.Count; i++)
            if (CharacterAlphaSort.At(i).node is { } still && swapped.Contains(still)) fails.Add($"restored: {still.Name} is still sorted");
        foreach (var m in swapped)
            if (m.SortingOffset != 0f) fails.Add($"restored: {m.Name} keeps offset {m.SortingOffset}");
    }

    static int CountCalls(MethodBase method, Type calleeType, string calleeName)
    {
        var single = new Dictionary<byte, OpCode>();
        var multi = new Dictionary<byte, OpCode>();
        foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (f.GetValue(null) is not OpCode op) continue;
            ushort v = unchecked((ushort)op.Value);
            if (v < 0x100) single[(byte)v] = op;
            else if ((v & 0xff00) == 0xfe00) multi[(byte)(v & 0xff)] = op;
        }
        var il = method.GetMethodBody()?.GetILAsByteArray();
        if (il == null) return -1;
        int count = 0;
        for (int i = 0; i < il.Length;)
        {
            byte b = il[i++];
            OpCode op = b == 0xfe ? multi[il[i++]] : single[b];
            switch (op.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: i += 1; break;
                case OperandType.InlineVar: i += 2; break;
                case OperandType.InlineBrTarget:
                case OperandType.InlineField:
                case OperandType.InlineI:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                case OperandType.ShortInlineR: i += 4; break;
                case OperandType.InlineMethod:
                {
                    int token = BitConverter.ToInt32(il, i);
                    i += 4;
                    var resolved = method.Module.ResolveMethod(token);
                    if (resolved != null && resolved.DeclaringType == calleeType && resolved.Name == calleeName)
                        count++;
                    break;
                }
                case OperandType.InlineI8:
                case OperandType.InlineR: i += 8; break;
                case OperandType.InlineSwitch:
                {
                    int n = BitConverter.ToInt32(il, i);
                    i += 4 + n * 4;
                    break;
                }
            }
        }
        return count;
    }

    /// <summary>A run on a display draws every frame, so FramePreDraw (the game's caller) runs the update; a headless run draws
    /// nothing and the check calls it in its place.</summary>
    static readonly bool Drawn = DisplayServer.GetName() != "headless";

    int preDraws;
    void CountPreDraw() => preDraws++;

    /// <summary>
    /// A mesh nothing is drawn of gets no key: with the first look hidden, and then with its boxes behind the camera, a moving
    /// camera writes the other look's offsets only; back in view it has the offsets its inputs give in the same frame.
    /// </summary>
    async System.Threading.Tasks.Task NothingDrawn(List<string> fails, List<Node3D> visuals, Camera3D camera)
    {
        List<(int i, MeshInstance3D node)> Of(Node3D look)
        {
            var list = new List<(int, MeshInstance3D)>();
            for (int i = 0; i < CharacterAlphaSort.Count; i++)
                if (CharacterAlphaSort.At(i).node is { } m && look.IsAncestorOf(m)) list.Add((i, m));
            return list;
        }
        async System.Threading.Tasks.Task Moved(string what, bool drawn)
        {
            var (mine, other) = (Of(visuals[0]), Of(visuals[1]));
            var before = mine.ConvertAll(m => m.node.SortingOffset);
            camera.Position += new Vector3(2f, 0.5f, 1f);
            int writes = CharacterAlphaSort.OffsetWrites;
            await Frames(1);
            writes = CharacterAlphaSort.OffsetWrites - writes;
            int kept = 0, right = 0;
            for (int k = 0; k < mine.Count; k++)
            {
                if (mine[k].node.SortingOffset == before[k]) kept++;
                if (mine[k].node.SortingOffset == CharacterAlphaSort.FreshOffset(mine[k].i)) right++;
            }
            GD.Print($"char alpha sort: {what}: {writes} offsets written, {kept} of the look's {mine.Count} left alone, {right} right");
            if (mine.Count == 0 || other.Count == 0) fails.Add($"{what}: a look has no sorted mesh, nothing is checked");
            if (drawn && right != mine.Count) fails.Add($"{what}: {mine.Count - right} of {mine.Count} offsets are not what their inputs give");
            if (!drawn && (kept != mine.Count || writes > other.Count)) fails.Add($"{what}: {mine.Count - kept} of {mine.Count} offsets written for nobody ({writes} in all)");
            foreach (var (i, m) in other)
                if (m.SortingOffset != CharacterAlphaSort.FreshOffset(i)) fails.Add($"{what}: the other look's {m.Name} is wrong");
        }
        await Moved("both drawn", true);
        visuals[0].Visible = false;
        await Moved("the look hidden", false);
        visuals[0].Visible = true;
        await Moved("the look shown again", true);
        int asks = CharacterAlphaSort.SeenAsks;
        for (int i = 0; i < 3; i++) await Moved("still shown", true);
        if (CharacterAlphaSort.SeenAsks != asks) fails.Add($"{CharacterAlphaSort.SeenAsks - asks} skeletons asked whether they are visible though nothing was shown or hidden");
        // hidden by a node above it, and out of the tree and back
        var (above, at) = (new Node3D(), visuals[0].GetIndex());
        AddChild(above);
        visuals[0].Reparent(above, false);
        await Moved("the look under another node", true);
        above.Visible = false;
        await Moved("the node above hidden", false);
        above.Visible = true;
        await Moved("the node above shown", true);
        above.RemoveChild(visuals[0]);
        await Frames(1);
        AddChild(visuals[0]);
        MoveChild(visuals[0], at);
        above.QueueFree();
        await Moved("the look back in the tree", true);
        // bodies on the bake have a box of their own, which holds every pose
        foreach (var (_, m) in Of(visuals[0]))
        {
            m.CustomAabb = new Aabb(new Vector3(-100, -100, -100), new Vector3(200, 200, 200));
            CharacterAlphaSort.Rebox(m);
        }
        await Moved("the look with its own boxes", true);
        var home = visuals[0].Position;
        foreach (var (what, away) in new[] { ("behind the camera", new Vector3(0, 0, 900)), ("past the left side", new Vector3(-900, 0, 0)), ("past the far end", new Vector3(0, 0, -5600)) })
        {
            visuals[0].Position = home + away;
            await Moved($"the look {what}", false);
            visuals[0].Position = home;
            await Moved("the look back in view", true);
        }
        // the camera's own offsets move its view, not its node: what they bring into view is keyed
        visuals[0].Position = home + new Vector3(-900, 0, 0);
        camera.HOffset = -900;
        await Moved("the look where the camera's offset shows it", true);
        camera.HOffset = 900;
        visuals[0].Position = home;
        await Moved("the look where the camera's offset looks away", false);
        camera.HOffset = 0;
        await Moved("the look back without the offset", true);
        // at the edge of the view the box reaches in: keyed as before
        visuals[0].Position = camera.Position + new Vector3(0, -90, 60);
        await Moved("the look around the camera", true);
        visuals[0].Position = home;
        foreach (var (_, m) in Of(visuals[0]))
        {
            m.CustomAabb = default;
            CharacterAlphaSort.Rebox(m);
        }
        await Moved("the look without them", true);
    }

    /// <summary>One mesh on a skeleton of its own, so that no other mesh of a look keeps the skeleton followed.</summary>
    async System.Threading.Tasks.Task OneMesh(List<string> fails, Camera3D camera)
    {
        var skel = new Skeleton3D();
        skel.AddBone("root");
        AddChild(skel);
        MeshInstance3D Mesh(BlendForm blend)
        {
            var mi = new MeshInstance3D { Mesh = new BoxMesh() };
            if (blend == BlendForm.Opaque) mi.SetMeta(NodeFade.Swap, true);
            skel.AddChild(mi);
            CharacterAlphaSort.Register(mi, new ModelMesh { Name = "one", Bound = new float[] { 0, 0, 0, 1 }, AlphaFlags = blend == BlendForm.Opaque ? 0 : 237 }, skel, b => b);
            CharacterAlphaSort.Rebox(mi, skel, 0, Transform3D.Identity);   // rigid, moved by the bone
            return mi;
        }
        var fading = Mesh(BlendForm.Opaque);
        int followed = -1;
        for (int k = 0; k < 5; k++)
        {
            CharacterAlphaSort.Join(fading);
            await Frames(1);
            if (fading.SortingOffset == 0f) fails.Add($"one mesh: fade {k} gives it no offset");
            CharacterAlphaSort.Leave(fading);
            int now = skel.GetSignalConnectionList(Node3D.SignalName.VisibilityChanged).Count + skel.GetSignalConnectionList(Node.SignalName.TreeEntered).Count
                + skel.GetSignalConnectionList(Node.SignalName.TreeExiting).Count;
            if (k == 0) followed = now;
            else if (now != followed) { fails.Add($"one mesh: its skeleton is followed {now} times after fade {k + 1}, {followed} after the first"); break; }
        }
        GD.Print($"char alpha sort: one mesh: {followed} connections to its skeleton");

        // hidden, shown and moved between two fades
        skel.Visible = false;
        CharacterAlphaSort.Join(fading);
        await Frames(1);
        if (fading.SortingOffset != 0f) fails.Add("one mesh: an offset though its skeleton is hidden");
        skel.Visible = true;
        await Frames(1);
        if (fading.SortingOffset == 0f) fails.Add("one mesh: no offset in the frame its skeleton is shown");
        CharacterAlphaSort.Leave(fading);

        var worn = Mesh(BlendForm.Mix);
        await Frames(1);
        skel.RemoveChild(worn);
        camera.Position += new Vector3(1f, 2f, 3f);
        float had = worn.SortingOffset;
        await Frames(1);
        if (had == 0f || worn.SortingOffset != had) fails.Add($"one mesh: out of the tree its offset went from {had} to {worn.SortingOffset}");
        worn.Free();
        skel.QueueFree();
        await Frames(1);
    }

    /// <summary>Runs <paramref name="count"/> frames, each with exactly one <see cref="CharacterAlphaSort.Update"/>: on a display
    /// the frame's own (FramePreDraw), counted on the main thread and waited for by the next frame's process, which comes before
    /// that frame's draw and before the animations advance; headless, one call after the frame's process. Calling it on a
    /// display as well made two updates a frame, and every read counted twice. FramePostDraw is not used as the wait: with the
    /// separate render thread it is sent from that thread and reaches the main thread a frame early or late, so one wait could
    /// span zero or two updates.</summary>
    async System.Threading.Tasks.Task Frames(int count)
    {
        if (Drawn)
        {
            int target = preDraws + count;
            while (preDraws < target) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return;
        }
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            CharacterAlphaSort.Update();
        }
    }
}
