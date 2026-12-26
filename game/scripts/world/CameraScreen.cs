using System;
using Godot;

namespace Ms2Godot.World;

/// <summary>
/// A camera as it stands now, read once: <see cref="Behind"/> and <see cref="Point"/> give what Camera3D.IsPositionBehind and
/// UnprojectPosition give, for any number of points without asking the engine again. Good until the camera or its viewport
/// changes: read it anew each frame.
/// </summary>
public readonly struct CameraScreen
{
    readonly Vector3 origin, forward;         // Camera3D::is_position_behind: the node's transform
    readonly float near;
    readonly Transform3D view;                // Camera3D::unproject_position: the camera's own transform
    readonly Vector4 x, y, w;                 // the projection's rows for x, y and w
    readonly Vector2 size;

    public CameraScreen(Camera3D camera)
    {
        var at = camera.GlobalTransform;
        origin = at.Origin;
        forward = -at.Basis.Column2.Normalized();
        near = camera.Near;
        view = camera.GetCameraTransform();
        var p = camera.GetCameraProjection();
        x = new Vector4(p.X.X, p.Y.X, p.Z.X, p.W.X);
        y = new Vector4(p.X.Y, p.Y.Y, p.Z.Y, p.W.Y);
        w = new Vector4(p.X.W, p.Y.W, p.Z.W, p.W.W);
        size = camera.GetViewport().GetVisibleRect().Size;
    }

    public bool Behind(Vector3 at) => forward.Dot(at - origin) < near;

    /// <summary>The point on the screen; one right at the camera is far off it, as the engine puts it.</summary>
    public Vector2 Point(Vector3 at)
    {
        Vector3 v = at - view.Origin, r0 = view.Basis.Row0, r1 = view.Basis.Row1, r2 = view.Basis.Row2;
        var p = new Vector3(r0.X * v.X + r1.X * v.Y + r2.X * v.Z, r0.Y * v.X + r1.Y * v.Y + r2.Y * v.Z, r0.Z * v.X + r1.Z * v.Y + r2.Z * v.Z);
        float px = Row(x, p), py = Row(y, p), d = Row(w, p);
        if (Math.Abs(d) < 0.00001f)
            return size * 0.5f + new Vector2(100000f * Math.Sign(px), -100000f * Math.Sign(py));
        px /= d; py /= d;
        return new Vector2((float)((px * 0.5 + 0.5) * size.X), (float)((-py * 0.5 + 0.5) * size.Y));
    }

    static float Row(in Vector4 r, in Vector3 p) => r.X * p.X + r.Y * p.Y + r.Z * p.Z + r.W;
}
