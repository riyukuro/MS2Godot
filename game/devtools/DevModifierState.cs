namespace Ms2Godot;

/// <summary>
/// The modifier keys a dev endpoint input request holds. Godot buffers parsed input events (accumulated input), so a
/// scripted key hold that arrives in the same frame as a mouse request is not yet visible to Input.IsKeyPressed: the held
/// scripted keys are kept here as well, so the mouse request does not synthesize and then release a modifier the script holds.
/// </summary>
public sealed class DevModifierState
{
    public readonly record struct Mods(bool Shift, bool Ctrl, bool Alt, bool Meta)
    {
        public static Mods operator |(Mods a, Mods b) => new(a.Shift | b.Shift, a.Ctrl | b.Ctrl, a.Alt | b.Alt, a.Meta | b.Meta);
        public Mods Without(Mods held) => new(Shift && !held.Shift, Ctrl && !held.Ctrl, Alt && !held.Alt, Meta && !held.Meta);
    }

    Mods scripted;

    /// <summary>A scripted press or release of a modifier key (<c>input key=Shift pressed=true</c>).</summary>
    public void Key(string name, bool down)
    {
        switch (name)
        {
            case "Shift": scripted = scripted with { Shift = down }; break;
            case "Ctrl": scripted = scripted with { Ctrl = down }; break;
            case "Alt": scripted = scripted with { Alt = down }; break;
            case "Meta": scripted = scripted with { Meta = down }; break;
        }
    }

    /// <summary>The modifiers a mouse request carries (<paramref name="requested"/> where the request names one, else what is held
    /// by the real keyboard or a scripted hold) and the ones it must press and release itself (requested, not held).</summary>
    public (Mods Effective, Mods Synthesize) Resolve(Mods realHeld, bool? shift, bool? ctrl, bool? alt, bool? meta)
    {
        var held = realHeld | scripted;
        var effective = new Mods(shift ?? held.Shift, ctrl ?? held.Ctrl, alt ?? held.Alt, meta ?? held.Meta);
        return (effective, effective.Without(held));
    }
}
