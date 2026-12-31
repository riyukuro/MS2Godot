using Godot;

namespace Ms2Godot;

static partial class AndroidFiles
{
    static bool wifiWanted, wifiPaused, wifiAsked;
    static GodotObject wifiLock;   // the Java thread's
    /// <summary>A session wants it awake (the test's view, on any system).</summary>
    internal static bool WifiWanted => wifiWanted;

    /// <summary>
    /// Ours, not in the client: a phone's Wi-Fi sleeps between packets to save power, and what the server sends waits in the router until it
    /// wakes, up to a few hundred milliseconds. While a session runs and the app is in front, Android is asked to keep it awake
    /// (WifiManager.WIFI_MODE_FULL_LOW_LATENCY). Without Wi-Fi the request does nothing. Main thread; cheap to call each frame.
    /// </summary>
    public static void WifiAwake(bool session) { if (session != wifiWanted) { wifiWanted = session; SetWifi(); } }

    /// <summary>The app goes to the background or comes back. The frames stop there, so this is not left to <see cref="WifiAwake"/>.</summary>
    public static void WifiPaused(bool paused) { wifiPaused = paused; SetWifi(); }

    static void SetWifi()
    {
        bool on = wifiWanted && !wifiPaused;
        if (on == wifiAsked || !OperatingSystem.IsAndroid()) return;
        wifiAsked = on;
        Java.Tell(() =>
        {
            const int LowLatency = 4;   // WifiManager.WIFI_MODE_FULL_LOW_LATENCY, Android 10: the least the app runs on
            if (wifiLock == null)
            {
                if (!on) return;
                using var app = App();
                using var wifi = app.Call("getSystemService", "wifi").AsGodotObject();
                wifiLock = wifi?.Call("createWifiLock", LowLatency, "ms2godot:session").AsGodotObject();
                if (wifiLock == null) { EngineCalls.Warn("Android: no Wi-Fi lock" + (Thrown() is { } none ? ": " + none : "")); return; }
                wifiLock.Call("setReferenceCounted", false);
            }
            wifiLock.Call(on ? "acquire" : "release");
            if (Thrown() is { } why) EngineCalls.Warn("Android: Wi-Fi lock: " + why);
        });
    }
}
