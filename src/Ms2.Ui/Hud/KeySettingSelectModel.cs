using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>What the drawn window of the control presets shows. <see cref="KeySettingSelectController"/> fills it.</summary>
public sealed class KeySettingSelectModel
{
    /// <summary>Builds the entity the controller opens.</summary>
    public Func<UiHost, AsObject> Opening;
    /// <summary>The window's size in stage units, with the title bar that is wider than its picture.</summary>
    public Func<(double Width, double Height)> Size = static () => (0, 0);
    public Action Changed = static () => { };
    /// <summary>A preset was picked: the mouse one.</summary>
    public Action<bool> Chosen = static _ => { };

    bool enabled = true;
    /// <summary>The key table is not locked.</summary>
    public bool Enabled
    {
        get => enabled;
        set { if (enabled == value) return; enabled = value; Changed(); }
    }
}
