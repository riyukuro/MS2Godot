using Godot;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/vibrate_turn.tscn) of the turn a vibrate object's flight puts on its drawn instances
/// (<see cref="FieldVibrateDraws.Turn"/>). The instances sit under the field's World node, so their transforms are in the
/// field frame (x, y, z up), and the field's turn applies to them as it is: an entity at rest turned 90 degrees about the
/// field's z takes the field's +x to +y. Quits with 0 when it holds, else 1.
/// </summary>
public partial class VibrateTurnCheck : Node
{
    public override void _Ready()
    {
        var e = new FieldEntity { Raw = new XEntity { Props = { ["Position"] = "100, 200, 300", ["Rotation"] = "0, 0, 0" } } };
        var q = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, Mathf.Pi / 2);
        var got = FieldVibrateDraws.Turn(e, q) * new Vector3(1, 0, 0);
        bool ok = got.IsEqualApprox(new Vector3(0, 1, 0));
        GD.Print($"vibrate turn: {(ok ? "ok" : $"FAIL: field +x turned to {got}, want (0, 1, 0)")}");
        GetTree().Quit(ok ? 0 : 1);
    }
}
