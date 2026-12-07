using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>
/// The ways out of the game state in game/. CSceneStateGame::OnLeave (@0x14170bfd0, scenestategame.cpp:1309-1323) runs on
/// every leave of the game state, whatever the next scene is, so a return to the login screen that skipped the session's
/// leave kept the last entry: the next login's select scene field then built game layers with no game connection. Every
/// switch to the login scene goes through LiveSession.ReturnToLoginScene. The scene checks under game/tests/ are not scanned.
/// </summary>
public class SessionLeaveSiteTests
{
    [Test]
    public void EveryReturnToTheLoginSceneGoesThroughTheSessionLeave()
    {
        var game = GameDir();
        var sites = new List<string>();
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith("tests/", StringComparison.Ordinal) || rel == "flow/GameFlow.cs") continue;
            var lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
                if (lines[i].Contains("GameFlow.ReturnToLogin(", StringComparison.Ordinal)) sites.Add($"{rel}:{i + 1}");
        }
        Assert.That(sites, Has.Count.EqualTo(1), "switches to the login scene outside the session leave: " + string.Join(", ", sites));
        Assert.That(sites[0], Does.StartWith("net/LiveSession.Quit.cs:"));
        var quit = File.ReadAllText(Path.Combine(game, "net", "LiveSession.Quit.cs")).Replace("\r\n", "\n");
        var body = Regex.Match(quit, @"public void ReturnToLoginScene\(\)\n    \{\n(?<b>.*?)\n    \}\n", RegexOptions.Singleline);
        Assert.That(body.Success, "LiveSession.ReturnToLoginScene not found");
        Assert.That(body.Groups["b"].Value, Does.Contain("LeaveGame();").And.Contain("GameFlow.ReturnToLogin();"));
        var leave = Regex.Match(quit, @"void LeaveGame\(\)\n    \{\n(?<b>.*?)\n    \}\n", RegexOptions.Singleline);
        Assert.That(leave.Groups["b"].Value, Does.Contain("LeaveCharacter();"));
    }

    [Test]
    public void FieldBuiltWithoutAGameConnectionBuildsNoGameLayers()
    {
        var text = File.ReadAllText(Path.Combine(GameDir(), "net", "LiveSession.cs")).Replace("\r\n", "\n");
        var m = Regex.Match(text, @"void OnFieldBuilt\(Field field, ModelBuilder builder\)\n    \{\n(?<first>[^\n]*)\n");
        Assert.That(m.Success, "OnFieldBuilt not found");
        Assert.That(m.Groups["first"].Value, Does.Contain("game == null").And.Contain("return;"),
            "OnFieldBuilt reads game.Profile: it must return first when there is no game connection");
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Net")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        throw new DirectoryNotFoundException("game/ not found above " + AppContext.BaseDirectory);
    }
}
