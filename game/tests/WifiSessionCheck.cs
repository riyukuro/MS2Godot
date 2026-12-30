using System.Reflection;
using Godot;
using Ms2.Net;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/wifi_session.tscn): the session asks for an awake Wi-Fi (<see cref="AndroidFiles.WifiAwake"/>) while a
/// connection is open, and no longer once it closed, also where the closed login stays the session's (a refused login leaves the player on
/// the login page), nor after the session left the tree. Quits with 0 when all hold, else 1.
/// </summary>
public partial class WifiSessionCheck : Node
{
    public override async void _Ready()
    {
        int fails = 0;
        var live = new LiveSession();
        AddChild(live);
        async System.Threading.Tasks.Task Wants(bool want, string when)
        {
            for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (AndroidFiles.WifiWanted == want) return;
            fails++;
            GD.Print($"wifi_session FAIL: {when}: wanted {AndroidFiles.WifiWanted}");
        }
        TcpTransport Login()
        {
            var t = new TcpTransport();
            typeof(LiveSession).GetField("login", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(live, t);
            return t;
        }
        await Wants(false, "no connection");
        var refused = Login();
        await Wants(true, "a login");
        refused.Dispose();
        await Wants(false, "the login closed");
        Login();
        await Wants(true, "the next login");
        RemoveChild(live);
        await Wants(false, "the session left");
        live.Free();
        GD.Print(fails == 0 ? "wifi_session OK" : $"wifi_session {fails} failures");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }
}
