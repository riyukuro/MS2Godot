using System.Reflection;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Tests;

/// <summary>The mouse cursor a drawn window asks for over one of its places.</summary>
static class HostCursor
{
    static readonly MethodInfo at = typeof(NativeWindowHost).GetMethod("CursorAt", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <param name="x">In the window's own units.</param>
    public static uint Over(NativeWindowHost host, double x, double y) => (uint)at.Invoke(host, [x, y]);
}
