using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/char_alpha_sort.tscn, on a display; a headless run compares the meshes no skeleton moves) of
/// <see cref="CharacterAlphaSort"/>: two worn player looks share a view and play idle_a.
/// <list type="bullet">
/// <item>in every frame the engine sorts each registered mesh on the client's bound at the pose it is drawn with
/// (<see cref="SortSpheres.Of"/>), and the game gives no bound again while they move;</item>
/// <item>the same for a look that was hidden, put under another node, or taken out of the tree and back;</item>
/// <item>a fade (NodeFade) on one look: its opaque meshes swapped into the blended form are sorted on their bounds, and the
/// restore gives them Godot's own depth back (GitHub issue #226);</item>
/// <item>a rigid mesh that fades again and again is sorted while it does and not after.</item>
/// </list>
/// Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class CharacterAlphaSortCheck : Node3D
{
    readonly List<string> fails = new();

    public override async void _Ready()
    {
        try
        {
            Together();
            if (NativeSort.On) await Run();
            else fails.Add("this engine has no sort key of the client's");
        }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"char alpha sort: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails.Take(40)))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    // headless, a skinned mesh has no bones on the server
    List<SortSpheres.Want> Wants(Node root) => SortSpheres.Characters(root).Where(w => SortSpheres.Drawing || ((MeshInstance3D)w.Node).Skin == null).ToList();

    async Task<List<SortSpheres.Seen>> Compare(string what, Node root, int least)
    {
        var seen = await SortSpheres.Frame(GetTree(), () => Wants(root));
        foreach (var s in seen.Where(s => !s.Right)) fails.Add($"{what}: {s}");
        if (SortSpheres.Drawing && seen.Count < least) fails.Add($"{what}: {seen.Count} meshes sorted, not {least}: nothing to check");
        return seen;
    }

    /// <summary>A model mesh's spheres asked for by eight threads at once, as two bodies built side by side do: one answer, whole.</summary>
    void Together()
    {
        const int bones = 60;
        using var skin = new Skin();
        for (int i = 0; i < bones; i++) skin.AddBind(i, new Transform3D(Basis.Identity, new Vector3(i, 0, 0)));
        for (int round = 0; round < 300; round++)
        {
            var m = new ModelMesh { Name = "one", BoneBounds = Enumerable.Range(0, bones).Select(i => (i, new float[] { i, 0, 0, 1 })).ToList() };
            var got = new CharacterAlphaSort.Spheres[8];
            var threads = new System.Threading.Thread[got.Length];
            var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var go = new System.Threading.Barrier(got.Length);
            for (int t = 0; t < got.Length; t++)
            {
                int at = t;
                (threads[t] = new System.Threading.Thread(() =>
                {
                    go.SignalAndWait();
                    try
                    {
                        var s = got[at] = CharacterAlphaSort.SpheresOf(m, skin);
                        for (int i = 0; i < bones; i++)
                            if (s.Binds[i] != i || s.OnBinds[i * NativeSort.BindFloats + 6] != 1f || s.OnBones[i * 4 + 3] != 1f) { wrong.Enqueue($"bone {i} is not filled in"); break; }
                    }
                    catch (Exception e) { wrong.Enqueue(e.Message); }
                })).Start();
            }
            foreach (var t in threads) t.Join();
            if (got.Distinct().Count() != 1) wrong.Enqueue("not one answer");
            if (wrong.TryDequeue(out string what)) { fails.Add($"spheres asked for by {got.Length} threads, round {round}: {what}"); return; }
        }
    }

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var looks = new List<Node3D>();
        for (int k = 0; k < 2; k++)
        {
            var (visual, _, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
            visual.Position = new Vector3(k * 60f, 0, 0);
            AddChild(visual);
            looks.Add(visual);
            var player = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
            player.GetAnimationLibrary("").AddAnimation("idle", ModelBuilder.BuildAnimation(builder.LoadKf($"{bodyDir}/idle_a.kf"), md));
            player.Play("idle");
            player.Seek(0.2 * k, true);
        }
        var camera = new Camera3D { Position = new Vector3(30f, 120f, 260f), Far = 5000f };
        AddChild(camera);
        camera.LookAt(new Vector3(30f, 90f, 0), Vector3.Up);
        camera.MakeCurrent();
        int n = (await Compare("standing", this, 2)).Count;
        foreach (var (mi, _) in CharacterAlphaSort.Listed().Where(kv => IsAncestorOf(kv.Key) && !kv.Key.IsVisibleInTree()))
            GD.Print($"char alpha sort: {mi.GetPath()} is hidden");
        int skels = CharacterAlphaSort.Listed().Where(kv => IsAncestorOf(kv.Key)).Select(kv => kv.Value.Skel).Distinct().Count();
        int bones = CharacterAlphaSort.Listed().Count(kv => IsAncestorOf(kv.Key) && kv.Value.Bones != null);
        GD.Print($"char alpha sort: {n} meshes sorted, {bones} by the bounds of their bones, on {skels} skeletons");
        if (bones == 0 || skels < 2) fails.Add($"{bones} meshes with bone bounds on {skels} skeletons: the looks give nothing to check");

        // the poses run and the looks walk; the bounds go with them without being given again
        long gives = NativeSort.Gives;
        int compared = 0;
        float worst = 0, travelled = 0;
        var first = new Dictionary<Node, Vector3>();
        for (int f = 0; f < 40; f++)
        {
            looks[1].Position += new Vector3(0.5f, 0, 0.25f);
            looks[1].RotateY(0.02f);
            looks[1].Scale = Vector3.One * (1f + 0.01f * f);
            foreach (var s in await Compare($"moving, frame {f}", this, n))
            {
                compared++;
                worst = Math.Max(worst, s.Off);
                if (!first.TryAdd(s.Node, s.Given.Center)) travelled = Math.Max(travelled, s.Given.Center.DistanceTo(first[s.Node]));
            }
        }
        gives = NativeSort.Gives - gives;
        GD.Print($"char alpha sort: moving 40 frames, {compared} bounds compared, worst difference {worst}, farthest way {travelled}, {gives} bounds given again");
        if (gives != 0) fails.Add($"{gives} bounds given again while the looks moved");
        if (SortSpheres.Drawing && travelled < 5f) fails.Add($"the bounds went {travelled} units: nothing moved");
        looks[1].Transform = new Transform3D(Basis.Identity, new Vector3(60f, 0, 0));

        await Places(looks, n);
        await OneMesh();
        await Fade(looks[0]);
    }

    /// <summary>A look hidden, moved while hidden, under another node, and out of the tree: right in the first frame it is drawn again.</summary>
    async Task Places(List<Node3D> looks, int n)
    {
        var look = looks[0];
        look.Visible = false;
        var hidden = await Compare("the look hidden", this, 1);
        if (hidden.Any(s => look.IsAncestorOf(s.Node))) fails.Add("a hidden look's meshes were compared");
        look.Position += new Vector3(20, 0, 10);
        await Compare("the look moved while hidden", this, 1);
        look.Visible = true;
        await Compare("the look shown again", this, n);
        var above = new Node3D { Position = new Vector3(0, 15, 0), RotationDegrees = new Vector3(0, 40, 0) };
        AddChild(above);
        look.Reparent(above, false);
        await Compare("the look under another node", this, n);
        above.Visible = false;
        await Compare("the node above hidden", this, 1);
        above.Visible = true;
        await Compare("the node above shown", this, n);
        above.RemoveChild(look);
        await Compare("the look out of the tree", this, 1);
        AddChild(look);
        above.QueueFree();
        look.Position = Vector3.Zero;
        await Compare("the look back in the tree", this, n);
    }

    /// <summary>SetNodeAlpha turns the blending of a faded look's opaque meshes on (alphaanimation.cpp:478-545): each is an alpha object
    /// with its own key while NodeFade has it in the blended form.</summary>
    async Task Fade(Node3D look)
    {
        var swapped = look.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().Where(m => m.HasMeta(NodeFade.Swap)).ToHashSet();
        foreach (var m in swapped) if (SortSpheres.Read(m).Has != 0f) fails.Add($"before the fade: {m.Name} is sorted on a bound");
        NodeFade.Set(look, 0.6f, true);
        int listed = (await Compare("faded", look, 2)).Count(s => swapped.Contains(s.Node));
        GD.Print($"char alpha sort: fade: {listed} of {swapped.Count} swapped meshes sorted");
        if (SortSpheres.Drawing && listed < 2) fails.Add($"faded: {listed} of the {swapped.Count} swapped meshes are sorted");
        NodeFade.Set(look, 1f, true);
        await Compare("restored", look, 1);
        foreach (var (m, _) in CharacterAlphaSort.Listed()) if (swapped.Contains(m)) fails.Add($"restored: {m.Name} is still sorted");
        foreach (var m in swapped)
            if (SortSpheres.Read(m).Has != 0f || m.SortingOffset != 0f) fails.Add($"restored: {m.Name} keeps a bound or an offset ({m.SortingOffset})");
    }

    /// <summary>A rigid mesh on a skeleton: drawn at its own node, sorted while its fade is on.</summary>
    async Task OneMesh()
    {
        var skel = new Skeleton3D { Position = new Vector3(10, 20, 30), Scale = new Vector3(2, 2, 2) };
        skel.AddBone("root");
        AddChild(skel);
        MeshInstance3D Mesh(BlendForm blend)
        {
            var mi = new MeshInstance3D { Mesh = new BoxMesh(), Position = new Vector3(3, 0, 0) };
            if (blend == BlendForm.Opaque) mi.SetMeta(NodeFade.Swap, true);
            skel.AddChild(mi);
            CharacterAlphaSort.Register(mi, new ModelMesh { Name = "one", Bound = new float[] { 1, 0, 0, 1 }, AlphaFlags = blend == BlendForm.Opaque ? 0 : 237 }, skel, b => b);
            return mi;
        }
        async Task Is(string what, MeshInstance3D m, bool sorted)
        {
            var seen = await SortSpheres.Frame(GetTree(), () => new() { new(m, m.GlobalTransform * new Vector3(1, 0, 0), 2f) });
            if (sorted ? !seen[0].Right : seen[0].Given.Has != 0f) fails.Add($"one mesh, {what}: {seen[0]}");
        }
        var fading = Mesh(BlendForm.Opaque);
        await Is("no fade yet", fading, false);
        for (int k = 0; k < 5; k++)
        {
            CharacterAlphaSort.Join(fading);
            skel.Position += new Vector3(0, 5, 0);
            await Is($"fade {k}", fading, true);
            CharacterAlphaSort.Leave(fading);
            await Is($"after fade {k}", fading, false);
        }
        var blended = Mesh(BlendForm.Mix);
        await Is("blended", blended, true);
        blended.Position += new Vector3(0, 0, 7);
        await Is("blended, moved", blended, true);
        skel.QueueFree();
    }
}
