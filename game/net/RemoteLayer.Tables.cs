using Godot;

namespace Ms2Godot.Net;

// the other players as the crowd that is drawn from the shared tables (CrowdTables)
public sealed partial class RemoteLayer
{
    readonly System.Collections.Generic.List<Node3D> crowd = new();
    double crowdAt;

    void TickTables(float dt)
    {
        crowdAt += dt;
        if (crowdAt >= CrowdTables.CountEvery)
        {
            crowd.Clear();
            var camera = GetViewport()?.GetCamera3D();
            foreach (var a in users.Values)
                if (a.Root != null && IsInstanceValid(a.Root) && a.Root.IsVisibleInTree()) crowd.Add(a.Root);
            CrowdTables.Count(crowd, camera, crowdAt);
            crowdAt = 0;
        }
        CrowdTables.Step();
    }
}
