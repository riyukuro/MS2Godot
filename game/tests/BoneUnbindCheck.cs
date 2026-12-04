using System.Collections.Generic;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/bone_unbind.tscn) of the engine's BoneAttachment3D bind and unbind: an attachment that
/// entered the tree under its skeleton is connected to the skeleton's skeleton_updated, and leaving the tree (RemoveChild,
/// Free of the branch, a re-parent) takes the connection away without an engine error. Prints the connection counts and
/// quits with 0 when they are as expected, else 1. It passes in the editor and fails in an export template built with
/// GCC -O3 and full LTO, where the connection made at bind is not found again at unbind (the hash of a callable_mp
/// that is built inline differs between call sites) and the engine logs "Attempt to disconnect a nonexistent connection".
/// </summary>
public partial class BoneUnbindCheck : Node
{
    readonly List<string> fails = new();
    readonly List<string> notes = new();

    public override void _Ready() { CallDeferred(nameof(Run)); }

    static Skeleton3D Skel(int bones)
    {
        var sk = new Skeleton3D { Name = "Skeleton" };
        for (int i = 0; i < bones; i++) { sk.AddBone("b" + i); if (i > 0) sk.SetBoneParent(i, i - 1); }
        return sk;
    }

    static BoneAttachment3D Att(Skeleton3D sk, int bone)
    {
        var a = new BoneAttachment3D { Name = "att" + bone, BoneName = "b" + bone };
        sk.AddChild(a);
        return a;
    }

    static int Conns(Skeleton3D sk) => sk.GetSignalConnectionList("skeleton_updated").Count;

    void Expect(int got, int want, string what)
    {
        notes.Add($"{what}: {got}");
        if (got != want) fails.Add($"{what}: {got}, expected {want}");
    }

    void Run()
    {
        // 1: attachments added to a skeleton that is in the tree, then removed one by one
        var root = new Node3D { Name = "root" };
        AddChild(root);
        var sk = Skel(4);
        root.AddChild(sk);
        var atts = new List<BoneAttachment3D>();
        for (int i = 0; i < 4; i++) atts.Add(Att(sk, i));
        Expect(Conns(sk), 4, "in tree, 4 attachments added");
        sk.RemoveChild(atts[0]);
        Expect(Conns(sk), 3, "one removed");
        atts[0].Free();

        // 2: the whole branch leaves the tree, then is freed
        root.RemoveChild(sk);
        Expect(Conns(sk), 0, "branch out of the tree");
        sk.Free();

        // 3: a skeleton built off the tree, its attachments added, then the skeleton enters the tree and is freed in it
        var sk2 = Skel(3);
        for (int i = 0; i < 3; i++) Att(sk2, i);
        Expect(Conns(sk2), 0, "built off the tree");
        root.AddChild(sk2);
        Expect(Conns(sk2), 3, "entered the tree");
        sk2.Free();

        // 4: an attachment reparented to another skeleton in the tree
        var a = Skel(2); var b = Skel(2);
        root.AddChild(a); root.AddChild(b);
        var att = Att(a, 1);
        a.RemoveChild(att);
        b.AddChild(att);
        Expect(Conns(a), 0, "reparented, old skeleton");
        Expect(Conns(b), 1, "reparented, new skeleton");
        root.RemoveChild(b);
        Expect(Conns(b), 0, "reparented, new skeleton out of the tree");
        b.Free(); a.Free();

        foreach (var n in notes) GD.Print("bone-unbind: " + n);
        foreach (var f in fails) GD.PrintErr("bone-unbind FAIL: " + f);
        GD.Print(fails.Count == 0 ? "bone-unbind: ok" : "bone-unbind: FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
