using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>UIWebBrowserBase 0x4e6a Navigate(url, true) for this client: the address opens in the system browser (see <see cref="WebPage"/>).</summary>
public static class WebBrowser
{
    public static void Navigate(string url)
    {
        string target = WebPage.Target(url);
        if (target == null) { GD.Print($"web: nothing to open for \"{url}\""); return; }
        GD.Print($"web: {target}");
        Open(target);
    }

    /// <summary>UIObject::vfunc_45 "externalWeb" (uiobject.cpp:128) -> FUN_1418fe1c0 (offscreenwebbrowser.cpp:76): the external
    /// browser opens the address; the same http and https gate as <see cref="Navigate"/>.</summary>
    public static void OpenExternal(string url) => Navigate(url);

    /// <summary>The system browser opens <paramref name="target"/>; with the environment variable MS2_SHELL_OPEN_LOG set to a
    /// file, the address is appended to that file instead and no browser starts (for a check on a display nobody watches).</summary>
    static void Open(string target)
    {
        string log = System.Environment.GetEnvironmentVariable("MS2_SHELL_OPEN_LOG");
        if (!string.IsNullOrEmpty(log)) { System.IO.File.AppendAllText(log, target + "\n"); return; }
        OS.ShellOpen(target);
    }
}
