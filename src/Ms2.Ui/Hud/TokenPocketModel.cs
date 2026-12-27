using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>One currency of the token pocket: its sign, what the player has of it, and the key of the text that says what it is.</summary>
public readonly record struct TokenPocketRow(int Currency, string Icon, int VSpace, string TextKey, string Amount);

/// <summary>What the token pocket shows, for the two drawn forms of it. <see cref="TokenPocketController"/> fills it.</summary>
public sealed class TokenPocketModel
{
    /// <summary>Builds the entity the controller opens.</summary>
    public Func<UiHost, AsObject> Opening;
    /// <summary>The window's size in stage units.</summary>
    public Func<(double Width, double Height)> Size = static () => (0, 0);
    /// <summary>The window lies over the whole stage (the form for fingers).</summary>
    public bool CoversStage { get; init; }
    public Action Changed = static () => { };
    /// <summary>The number of rows changed, and with it the window's height.</summary>
    public Action Resized = static () => { };

    readonly List<TokenPocketRow> rows = new();
    public IReadOnlyList<TokenPocketRow> Rows => rows;

    public void SetRows(IEnumerable<TokenPocketRow> now)
    {
        int had = rows.Count;
        rows.Clear();
        rows.AddRange(now);
        if (rows.Count != had) Resized();
        Changed();
    }

    /// <summary>What the player has of a row's currency.</summary>
    public void SetAmount(int index, string amount)
    {
        if (rows[index].Amount == amount) return;
        rows[index] = rows[index] with { Amount = amount };
        Changed();
    }
}
