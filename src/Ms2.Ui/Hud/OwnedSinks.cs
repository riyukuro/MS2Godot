using System;
using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>The callbacks a scene hands to a longer-lived object (the live session outlives every HUD scene, which a field move
/// replaces). <see cref="Own{T}"/> sets one and remembers how to take it back; <see cref="ReleaseAll"/> clears each one that is still
/// this owner's, never one a newer scene has set since.</summary>
public sealed class OwnedSinks
{
    readonly List<Action> releases = new();

    public int Count => releases.Count;

    public void Own<T>(Action<T> set, Func<T> get, T mine) where T : class
    {
        set(mine);
        releases.Add(() => { if (ReferenceEquals(get(), mine)) set(null); });
    }

    public void ReleaseAll()
    {
        foreach (var r in releases) r();
        releases.Clear();
    }
}
