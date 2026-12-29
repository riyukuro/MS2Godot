using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;

namespace Ms2Godot.Net;

/// <summary>
/// The dress in pieces: a mesh with its material and textures (<see cref="WarmStep"/>), or one worn item (<see cref="DressSteps"/>), so
/// that a body that waits off screen (RemoteLayer's held players) is made over a few frames and shown whole.
/// </summary>
public sealed partial class EquipApplier
{
    /// <summary>A model a taken prep brought, whose meshes the dress will ask for.</summary>
    internal readonly record struct WarmModel(ModelData Md, bool[] Drawn, BuilderMeshes Shared, string FxEntry);

    /// <summary>The meshes of a model the prep listed go on its list; <paramref name="self"/>: the asset's self node, whose meshes
    /// alone are drawn (<see cref="Attach"/>).</summary>
    void Warm(GearPrep p, GearModel m)
    {
        if (m.FxEntry != null)
        {
            if (Ui.EffectNif.MeshesOf(mb, packs, m.FxEntry) is { } fx) p.Warm.Add(new(fx.Md, null, fx.Meshes, m.FxEntry));
        }
        else if (m.RideId != 0)
        {
            if (Mount.MeshesOf(packs, m.RideId, m.MountGender) is { } mount) p.Warm.Add(new(mount.Md, null, mount.Meshes, null));
        }
        else if (m.Key != null && m.Body == null && nifs.GetValueOrDefault(m.Key) is { } md)
        {
            var drawn = p.SelfNodes.TryGetValue(m.Key, out var self) && !string.IsNullOrEmpty(self) ? md.SelfCollected(self) : null;
            p.Warm.Add(new(md, drawn != null && System.Array.IndexOf(drawn, true) >= 0 ? drawn : null, null, null));
        }
    }

    /// <summary>Makes the next mesh a taken prep's dress will ask for, with its material and textures; false when all are here.</summary>
    public bool WarmStep(GearPrep p)
    {
        for (; p.WarmAt < p.Warm.Count; p.WarmAt++, p.WarmMesh = 0)
        {
            var w = p.Warm[p.WarmAt];
            var table = w.Shared?.For(mb) ?? meshes;
            while (p.WarmMesh < w.Md.Meshes.Count)
            {
                int k = p.WarmMesh++;
                if (w.Drawn != null && !w.Drawn[k]) continue;
                if (mb.MakeMesh(w.Md.Meshes[k], table, w.FxEntry)) return true;
            }
        }
        return false;
    }

    /// <summary>Taken preps whose player left, or changed again, before their meshes were made: the models are in the cache, so the next
    /// wearer's prep reads and decodes nothing, and would decode their textures in the frame if these were let go.</summary>
    readonly Queue<GearPrep> loose = new();

    /// <summary>How many of them there are.</summary>
    public int Loose => loose.Count;

    /// <summary>One mesh of those, when the frame has time; false when there is none.</summary>
    public bool WarmLoose()
    {
        while (loose.TryPeek(out var p))
        {
            if (WarmStep(p)) return true;
            Release(loose.Dequeue());
        }
        return false;
    }

    /// <summary>The layer goes: their pixels are let go.</summary>
    public void DropLoose() { while (loose.TryDequeue(out var p)) Release(p); }
}
