using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>A clip's values from the C# reader's curves at evenly spaced times: what the checks hold the engine's keys against.</summary>
static class SampledClip
{
    /// <summary>A channel's values at the frames; null for a part the channel has no keys for.</summary>
    public readonly record struct ChannelKeys(Vector3[] Position, Quaternion[] Rotation, Vector3[] Scale);

    static Quaternion Turn(Quat q) => new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W).Normalized();

    /// <summary>
    /// One channel's values at <paramref name="nfr"/> frames from the clip's start to its end. A frame whose translation, rotation or
    /// scale is not finite (some kf keys are NaN) takes the node's rest translation and rotation and a zero scale: the client's
    /// NaN vertices draw nothing, and so does this.
    /// </summary>
    /// <param name="bad">scratch, <paramref name="nfr"/> long</param>
    public static ChannelKeys SampleChannel(KfAnimation kf, ModelData md, KfChannel ch, int bone, int nfr, bool[] bad)
    {
        bool anyBad = false;
        double At(int f) => kf.Duration * f / (nfr - 1);
        for (int f = 0; f < nfr; f++)
        {
            double t = At(f);
            bool ok = ch.S == null || double.IsFinite(ch.S(t));
            if (ok && ch.T != null) { var v = ch.T(t); ok = double.IsFinite(v.X + v.Y + v.Z); }
            if (ok && ch.R != null) { var q = ch.R(t); ok = double.IsFinite(q.X + q.Y + q.Z + q.W); }
            bad[f] = !ok; anyBad |= !ok;
        }
        var rest = anyBad ? ModelBuilder.ToGodot(md.Bones[bone].Rest) : Transform3D.Identity;
        Vector3[] pos = ch.T != null ? new Vector3[nfr] : null, scale = ch.S != null || anyBad ? new Vector3[nfr] : null;
        var rot = ch.R != null ? new Quaternion[nfr] : null;
        for (int f = 0; f < nfr; f++)
        {
            if (pos != null)
            {
                var v = ch.T(At(f));
                pos[f] = bad[f] ? rest.Origin : new Vector3((float)v.X, (float)v.Y, (float)v.Z);
            }
            if (rot != null)
            {
                var q = bad[f] ? rest.Basis.Orthonormalized().GetRotationQuaternion() : Turn(ch.R(At(f)));
                if (f > 0 && rot[f - 1].Dot(q) < 0) q = -q;
                rot[f] = q;
            }
            if (scale != null) scale[f] = Vector3.One * (bad[f] ? 0f : ch.S != null ? (float)ch.S(At(f)) : (float)md.Bones[bone].Rest.S);
        }
        return new ChannelKeys(pos, rot, scale);
    }

    /// <summary>
    /// The place a nif's controllers <paramref name="kf"/> give the rigid mesh <paramref name="m"/> at a time, relative to its place
    /// at rest: every node from its self root (<see cref="EquipApplier.SelfRootOf"/>) down to the mesh, each at its controller's
    /// value or at rest. Null when the item places the mesh without one, or no controller moves it.
    /// </summary>
    public static Func<double, Transform3D> Motion(KfAnimation kf, ModelData md, ModelMesh m, string selfName)
    {
        if (EquipApplier.SelfRootOf(md, m, selfName) is not { Key: var root }) return null;
        var chain = new List<int>();
        if (root == "root" || root.StartsWith("bone:", StringComparison.Ordinal))
            for (int b = m.ParentBone; b >= 0; b = md.Bones[b].Parent)
            {
                chain.Insert(0, b);
                if (root.Length > 5 && md.Bones[b].Name == root[5..]) break;
            }
        var own = kf.MeshTargets.Contains(m.Name) ? kf.Channels.GetValueOrDefault(m.Name) : null;
        if (own == null && !chain.Exists(b => kf.Channels.ContainsKey(md.Bones[b].Name))) return null;
        Transform3D At(double t)
        {
            var x = Transform3D.Identity;
            foreach (int b in chain) x *= NodeAt(kf.Channels.GetValueOrDefault(md.Bones[b].Name), md.Bones[b].Rest, t);
            return x * NodeAt(own, m.Local, t);
        }
        var inv = At(double.NaN).AffineInverse();     // NaN: every node at rest
        return t => inv * At(t);
    }

    /// <summary>A node's local transform at time <paramref name="t"/>: its controller's translation, rotation and scale, each at
    /// <paramref name="rest"/> where the controller has none (or at NaN, or with no controller).</summary>
    static Transform3D NodeAt(KfChannel ch, Xform rest, double t)
    {
        var r = ModelBuilder.ToGodot(rest);
        if (ch == null || double.IsNaN(t)) return r;
        var p = r.Origin;
        if (ch.T != null) { var v = ch.T(t); p = new Vector3((float)v.X, (float)v.Y, (float)v.Z); }
        var q = ch.R != null ? Turn(ch.R(t)) : r.Basis.Orthonormalized().GetRotationQuaternion();
        float s = ch.S != null ? (float)ch.S(t) : (float)rest.S;
        return new Transform3D(new Basis(q).Scaled(new Vector3(s, s, s)), p);
    }
}
