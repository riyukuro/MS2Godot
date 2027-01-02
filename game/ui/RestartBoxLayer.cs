using Godot;
using Ms2.Ui.Launch;

namespace Ms2Godot.Ui;

/// <summary>
/// Keeps the message box of the wait for a server that starts again (<see cref="RestartBox"/>) over the login screen. It lies under the
/// tree's root, so it goes on when the login scene is made anew under it.
/// </summary>
public sealed partial class RestartBoxLayer : Node
{
    const double LookSeconds = 0.2;

    static RestartBoxLayer instance;

    RestartBox box;
    double since = LookSeconds;

    public static bool IsOpen => instance is { box.Over: false } && IsInstanceValid(instance);

    /// <summary>Shows the wait until it ends. One that is still open ends first.</summary>
    public static void Show(Node any, RestartWait wait)
    {
        Drop();
        // without the client's data there is no box, and nothing that could end the wait
        if (MessageBoxLayer.Ensure(any) == null) { wait.Answer(); return; }
        var layer = new RestartBoxLayer { Name = "RestartBoxLayer", ProcessMode = ProcessModeEnum.Always, box = new RestartBox(wait) };
        layer.box.Gone += layer.Leave;
        instance = layer;
        any.GetTree().Root.CallDeferred(Node.MethodName.AddChild, layer);
    }

    /// <summary>The login screen goes.</summary>
    public static void Drop()
    {
        if (IsOpen) instance.box.Drop();
    }

    public override void _Process(double delta)
    {
        // the box first comes with the login screen: the way there closes every box
        if ((since += delta) < LookSeconds || GetTree().CurrentScene is not LoginScene) return;
        since = 0;
        box.Tick();
    }

    public override void _ExitTree()
    {
        if (!box.Over) box.Drop();
    }

    void Leave()
    {
        if (instance == this) instance = null;
        QueueFree();
    }
}
