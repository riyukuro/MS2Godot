using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2Godot.Flow;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/multisample_option.tscn) of the antialiasing option on the viewport the world is drawn in (the root):
/// the option file's multisamplingIdx 2 (4x, FBMODE_MULTISAMPLES_4) gives the root viewport Msaa4X once the game's
/// startup has run (GameFlow, as MS2RenderService::CreateRendererSized makes the renderer with it,
/// ms2renderservice.cpp:601-603), and the glow viewport stays without multisampling (MULTISAMPLE_NONE,
/// postprocessingservice.cpp:2520-2540). Then the graphic page's save (FUN_14124ce20, gameoption.cpp:1329-1338) with
/// 2x, off and 4x through the game's own option host sets the root viewport at once each time.
///   godot-mono --headless --path . res://tests/multisample_option.tscn -- --options-file &lt;fresh file&gt;
/// --options-file is a user argument (after "--"): the check writes the option file, so it quits with 2 without one rather
/// than write the shared user file. Quits with 0 when it holds, else 1.
/// </summary>
public partial class MultisampleOptionCheck : Node
{
    public override void _Ready()
    {
        bool optionsFile = System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--options-file") >= 0;
        if (!optionsFile)
        {
            GD.Print("multisample option: FAIL no --options-file after \"--\": the check would write the shared user option file");
            GetTree().Quit(2);
            return;
        }
        GameOptions.Load();
        GameOptions.Current.GraphicOption.MultisamplingIndex = 2;
        GameOptions.Save();
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new MultisampleOptionDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the flow's scene changes.</summary>
public partial class MultisampleOptionDriver : Node
{
    int fails;

    void Check(bool ok, string what)
    {
        if (!ok) fails++;
        GD.Print($"multisample option: {(ok ? "ok" : "FAIL")} {what}");
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var root = GetTree().Root;
        for (int i = 0; i < 600 && root.GetNodeOrNull<GameFlow>("GameFlow") == null; i++) await Frames(1);
        await Frames(2);
        Check(root.GetNodeOrNull<GameFlow>("GameFlow") != null, "the game flow started");
        Check(root.Msaa3D == Viewport.Msaa.Msaa4X, $"startup with multisamplingIdx 2: root viewport {root.Msaa3D}, want Msaa4X");
        var cam = new Camera3D();
        AddChild(cam);
        var glow = GlowPass.Attach(this, cam);
        await Frames(1);
        Check(glow.Msaa3D == Viewport.Msaa.Disabled, $"glow viewport {glow.Msaa3D}, want Disabled");
        using (var packs = new PackSet(Settings.DataDir))
        {
            var host = new GameOptionHost(this, packs, s => s);
            var page = (GraphicOptionPage)new GameOptionDialog(host).Page(6);
            page.State = GameOptions.Current.GraphicOption.Clone();
            foreach (var (index, want) in new[] { (1, Viewport.Msaa.Msaa2X), (0, Viewport.Msaa.Disabled), (2, Viewport.Msaa.Msaa4X) })
            {
                page.State.MultisamplingIndex = index;
                page.Save();
                Check(root.Msaa3D == want && GameOptions.Current.GraphicOption.MultisamplingIndex == index,
                      $"saved multisamplingIdx {index}: root viewport {root.Msaa3D}, want {want}; stored {GameOptions.Current.GraphicOption.MultisamplingIndex}");
            }
        }
        GD.Print($"multisample option: {(fails == 0 ? "ok" : "FAIL")}, {fails} failures");
        GetTree().Quit(fails == 0 ? 0 : 1);
    }
}
