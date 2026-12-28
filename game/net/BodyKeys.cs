using Godot;

namespace Ms2Godot.Net;

/// <summary>Hands the text keys the field's players and their ridings threw this frame to the bodies: after the AnimationPlayers
/// (process priority 0) and before what reads the bodies' poses (<see cref="RemotePoses"/>, 500).</summary>
public sealed partial class BodyKeys(RemoteLayer layer) : Node
{
    public const int Priority = 400;

    public BodyKeys() : this(null) { }

    public override void _Process(double delta) => layer?.TakeBodyKeys();
}
