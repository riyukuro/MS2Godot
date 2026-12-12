using Godot;

namespace Ms2Godot.Net;

// The own pc's StateGlide kept effects (the row's effectIdle / effectRun), the part of the glide (Player.StartGlide) that needs
// the field's effect layer.
public partial class LiveSession
{
    object glideEffectScope;   // the field's effect layer the kept glide effect is of

    /// <summary>The live run's count of the glide effects started, and the last name.</summary>
    internal int GlideEffects;
    internal string LastGlideEffect;

    /// <summary>StateGlide::vfunc_4 / vfunc_9 (stateglide.cpp:144-149, :238-262): the row's effect started at the own pc
    /// (SetActor, bFlag31) and kept as m_nEffect; its id, 0 for an empty name or one that did not spawn. The request writes
    /// kind 0 (query.m_nObject = 0, stateglide.cpp:146, :240, :255) over the constructor's 9
    /// (unit_140a52ef0_noticemessageaccessors.cpp:21-25), so it plays at 0 (FUN_1411a49c0, effectservice.cpp:1252-1267): never out
    /// of view, onlyCasterMyPC parts skipped; the owner is still the PC (the actor), as the skin window's glide.</summary>
    int StartGlideEffect(string name)
    {
        if (string.IsNullOrEmpty(name) || player == null || !IsInstanceValid(player) || player.Visual == null) return 0;
        int id = SpawnKeptEffect(name, player.Visual, Ms2.Audio.SoundMusicEffectState.CasterSystem);
        glideEffectScope = remote?.KeptEffectScope;
        GlideEffects++;
        LastGlideEffect = name;
        if (LiveCheck) GD.Print($"live: glide effect {name}{(id == 0 ? " did not spawn" : "")}");
        return id;
    }

    /// <summary>CEffectService::FUN_1411a6060 of the kept glide effect (stateglide.cpp:197-201, :240-244), when it is of the
    /// field it was started in (a field move has dropped it already).</summary>
    void StopGlideEffect(int id)
    {
        if (id != 0 && ReferenceEquals(glideEffectScope, remote?.KeptEffectScope)) StopKeptEffect(id);
    }
}
