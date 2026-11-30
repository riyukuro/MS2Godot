using System;

namespace Ms2.Ui;

/// <summary>
/// A state's kept effect id (CEffectService::FUN_1411a49c0's return, a state's m_nEffect) with the effect layer it is of, and the
/// state's exit that stops it (CEffectService::FUN_1411a6060, e.g. StateDead::vfunc_5, statedead.cpp:179-185). A field move drops
/// the layer's effects and a new layer numbers its ids again, so the stop is only sent while the layer is the one the id came from.
/// </summary>
public sealed class KeptEffectHandle
{
    int id;
    object scope;

    /// <summary>The kept id, 0 for none.</summary>
    public int Id => id;

    /// <summary>The effect started: its id and the layer it is of. An id of 0 (it did not spawn) keeps nothing.</summary>
    public void Start(int effectId, object effectScope)
    {
        id = effectId;
        scope = effectId != 0 ? effectScope : null;
    }

    /// <summary>The state's exit: the stop is sent for a kept id of <paramref name="currentScope"/>'s layer, and the handle is
    /// cleared either way. True when a stop was sent.</summary>
    public bool Stop(object currentScope, Action<int> stop)
    {
        bool send = id != 0 && ReferenceEquals(scope, currentScope);
        int sent = id;
        id = 0;
        scope = null;
        if (send) stop(sent);
        return send;
    }
}
