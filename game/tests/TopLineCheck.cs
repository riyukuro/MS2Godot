using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/top_line.tscn, with a display) of two faults of the HUD's upper edge and the options:
/// - the frame rate line with an announcement running below the bar: the two do not lie over each other (<c>--shot-dir</c>: a picture);
/// - the options opened three times, more than the voices' retry time apart: the engine logs no error of its text-to-speech, also
///   without a speech service on the system.
/// <c>--size WxH</c> sets the window. Quits with 0 when all hold, else 1.
/// </summary>
public partial class TopLineCheck : Node
{
    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        var driver = new TopLineDriver();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i] == "--shot-dir") driver.Shots = args[i + 1];
            if (args[i] == "--size" && args[i + 1].Split('x') is [var w, var h]) GetTree().Root.Size = new Vector2I(int.Parse(w), int.Parse(h));
        }
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, driver);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change.</summary>
public partial class TopLineDriver : Node
{
    sealed partial class SpeechErrors : Logger
    {
        public int Count;
        public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
            Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
        {
            if (file.Contains("tts_")) Interlocked.Increment(ref Count);
        }
    }

    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    public string Shots;
    readonly SpeechErrors speech = new();
    int failures;

    void Check(bool ok, string what)
    {
        if (!ok) failures++;
        GD.Print("top line: " + (ok ? "OK " : "FAIL ") + what);
    }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    public override async void _Ready()
    {
        OS.AddLogger(speech);
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        OS.RemoveLogger(speech);
        GD.Print($"top line: {(failures == 0 ? "all hold" : failures + " FAILED")}");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    static double EntityAt(PerformanceDialogController c, string name) => Ms2.Avm2.Rt.ToNumber(c.Host.Get(c.Host.Entity, name));

    async Task Run()
    {
        ulong end = Time.GetTicksMsec() + 300_000;
        while (GetTree().CurrentScene is not HudScene || !Field.LoadComplete)
        {
            if (Time.GetTicksMsec() > end) { Check(false, "the HUD did not come up"); return; }
            await Frame();
        }
        for (int i = 0; i < 60; i++) await Frame();
        var hud = (HudScene)GetTree().CurrentScene;
        object Get(string name) => typeof(HudScene).GetField(name, All)!.GetValue(hud);

        var bar = (UpperHudController)Get("upperHudSide");
        if (!hud.PerformanceShowScripted(true)) { Check(false, "the frame rate line did not open"); return; }
        bar.SetNotice("An announcement that runs along below the bar, long enough to reach the left edge");
        await Seconds(8);
        var line = (PerformanceDialogController)Get("performance");
        var text = (Ms2.Avm2.Flash.AsDisplayObject)line.Host.FindNamed("m_text");
        double x = EntityAt(line, "x") + text.x, y = EntityAt(line, "y") + text.y;
        GD.Print($"top line: '{line.Text}' at {x:0.#},{y:0.#}, {text.width:0.#}x{text.height:0.#}");
        Check(y + text.height <= NativeUpperHud.NoticeY || x >= NativeUpperHud.NoticeW, "the frame rate is clear of the announcement line");
        if (Shots != null)
        {
            Directory.CreateDirectory(Shots);
            GetViewport().GetTexture().GetImage().SavePng(Path.Combine(Shots, "top_line.png"));
        }

        var open = typeof(HudScene).GetMethod("OpenGameOption", All);
        for (int i = 0; i < 3; i++)
        {
            open!.Invoke(hud, [0]);
            await Seconds(3);
            bool voices = GameTts.Available;   // what the rows for speech ask
            var host = (GameOptionHost)Get("optionHost");
            Check(host is { IsClosed: false }, $"the options are open ({(voices ? "with" : "no")} system voices)");
            host?.Movie?.Close();
            await Seconds(3);
        }
        Check(speech.Count == 0, $"errors of the engine's text-to-speech: {speech.Count}");
    }
}
