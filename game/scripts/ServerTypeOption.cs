using Godot;

namespace Ms2Godot;

/// <summary>
/// Sets the server type the feature levels are read for before any scene reads one (autoload): the client's
/// <c>-env:&lt;type&gt;</c> argument (unit_1414b1230.cpp:318-319, FUN_1414b1f10) or the [game] env setting
/// (<see cref="Settings.ServerType"/>). Without either the type stays Live.
/// </summary>
public partial class ServerTypeOption : Node
{
    public override void _EnterTree()
    {
        var type = Settings.ServerType;
        if (string.IsNullOrEmpty(type)) return;
        Ms2.Ui.LobbyFeatures.SetServerTypeName(type);
        GD.Print("server type " + Ms2.Ui.LobbyFeatures.ServerType + " (feature levels)");
    }
}
