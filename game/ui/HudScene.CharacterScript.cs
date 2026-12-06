using Godot;

namespace Ms2Godot.Ui;

/// <summary>The live run's title steps: the character window's title menu and the own name tag's name line.</summary>
public partial class HudScene
{
    /// <summary>The character window opened and its title menu's pick (the movie's OnTitleChange, UIMyInfoDialog::OnTitleChange
    /// @0x141a5a8d0); false when the window is not open.</summary>
    public bool TitleChangeScripted(int title)
    {
        if (!OpenMyInfoScripted()) return false;
        myInfo.OnCallback("OnTitleChange", new object[] { (double)title });    // the dialog's own callback: false (not raised), as the client's
        return true;
    }

    /// <summary>The own name tag's name line: the title prefix and the name (<see cref="OwnTagName"/>).</summary>
    public string OwnTagNameScripted() => OwnTagName();

    /// <summary>The title's name (FUN_141b720b0), "" for 0 or an unknown id.</summary>
    public string TitleNameScripted(int title) => title == 0 ? "" : hudModel?.Tables.TitleName(title) ?? "";
}
