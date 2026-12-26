using System;
using Godot;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/camera_screen.tscn, headless or on a display; no game data): <see cref="CameraScreen"/> gives exactly the
/// engine's answers (Camera3D.IsPositionBehind and UnprojectPosition), for every projection, lens shift and scale of the
/// camera's node, for points all around it, on its near plane and at its very place. Quits with 0 when it holds, else 1.
/// </summary>
public partial class CameraScreenCheck : Node3D
{
    public override void _Ready()
    {
        var rng = new Random(5);
        float F(float r) => (float)(rng.NextDouble() * 2 - 1) * r;
        var arm = new Node3D();
        AddChild(arm);
        var camera = new Camera3D { Current = true };
        arm.AddChild(camera);
        int points = 0, behind = 0, wrong = 0;
        for (int k = 0; k < 400; k++)
        {
            arm.Transform = new Transform3D(new Basis(new Quaternion(new Vector3(F(1), F(1), F(1)).Normalized(), F(3))).Scaled(Vector3.One * (k % 5 == 0 ? 1.7f : 1f)), new Vector3(F(9000), F(900), F(9000)));
            camera.Position = new Vector3(F(300), F(300), F(300));
            camera.Rotation = new Vector3(F(1.5f), F(3), F(0.3f));
            camera.HOffset = k % 7 == 0 ? F(20) : 0;
            camera.VOffset = k % 7 == 0 ? F(20) : 0;
            if (k % 4 == 3) camera.SetOrthogonal(200 + F(100), 1, 5000);
            else if (k % 4 == 2) camera.SetFrustum(2 + F(1), new Vector2(F(0.5f), F(0.5f)), 1, 9000);
            else camera.SetPerspective(50 + F(30), k % 2 == 0 ? 0.05f : 10f, 20000);
            camera.KeepAspect = k % 3 == 0 ? Camera3D.KeepAspectEnum.Width : Camera3D.KeepAspectEnum.Height;
            var screen = new CameraScreen(camera);
            for (int i = 0; i < 100; i++)
            {
                var at = i == 0 ? camera.GetCameraTransform().Origin
                    : i == 1 ? camera.GlobalPosition - camera.GlobalBasis.Z.Normalized() * camera.Near
                    : camera.GlobalPosition + new Vector3(F(3000), F(3000), F(3000)) * (i % 3 == 0 ? 0.05f : 1f);
                points++;
                if (camera.IsPositionBehind(at)) behind++;
                if (screen.Behind(at) == camera.IsPositionBehind(at) && screen.Point(at) == camera.UnprojectPosition(at)) continue;
                if (++wrong <= 10) GD.Print($"camera screen: FAIL camera {k} {camera.Projection} point {at}: {screen.Behind(at)} {screen.Point(at)}, the engine {camera.IsPositionBehind(at)} {camera.UnprojectPosition(at)}");
            }
        }
        bool ok = wrong == 0 && behind > points / 5 && behind < points * 4 / 5;
        GD.Print($"camera screen: {(ok ? "ok" : "FAIL")}, {points} points, {behind} of them behind, {wrong} wrong");
        GetTree().Quit(ok ? 0 : 1);
    }
}
