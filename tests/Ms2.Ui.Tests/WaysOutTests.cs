using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The places of the game and its libraries that hand something to the system: a web address, a folder, a program. A new one fails here
/// until somebody has looked at what it can be given and by whom. A web address of a server, of another player or of a movie goes
/// through <see cref="Ms2.Ui.Hud.WebQuestions"/> and has no way out of its own.
/// </summary>
public class WaysOutTests
{
    /// <summary>File, what it uses, how often.</summary>
    static readonly string[] Known =
    [
        // the one place a web address leaves through, after the question
        "game/ui/WebBrowser.cs OS.ShellOpen 1",
        // folders and pictures: the player's own drawings under Custom, the crash reports
        "game/net/UgcFileService.cs OS.ShellOpen 2",
        "game/scripts/CrashReport.cs OS.ShellOpen 1",
        // the client again, its parts and its own helpers
        "game/scripts/GameUpdate.cs Process.Start 1",
        "game/scripts/GameUpdate.cs new ProcessStartInfo 1",
        "game/scripts/PrecompiledImage.cs Process.Start 1",
        "game/scripts/PrecompiledImage.cs new System.Diagnostics.ProcessStartInfo 1",
        "game/scripts/RendererStart.cs OS.CreateInstance 1",
        "game/ui/WebHost.cs Process.Start 1",
        "game/ui/WebHost.cs new ProcessStartInfo 1",
        "src/Ms2.Formats/Update/PackageArchive.cs Process.Start 1",
        "src/Ms2.Formats/Update/PackageArchive.cs new ProcessStartInfo 1",
        "src/Ms2.Ui/CrashDetails.cs Process.Start 1",
        "src/Ms2.Ui/CrashDetails.cs new ProcessStartInfo 1",
        // notifications, and the links of Steam's keyboard (OskPlatform.IsKeyboardLink)
        "src/Ms2.Formats/Options/TabOutAlerts.cs Process.Start 1",
        "src/Ms2.Formats/Options/TabOutAlerts.cs new ProcessStartInfo 2",
        "src/Ms2.Ui/OskPlatform.cs Process.Start 1",
        "src/Ms2.Ui/OskPlatform.cs new ProcessStartInfo 1",
        // Android: files and the reason of the last end are read, nothing is started
        "game/scripts/AndroidFiles.cs JavaClassWrapper 3",
        "game/scripts/CrashReport.cs JavaClassWrapper 2",
    ];

    /// <summary>Who may say that the player pressed for the address. Anything else counts as the server.</summary>
    static readonly string[] KnownPresses =
    [
        "game/ui/HudScene.FieldShortcuts.cs OwnPress.Begin 1",
        "src/Ms2.Ui/Hud/NativeWindowHost.Pad.cs OwnPress.Begin 1",
        "src/Ms2.Ui/Hud/NativeWindowHost.cs OwnPress.Begin 1",
        "game/ui/HudScene.NoticesNative.cs WebReason.Press 1",
        "game/ui/LauncherScene.cs WebReason.ServerPage 1",
        "src/Ms2.Ui/Hud/ChatLinks.cs WebReason.ChatLink 1",
        "src/Ms2.Ui/Hud/OwnPress.cs WebReason.Press 1",
        // the gate and its window ask for the reason
        "src/Ms2.Ui/Hud/WebQuestions.cs WebReason.ChatLink 1",
        "src/Ms2.Ui/Hud/WebQuestions.cs WebReason.Press 2",
        "src/Ms2.Ui/Hud/WebQuestions.cs WebReason.ServerPage 2",
        "src/Ms2.Ui/Hud/WebQuestionBox.cs WebReason.ChatLink 1",
        "src/Ms2.Ui/Hud/WebQuestionBox.cs WebReason.ServerPage 1",
    ];

    static readonly Regex Out = new(@"\bOS\.(?:ShellOpen|ShellShowInFileManager|Execute|ExecuteWithPipe|CreateProcess|CreateInstance)\b|\bProcess\.Start\b|\bnew (?:System\.Diagnostics\.)?Process(?:StartInfo)?\b|\bJava(?:ClassWrapper|ScriptBridge)\b|\bLinkButton\b|\busing static (?:Godot\.OS|System\.Diagnostics\.Process)\b|= ?(?:Godot\.)?OS;|\bUseShellExecute\s*=\s*(?!false)\w+|(?i:\bshell_open\b|\bshell32\b|ShellExecute(?:Ex)?[AW]?\(|startActivity|android\.intent)");
    static readonly Regex Press = new(@"\bWebReason\.(?:Press|ServerPage|ChatLink)\b|\bOwnPress\.Begin\b");

    static string Root()
    {
        string root = TestContext.CurrentContext.TestDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "game", "project.godot"))) root = Path.GetDirectoryName(root);
        Assert.That(root, Is.Not.Null);
        return root;
    }

    static IEnumerable<string> Lines(string file) => File.ReadLines(file).Select(static l => l.Trim())
        .Where(static l => !l.StartsWith("//", StringComparison.Ordinal)).Select(static l => Regex.Replace(l, @"\s//\s.*$", ""));

    static List<string> Found(Regex what, string pattern = "*.cs")
    {
        string root = Root();
        string[] apart = ["/.godot/", "/bin/", "/obj/", "/game/tests/"];
        return new[] { "game", "src" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root, d), pattern, SearchOption.AllDirectories))
            .Select(f => (File: f, Name: Path.GetRelativePath(root, f).Replace('\\', '/')))
            .Where(f => !apart.Any(("/" + f.Name).Contains))
            .SelectMany(f => Lines(f.File).SelectMany(l => what.Matches(l)).GroupBy(static m => m.Value).Select(g => $"{f.Name} {g.Key} {g.Count()}"))
            .ToList();
    }

    [Test]
    public void EveryWayOutIsAKnownOne() =>
        Assert.That(Found(Out), Is.EquivalentTo(Known), "a web address goes through WebQuestions; for anything else say here what it can be given, and by whom");

    [Test]
    public void OnlyTheseSayThatThePlayerPressed() =>
        Assert.That(Found(Press), Is.EquivalentTo(KnownPresses), "a packet, a table or a movie must never get this reason");

    [Test]
    public void NoSceneOrScriptOpensAnything()
    {
        Assert.That(Found(new Regex(@"(?i:shell_open|LinkButton|OS\.(?:execute|create_process))"), "*.tscn"), Is.Empty);
        Assert.That(Found(new Regex(@"(?i:shell_open|LinkButton|OS\.(?:execute|create_process))"), "*.gd"), Is.Empty);
    }

    [TestCase("OS.ShellOpen(url);", true)]
    [TestCase("Action<string> open = OS.ShellOpen;", true)]
    [TestCase("Godot.OS.Execute(\"xdg-open\", [url]);", true)]
    [TestCase("using static Godot.OS;", true)]
    [TestCase("using Sys = Godot.OS;", true)]
    [TestCase("Process.Start(url);", true)]
    [TestCase("UseShellExecute = true,", true)]
    [TestCase("UseShellExecute = viaShell,", true)]
    [TestCase("UseShellExecute = false,", false)]
    [TestCase("[DllImport(\"shell32.dll\")] static extern IntPtr ShellExecuteW(IntPtr a);", true)]
    [TestCase("activity.Call(\"startActivity\", intent);", true)]
    [TestCase("var c = JavaClassWrapper.Wrap(name);", true)]
    [TestCase("bool opened = ShellOpenLog != null;", false)]
    public void TheScanKnowsAWayOut(string line, bool isOne) => Assert.That(Out.IsMatch(line), Is.EqualTo(isOne));
}
