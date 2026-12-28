using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The few shaders any field can need at any moment and no model of the load names: the particle quads in every blend and both
/// cull sides (a mirrored placement turns the side), the plain meshes' turned side, the strips of swooshes, ribbons, beams and
/// lightning, the ground markers, the bars, the drops and their blob shadows. Made ready once in a process, on a worker beside the first field's load.
/// </summary>
internal static class PlayShaders
{
    static Task ready;

    /// <summary>Starts the worker (the first call does; main thread).</summary>
    internal static void Start()
    {
        if (ready != null) return;
        _ = BlobShadow.InstancedShader;   // a file's first load wants the main thread
        _ = DropItemDraw.Caster;
        ready = Task.Run(Ready);
    }

    /// <summary>Waits for the worker: behind the loading screen, whose load outlasts it.</summary>
    internal static void Finish()
    {
        Start();
        ready.Wait();
    }

    static void Ready()
    {
        if (!EngineCalls.Enter()) return;
        var draws = new List<(Shader, ulong)>();
        try
        {
            foreach (var s in EffectInstance.QuadShaders()) draws.Add((s, EffectInstance.QuadFormat));
            foreach (var s in SwooshEffect.Shaders())
                foreach (ulong format in SwooshEffect.Formats) draws.Add((s, format));
            draws.Add((World.AoeTelegraphProjector.Shared, EffectInstance.QuadFormat));
            draws.Add((CombatLayer.BarShader, EffectInstance.QuadFormat));
            draws.Add((BlobShadow.InstancedShader, EffectInstance.QuadFormat));
            draws.Add((DropItemDraw.Shader, DropItemDraw.Format));
            draws.Add((DropItemDraw.Caster, DropItemDraw.Format));
            foreach (var (s, _) in draws) ShaderStore.Ready(s);
            // their vertex format is each mesh's own: translated only
            foreach (var s in EffectInstance.MirroredMeshShaders()) ShaderStore.Ready(s);
        }
        finally { EngineCalls.Leave(); }
        ModelBuilder.ReadyDraws(draws);
    }
}
