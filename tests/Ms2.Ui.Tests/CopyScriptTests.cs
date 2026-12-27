using System.Diagnostics;
using System.Text.RegularExpressions;
using Ms2.Ui.Launch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The scripts that copy the game files over a cable (tools/android/copy-game-files). The one for Linux and Mac runs here with an adb
/// that takes a folder for the phone; of the one for Windows the text is looked at.</summary>
public class CopyScriptTests
{
    const string App = "org.ms2godot.client";
    string tmp, client, phone, bin;

    static string Tool(string name)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "MS2Godot.sln"))) root = root.Parent;
        Assert.That(root, Is.Not.Null, "MS2Godot.sln above the test output");
        return Path.Combine(root.FullName, "tools", "android", name);
    }

    [SetUp]
    public void Make()
    {
        tmp = Directory.CreateTempSubdirectory("copy-script").FullName;
        // what a name may have that a shell reads as its own
        client = Path.Combine(tmp, "My client & more! (it's)", "Data");
        phone = Path.Combine(tmp, "phone");
        bin = Path.Combine(tmp, "bin");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(Path.Combine(phone, "sdcard/Android/data", App, "files"));
        foreach (var n in GameFiles.Archives.Concat(GameFiles.Films)) { Put(n + ".m2d", 900 + n.Length); Put(n + ".m2h", 90 + n.Length); }
        foreach (var n in GameFiles.Sounds) Put("Sound/" + n, 300 + n.Length);
        Put("Sound/notes'; touch here; '.fsb", 5);
        if (!OperatingSystem.IsWindows())
        {
            // the phone's side runs in the folder; each call is noted
            string adb = Path.Combine(bin, "adb");
            File.WriteAllText(adb, $$"""
                #!/bin/bash
                phone='{{phone}}'
                echo "$*" >> '{{tmp}}/calls'
                case "$1" in
                get-state) if [ -n "$NO_PHONE" ]; then echo "error: $NO_PHONE" >&2; exit 1; fi; echo device ;;
                push)
                    n=$(($(cat '{{tmp}}/pushed' 2>/dev/null || echo 0) + 1)); echo $n > '{{tmp}}/pushed'
                    if [ "$n" = "$BREAK_AT" ]; then head -c 10 "$2" > "$phone$3"; exit 1; fi
                    cp "$2" "$phone$3" ;;
                shell)
                    shift
                    pm() { echo package:/x; }
                    monkey() { :; }
                    df() { printf 'Filesystem 1K-blocks Used Available\n/x 1 1 %s\n' "${FREE:-90000000}"; }
                    eval "${*//\/sdcard/$phone/sdcard}" ;;
                esac
                """);
            File.SetUnixFileMode(adb, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [TearDown]
    public void Clean() => Directory.Delete(tmp, true);

    void Put(string path, int size)
    {
        string at = Path.Combine(client, path);
        Directory.CreateDirectory(Path.GetDirectoryName(at));
        File.WriteAllBytes(at, Enumerable.Repeat((byte)size, size).ToArray());
    }

    string OnPhone(string data = "Data") => Path.Combine(phone, "sdcard/Android/data", App, "files", data);
    int Pushed => File.ReadLines(Path.Combine(tmp, "calls")).Count(l => l.StartsWith("push ", StringComparison.Ordinal));

    (int Code, string Said) Run(string folder, params (string Name, string Value)[] with)
    {
        var start = new ProcessStartInfo("bash") { RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = tmp };
        start.ArgumentList.Add(Tool("copy-game-files.sh"));
        start.ArgumentList.Add(folder);
        start.Environment["PATH"] = bin + ":" + Environment.GetEnvironmentVariable("PATH");
        foreach (var (name, value) in with) start.Environment[name] = value;
        using var p = Process.Start(start);
        var error = p.StandardError.ReadToEndAsync();
        string said = p.StandardOutput.ReadToEnd();
        Assert.That(p.WaitForExit(60000), Is.True);
        return (p.ExitCode, said + error.Result);
    }

    [Test]
    [Platform("Linux,MacOSX")]
    public void EveryFileTheGameReadsComesOver()
    {
        var (code, said) = Run(Path.GetDirectoryName(client));
        Assert.That(code, Is.Zero, said);
        foreach (var n in GameFiles.Archives.Concat(GameFiles.Films).SelectMany(n => new[] { n + ".m2d", n + ".m2h" }).Concat(GameFiles.Sounds.Select(n => "Sound/" + n)))
            Assert.That(File.ReadAllBytes(Path.Combine(OnPhone(), n)), Is.EqualTo(File.ReadAllBytes(Path.Combine(client, n))), n);
        Assert.That(Directory.GetFiles(OnPhone("Data/Sound")), Has.Length.EqualTo(GameFiles.Sounds.Length), "no file the game does not read");
        Assert.That(File.ReadLines(Path.Combine(tmp, "calls")).Last(l => l.StartsWith("push ", StringComparison.Ordinal)), Does.EndWith("Xml.m2h"), "the file the game looks for comes last");

        int before = Pushed;
        (code, said) = Run(client);
        Assert.That(code, Is.Zero, said);
        Assert.That(Pushed, Is.EqualTo(before), "a second run copies nothing");
    }

    [Test]
    [Platform("Linux,MacOSX")]
    public void ABreakGoesOnWithTheSameFile()
    {
        var (code, said) = Run(client, ("BREAK_AT", "7"));
        Assert.That(code, Is.Not.Zero);
        Assert.That(said, Does.Contain("Start this again"));
        Assert.That(File.Exists(Path.Combine(OnPhone(), "Xml.m2d")), Is.False, "a broken-off copy does not look whole");
        (code, said) = Run(client);
        Assert.That(code, Is.Zero, said);
        Assert.That(Pushed, Is.EqualTo(7 + 2 * (GameFiles.Archives.Length + GameFiles.Films.Length) + GameFiles.Sounds.Length - 6));
        Assert.That(new FileInfo(Path.Combine(OnPhone(), "Resource/Image.m2h")).Length, Is.EqualTo(new FileInfo(Path.Combine(client, "Resource/Image.m2h")).Length));
    }

    [TestCase("NO_PHONE", "device unauthorized.", "device unauthorized")]
    [TestCase("NO_PHONE", "more than one device/emulator", "ANDROID_SERIAL")]
    [TestCase("FREE", "1000", "Not enough room")]
    [TestCase("MS2_TO", "Data; touch here", "MS2_TO")]
    [TestCase("MS2_TO", "../../other", "MS2_TO")]
    [TestCase("MS2_APP", "a b", "MS2_APP")]
    [Platform("Linux,MacOSX")]
    public void WhatStopsItIsToldBeforeAnythingIsCopied(string name, string value, string told)
    {
        var (code, said) = Run(client, (name, value));
        Assert.That(code, Is.Not.Zero, said);
        Assert.That(said, Does.Contain(told));
        Assert.That(File.Exists(Path.Combine(tmp, "calls")) ? Pushed : 0, Is.Zero);
    }

    [Test]
    [Platform("Linux,MacOSX")]
    public void AnUnknownWordIsNotTakenForAFolder()
    {
        var (code, said) = Run("--nofilms");
        Assert.That(code, Is.Not.Zero);
        Assert.That(said, Does.Contain("--nofilms is not known"));
    }

    [TestCase("copy-game-files.sh")]
    [TestCase("copy-game-files.bat")]
    public void BothKnowTheFilesOfTheCheck(string script)
    {
        // Resource/Model/{Camera,Character} or Model/Camera Model/Character
        string text = Regex.Replace(File.ReadAllText(Tool(script)), @"Resource/Model/\{([\w,]+)\}", m => string.Join(' ', m.Groups[1].Value.Split(',').Select(n => "Resource/Model/" + n)));
        if (script.EndsWith(".bat", StringComparison.Ordinal)) text = Regex.Replace(text, @"\((Exported [^)]+)\)", m => string.Join(' ', m.Groups[1].Value.Split(' ').Select(n => "Resource/" + n)));
        var named = Regex.Matches(text, @"Resource/[\w/-]+").Select(m => m.Value).Where(n => n is not ("Resource/Movie/" or "Resource/")).ToHashSet();
        Assert.That(named, Is.EquivalentTo(GameFiles.Archives.Where(a => a != "Xml")));
        Assert.That(text, Does.Contain("in Common Emotion Item").Or.Contain("in (Common Emotion Item)"));
        Assert.That(GameFiles.Films, Is.EqualTo(new[] { "Resource/Movie/Common", "Resource/Movie/Emotion", "Resource/Movie/Item" }));
    }

    /// <summary>The command prompt loses its place in a file with LF line ends, also in one that was fetched by itself: the repository holds CRLF.</summary>
    [Test]
    public void TheWindowsScriptKeepsItsLineEnds()
    {
        Assert.That(Regex.Matches(File.ReadAllText(Tool("copy-game-files.bat")), "(?<!\r)\n"), Is.Empty);
        // echo %WHY% stands without quotes: one of these in the text sends it elsewhere
        Assert.That(Regex.Matches(File.ReadAllText(Tool("copy-game-files.bat")), "\"WHY=([^\"]*)\"").Select(m => m.Groups[1].Value).Where(w => w.IndexOfAny(['<', '>', '|', '&', '^']) >= 0), Is.Empty);
        Assert.That(File.ReadAllLines(Path.Combine(Path.GetDirectoryName(Tool("copy-game-files.bat")), "..", "..", ".gitattributes")), Has.One.StartsWith("*.bat -text"));
    }
}
