namespace Ms2.Ui.Hud;

/// <summary>What of the abilities changed for the window that shows them.</summary>
[Flags]
public enum TraitChange { None = 0, List = 1, Points = 2, Reset = 4 }

/// <summary>An ability a point is spent on. <see cref="Locked"/>: the player's level is below <see cref="Level"/>.</summary>
public sealed class Trait(int id, string icon, int level, bool locked, bool learned)
{
    public readonly int Id = id, Level = level;
    public readonly string Icon = icon;
    public readonly bool Locked = locked;
    public bool Learned = learned;
}

/// <summary>Abilities of one kind, by the level they open at.</summary>
public sealed record TraitKind(int Id, string Name, IReadOnlyList<Trait> Traits);

/// <summary>The abilities as their window holds them: the kinds and what of them is learned, the points that are left, when they can be
/// reset, and what a press reports.</summary>
public sealed class CharacterAbilityView : WindowView
{
    public Action<TraitChange> Moved = static _ => { };
    public Func<int, bool> Learning = static _ => false;
    public Func<bool> Resetting = static () => false;
    /// <summary>The tooltips of an ability and of a kind.</summary>
    public Func<string, int, IDictionary<string, object>> Tip = static (_, _) => null;

    /// <summary>What must be done before the abilities open; empty when they are open.</summary>
    public string Shut { get; private set; } = "";
    public void SetShut(string text) { (Shut, Kinds) = (text, []); Moved(TraitChange.List); }

    public IReadOnlyList<TraitKind> Kinds { get; private set; } = [];
    public void SetKinds(IReadOnlyList<TraitKind> kinds) { (Kinds, Shut) = (kinds, ""); Moved(TraitChange.List); }
    public Trait Find(int id)
    {
        foreach (var k in Kinds) foreach (var t in k.Traits) if (t.Id == id) return t;
        return null;
    }
    public void SetLearned(int id) { if (Find(id) is { } t) t.Learned = true; Moved(TraitChange.List); }

    /// <summary>The points that are left, as the game writes them, and whether there is one.</summary>
    public string Points { get; private set; } = "";
    public void SetPoints(string text) { if (text == Points) return; Points = text; Moved(TraitChange.Points); }

    /// <summary>A reset has to wait for <see cref="Wait"/>.</summary>
    public bool Cooling { get; private set; }
    public string Wait { get; private set; } = "";
    public bool AnyLearned { get; private set; }
    public void SetReset(bool cooling, string wait, bool any)
    {
        if (cooling == Cooling && wait == Wait && any == AnyLearned) return;
        (Cooling, Wait, AnyLearned) = (cooling, wait, any);
        Moved(TraitChange.Reset);
    }

    public bool CanLearn(int id) => Find(id) is { Locked: false, Learned: false } && !Learning(id);
    public void PickLearn(int id)
    {
        if (!CanLearn(id)) return;
        Tell("onAddButton", (uint)id);
        Moved(TraitChange.List);
    }
    public bool CanReset => Shut.Length == 0 && (Cooling || AnyLearned) && !Resetting();
    public void PickReset() { if (CanReset) Tell("onResetButton"); }
    public void Again(TraitChange what) => Moved(what);
}
