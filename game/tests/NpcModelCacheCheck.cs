using Godot;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_model_cache.tscn) of FieldNpcs.Placed.Model, the npc's model node that its name tag, HP bar
/// and emoticon read every frame:
/// - many reads of one body make one lookup and give its "Model" child;
/// - a new body (a live npc's model change) gives the new body's model;
/// - a freed model is looked up again (the new "Model" child);
/// - a body without a model gives null.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcModelCacheCheck : Node
{
    public override void _Ready()
    {
        static (Node3D body, Node3D model) Body()
        {
            var b = new Node3D();
            var m = new Node3D { Name = "Model" };
            b.AddChild(m);
            return (b, m);
        }
        var (body1, model1) = Body();
        var (body2, model2) = Body();
        AddChild(body1); AddChild(body2);
        var n = new FieldNpcs.Placed { Root = body1, Body = body1 };
        FieldNpcs.Placed.ModelLookups = 0;
        bool same = true;
        for (int i = 0; i < 10; i++) same &= n.Model == model1;
        int once = FieldNpcs.Placed.ModelLookups;

        n.Body = body2;
        bool swapped = n.Model == model2;

        model2.Free();
        var model3 = new Node3D { Name = "Model" };
        body2.AddChild(model3);
        bool refound = n.Model == model3;

        var bare = new Node3D();
        AddChild(bare);
        n.Body = bare;
        bool none = n.Model == null;

        bool ok = same && once == 1 && swapped && refound && none;
        GD.Print($"npc model cache: {(ok ? "OK" : "FAIL")} (same {same}, lookups for 10 reads {once}, new body {swapped}, freed model found again {refound}, no model {none})");
        GetTree().Quit(ok ? 0 : 1);
    }
}
