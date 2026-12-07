using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/field_exit_hooks.tscn): a field leaving the tree takes back every live session hook it gave its
/// interact draws (Field.BindInteracts, the interact object and map weapon hooks). A hook left bound reaches the freed field's
/// draws from a packet or a pull weapon poll between fields (LiveSession.PollPullWeapon calls WeaponHighlight). A later
/// field's hooks are left alone. No data, no server: the field is not built, its draws are an empty set. Quits with 0 when no
/// hook still reaches the left field's draws, else 1.
/// </summary>
public partial class FieldExitHooksCheck : Node
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public override void _Ready()
    {
        var fails = new List<string>();
        var session = new LiveSession();
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        var field = new Field();
        var colliders = new Node3D();
        var draws = new World.FieldInteractDraws(new Dictionary<FieldEntity, List<(MultiMesh Mm, int Index)>>(), colliders);
        typeof(Field).GetProperty(nameof(Field.Interacts))!.SetValue(field, draws);
        Field.BindInteracts(session, draws);
        int bound = Bound(session, draws).Count;
        if (bound == 0) fails.Add("the bind set no hook: the check cannot tell");
        field._ExitTree();
        foreach (var name in Bound(session, draws)) fails.Add($"{name} still reaches the left field's draws");

        // a later field's hooks: the first field's exit (a late one) leaves them bound
        var next = new World.FieldInteractDraws(new Dictionary<FieldEntity, List<(MultiMesh Mm, int Index)>>(), colliders);
        Field.BindInteracts(session, next);
        int nextBound = Bound(session, next).Count;
        Field.UnbindInteracts(session, draws);
        if (Bound(session, next).Count != nextBound) fails.Add("the old field's unbind took the next field's hooks");

        GD.Print($"field exit hooks: {bound} hooks bound, {fails.Count} failures");
        foreach (var f in fails) GD.PrintErr("field exit hooks: FAIL " + f);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        field.Free(); colliders.Free(); session.Free();
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The session's delegate fields with a call on <paramref name="target"/>.</summary>
    static List<string> Bound(LiveSession s, object target)
    {
        var names = new List<string>();
        for (var t = typeof(LiveSession); t != null && t != typeof(Node); t = t.BaseType)
            foreach (var f in t.GetFields(Any | BindingFlags.DeclaredOnly))
                if (typeof(Delegate).IsAssignableFrom(f.FieldType) && f.GetValue(s) is Delegate d)
                    foreach (var c in d.GetInvocationList())
                        if (c.Target == target) { names.Add(f.Name); break; }
        return names;
    }
}
