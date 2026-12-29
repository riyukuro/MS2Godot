using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// The first start prepares the client's data for a minute and more behind one picture and one bar. The window has to answer
/// meanwhile: what reads files, asks the system or waits for the renderer is on a worker, and what must run on the main thread
/// comes in short pieces (the HUD: res://tests/hud_build_frames.tscn).
/// </summary>
public class FirstStartWindowTests
{
    static string Read(string rel) => File.ReadAllText(Path.Combine(GameDir(), rel)).Replace("\r\n", "\n");

    /// <summary>A method's text, from its head to the closing brace in the head's column.</summary>
    static string Method(string code, string head)
    {
        int at = code.IndexOf(head, StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0), head);
        int end = code.IndexOf("\n    }\n", at, StringComparison.Ordinal);
        return Regex.Replace(code[at..end], @"//[^\n]*", "");
    }

    [Test]
    public void TheClientsFilesAreOpenedOnTheWorkerAfterThePicture()
    {
        string build = Method(Read("scripts/SetupScreen.cs"), "void PrepareUiCode(");
        int worker = build.IndexOf("Task.Run(", StringComparison.Ordinal);
        Assert.That(worker, Is.GreaterThan(0));
        string before = build[..worker];
        Assert.That(before, Does.Contain("backdrop.ShowProgress("), "the picture and its bar come first");
        foreach (var read in new[] { "PackSet.", "DataCache.ReadTables", "SetTipPacks", "StringTable(", "UiCode.Load(", "UiCode.Bring(" })
            Assert.That(before, Does.Not.Contain(read), "read on the main thread before the first picture");
        Assert.That(build[worker..], Does.Contain("PackSet.Shared(data)").And.Contain("FieldContents.ReadTips(").And.Contain("UiCode.Bring(data)"));
    }

    [Test]
    public void TheCompilerGivesWayToTheGame() =>
        Assert.That(Read("scripts/PrecompiledImage.cs"), Does.Contain("p.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal"));

    [Test]
    public void OnlyGpuDriverAsksForTheDriver()
    {
        var asks = Directory.EnumerateFiles(GameDir(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(GameDir(), f).StartsWith(".godot", StringComparison.Ordinal))
            .Where(f => Regex.Replace(File.ReadAllText(f), @"//[^\n]*", "").Contains("GetVideoAdapterDriverInfo", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f)).ToArray();
        Assert.That(asks, Is.EqualTo(new[] { "GpuDriver.cs" }), "the question starts other programs or waits seconds for the system: one worker asks it once");
    }

    [Test]
    public void TheFieldsLoadWaitsForTheHudBuiltBehindTheCover()
    {
        Assert.That(Read("scripts/Field.cs"), Does.Contain("while (!loadTask.IsCompleted || Ui.HudScene.Building) await NextFrame();"));
        string ready = Method(Read("ui/HudScene.cs"), "public override void _Ready()");
        Assert.That(ready.IndexOf("Building = Field.SetupCover != null;", StringComparison.Ordinal),
            Is.GreaterThan(0).And.LessThan(ready.IndexOf("AddChild(fieldScene", StringComparison.Ordinal)), "set before the field's load looks at it");
        Assert.That(Method(Read("ui/HudScene.cs"), "async void BuildInFrames()"), Does.Match(@"finally\s*\{\s*Building = false;"), "also after an error: the field waits for it");
    }

    [Test]
    public void AShaderWhosePipelinesMayStillCompileIsNotFreed()
    {
        string code = Read("scripts/ShaderFormWarm.cs");
        Assert.That(Method(code, "void Work(int self)"), Does.Not.Contain("using var shader").And.Contain("held.Add(shader)"),
            "the renderer's frame waits for the compiles of a shader that is freed");
        Assert.That(Method(code, "void LetGoHeld()"), Does.Match(@"if \(!PathTracer\.PipelinesCompiling\)\s*while \(held\.TryTake"));
    }

    [Test]
    public void TheQuitWaitsForTheStandInsOfAShaderForm()
    {
        string store = Read("scripts/ShaderStore.cs"), seen = Method(store, "static async Task<bool> LetGoOnceSeen(");
        Assert.That(seen, Does.Contain("|| EngineCalls.Closed)").And.Not.Contain("EngineCalls.Enter()"),
            "an instance left to the renderer's own end has lost its material by then: errors, and a double free that kept the closed game running");
        Assert.That(seen.IndexOf("EngineCalls.Leave()", StringComparison.Ordinal), Is.GreaterThan(seen.LastIndexOf("await ", StringComparison.Ordinal)));
        Assert.That(Method(store, "internal static Task<bool> SeenOnLayer("), Does.Contain("if (EngineCalls.Enter()) return Task.Run(() => LetGoOnceSeen("));
    }

    [Test]
    public void ThePortraitsShadersAndPassesAreCompiledBeforeItIsMade()
    {
        string hud = Read("ui/HudScene.cs"), menu = Method(hud, "async void PortraitInFrames()");
        int made = menu.IndexOf("PortraitView.Create(", StringComparison.Ordinal);
        Assert.That(made, Is.GreaterThan(0));
        Assert.That(menu[..made], Does.Contain("PortraitView.ReadyShaders(gear)").And.Contain("shaders.IsCompleted").And.Contain("passes.IsCompleted"),
            "else the frame that shows it compiles them (0.4 s on the render thread, over a second without a graphics card)");
        Assert.That(Method(hud, "IEnumerable<System.Threading.Tasks.Task> BuildScene()"), Does.Contain("passes = Ms2Bloom.ReadyAhead();").And.Contain("PortraitInFrames();"));
        Assert.That(Read("scripts/PipelineWarmup.cs"), Does.Contain("Ui.HudScene { PortraitComes: true }"), "the warm-up is not over before the portrait has been drawn");
        Assert.That(Method(hud, "IEnumerable<System.Threading.Tasks.Task> GameMenu("), Does.Not.Contain("Portrait"), "the field's load would stand still for two seconds of the portrait's files and shaders");
    }

    [Test]
    public void ABuildThatHangsOrIsClosedDoesNotKeepTheSetupWaiting()
    {
        string hud = Read("ui/HudScene.cs"), warm = Read("scripts/PipelineWarmup.cs");
        Assert.That(Method(warm, "public override void _Process("), Does.Match(@"if \(Ui\.HudScene\.Building && Ui\.HudScene\.PiecesBuilt != hudPieces\)\s*\{[^}]*movedAt ="),
            "the cap of the load holds for the windows too: only a piece more counts as getting further");
        Assert.That(Method(hud, "async void BuildInFrames()"), Does.Contain("if (reads == null) PiecesBuilt++;"));
        Assert.That(Method(hud, "public override void _ExitTree()"), Does.Match(@"if \(inPieces\) Building ="), "the next scene's field would wait for a build that does not go on");
        Assert.That(Method(warm, "public override void _Process("), Does.Contain("< FlushCapMs) return;"));
    }

    [Test]
    public void HalfAHudIsNotLaidOut()
    {
        string hud = Read("ui/HudScene.cs");
        Assert.That(Method(hud, "void QueueRelayout()"), Does.Match(@"^void QueueRelayout\(\)\s*\{\s*if \(inPieces\) \{ relayoutAfterBuild = true; return; \}"));
        Assert.That(Method(hud, "async void BuildInFrames()"), Does.Match(@"inPieces = false;[\s\S]*if \(relayoutAfterBuild\) QueueRelayout\(\);"));
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Fail("source tree not found");
        return null!;
    }
}
