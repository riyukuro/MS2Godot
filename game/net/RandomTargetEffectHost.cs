using Godot;
using Ms2.Audio;
using Ms2.Ui;

namespace Ms2Godot.Net;

/// <summary>
/// Field-side host for <see cref="RandomTargetEffectController"/> (CRandomTargetEffect @0x140aaaea0,
/// randomtargeteffect.cpp:159-235): spawns a kept effect on a Node3D anchored 150 units above the target PC or NPC,
/// toggles visibility, and stops/frees the effect on destroy.
/// </summary>
public sealed class RandomTargetEffectHost : IRandomTargetEffectHost
{
    const float HeightOffset = 150f;   // CRandomTargetEffect::UpdatePosition (randomtargeteffect.cpp:187)

    readonly Func<int, Node3D> resolveNode;
    readonly Func<string, Node3D, int, int> spawnKept;
    readonly Action<int> stopKept;
    readonly Dictionary<int, (Node3D Anchor, int Handle)> active = new();

    public RandomTargetEffectHost(Func<int, Node3D> resolveNode, Func<string, Node3D, int, int> spawnKept, Action<int> stopKept)
    {
        this.resolveNode = resolveNode;
        this.spawnKept = spawnKept;
        this.stopKept = stopKept;
    }

    public void Create(int objectId, string effectName)
    {
        Destroy(objectId);
        if (string.IsNullOrEmpty(effectName)) return;
        var parent = resolveNode(objectId);
        if (parent == null || !GodotObject.IsInstanceValid(parent)) return;
        var anchor = new Node3D { Name = $"RandomTargetEffect_{objectId}", Position = new Vector3(0f, HeightOffset, 0f), Visible = false };
        parent.AddChild(anchor);
        // NoticeMessage kRequest; kRequest.m_nObject = 0 (CasterSystem, randomtargeteffect.cpp:168)
        int handle = spawnKept(effectName, anchor, SoundMusicEffectState.CasterSystem);
        active[objectId] = (anchor, handle);
    }

    public void SetVisible(int objectId, bool visible)
    {
        if (active.TryGetValue(objectId, out var e) && e.Anchor != null && GodotObject.IsInstanceValid(e.Anchor))
            e.Anchor.Visible = visible;
    }

    public void Destroy(int objectId)
    {
        if (!active.Remove(objectId, out var e)) return;
        if (e.Handle != 0) stopKept(e.Handle);
        if (e.Anchor != null && GodotObject.IsInstanceValid(e.Anchor)) e.Anchor.QueueFree();
    }

    public void Clear()
    {
        foreach (var e in active.Values)
        {
            if (e.Handle != 0) stopKept(e.Handle);
            if (e.Anchor != null && GodotObject.IsInstanceValid(e.Anchor)) e.Anchor.QueueFree();
        }
        active.Clear();
    }
}
