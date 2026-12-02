using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// CEffectService::PlayEventVoice (effectservice.cpp:1371) hands the PC's sound pitch (PCBase::GetSoundPitch) to FUN_1411a5110
/// as the sound effect's object code, and the voice event's start pitches the voice by Table/pitchSound.xml
/// (soundeventmgr.cpp:476-480). Every game/ call of the typed PlayEventVoice (type, gender, job, ...) must pass that pitch from
/// the buff list of the PC whose voice it is: the own PC's from <c>OwnBuffList</c>, another PC's from its <c>Buffs</c>. A new
/// voice site fails here until it passes one.
/// </summary>
public class VoicePitchSiteTests
{
    static readonly Regex Call = new(@"\b\w+\??\.PlayEventVoice\(\s*(?!voice,|path,)", RegexOptions.Compiled);

    [Test]
    public void EveryPcVoiceSitePassesThePcsSoundPitch()
    {
        var game = GameDir();
        var problems = new List<string>();
        int sites = 0;
        foreach (var path in Directory.EnumerateFiles(game, "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(game, path).Replace(Path.DirectorySeparatorChar, '/');
            if (rel.StartsWith(".godot/", StringComparison.Ordinal) || rel.Contains("/obj/") || rel.StartsWith("tests/", StringComparison.Ordinal)) continue;
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            foreach (Match m in Call.Matches(text))
            {
                int lineStart = text.LastIndexOf('\n', m.Index) + 1;
                if (text[lineStart..m.Index].TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                var body = Statement(text, lineStart, m.Index);
                if (body.Contains("PlayEventVoice(voice,", StringComparison.Ordinal)) continue;   // the string overload (npc talk page voice)
                sites++;
                int line = text[..m.Index].Count(c => c == '\n') + 1;
                bool own = body.Contains("CasterMyPc", StringComparison.Ordinal);
                string want = own ? "OwnBuffList?.SoundPitch" : "Buffs?.SoundPitch";
                if (!body.Contains(want, StringComparison.Ordinal)) problems.Add($"game/{rel}:{line}: passes no {want}");
            }
        }
        TestContext.Out.WriteLine($"{sites} pc voice sites");
        Assert.That(sites, Is.GreaterThanOrEqualTo(6), "the sites were not found");
        Assert.That(problems, Is.Empty, string.Join("\n", problems));
    }

    static string Statement(string text, int lineStart, int at)
    {
        int open = text.IndexOf('(', at);
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { i = text.IndexOf('\n', i); if (i < 0) break; continue; }
            if (c == '"' || c == '\'')
            {
                for (i++; i < text.Length && text[i] != c; i++) if (text[i] == '\\') i++;
                continue;
            }
            if (c == '(') depth++;
            else if (c == ')' && --depth == 0) return text[lineStart..(i + 1)];
        }
        return text[lineStart..];
    }

    static string GameDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "src", "Ms2.Formats")) && File.Exists(Path.Combine(d.FullName, "game", "project.godot")))
                return Path.Combine(d.FullName, "game");
        Assert.Ignore("source tree not found");
        return null!;
    }
}
