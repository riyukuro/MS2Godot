namespace Ms2.Ui.Hud;

/// <summary>A symbol for the name over the player's head. A <see cref="Locked"/> one is not earned yet; <see cref="Buff"/> tells what wearing
/// it does, null when it does nothing.</summary>
public readonly record struct NameSymbol(ushort Id, string Icon, bool Locked, string Title, string Text, string Buff);

/// <summary>The symbols as their window holds them: which there are and which one is chosen. The choice counts once OK is pressed.</summary>
public sealed class NametagSymbolView : WindowView
{
    public Action Moved = static () => { };
    public IReadOnlyList<NameSymbol> Symbols { get; private set; } = [];
    public int Chosen { get; private set; }

    public void Set(IReadOnlyList<NameSymbol> symbols, int chosen) { (Symbols, Chosen) = (symbols, chosen); Moved(); }
    public void Choose(int row)
    {
        if (row == Chosen || (uint)row >= (uint)Symbols.Count) return;
        Chosen = row;
        Moved();
    }

    public void Accept() { if (Chosen < Symbols.Count) Tell("onOk", (int)Symbols[Chosen].Id); else Cancel(); }
    public void Cancel() => Tell("onCancel");
}
