using System;
using System.IO;
using System.Threading;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/file_cache.tscn), no game data: <see cref="FileCacheStart"/> on a folder that lets the setup step pass but
/// has no Gfx.m2d, so the UI's layouts have no folder. The setup screen calls it last, and what it threw there left the player on that screen.
/// The other files are read all the same. MS2_FILE_CACHE=0 starts nothing, neither then nor at a field's load. Quits with 0 on pass, 1 on failure.
/// </summary>
public partial class FileCacheCheck : Node
{
    public override void _Ready()
    {
        string dir = Path.Combine(ProjectSettings.GlobalizePath("user://"), "file-cache-check"), model = Path.Combine(dir, "Resource", "Model");
        int failures = 0;
        void Expect(bool ok, string what) { if (!ok) { failures++; GD.Print("file cache check: FAIL " + what); } }
        try
        {
            Directory.CreateDirectory(model);
            File.WriteAllBytes(Path.Combine(dir, "Xml.m2d"), new byte[1000]);
            File.WriteAllBytes(Path.Combine(model, "Character.m2d"), new byte[1000]);
            Expect(Settings.DataProblem(dir) == null, "setup refuses the folder: the check tests nothing");

            System.Environment.SetEnvironmentVariable("MS2_FILE_CACHE", "0");
            FileCacheStart.Begin(dir);
            FileCacheStart.Again();
            Expect(!FileCacheStart.Reading, "MS2_FILE_CACHE=0 reads");

            System.Environment.SetEnvironmentVariable("MS2_FILE_CACHE", null);
            for (int turn = 0; turn < 2; turn++)
            {
                if (turn == 0) FileCacheStart.Begin(dir); else FileCacheStart.Again();
                Expect(SpinWait.SpinUntil(() => !FileCacheStart.Reading, 10000), "a read has not ended after 10 s");
            }
            int files = 0;
            foreach (var g in FileCacheStart.Groups(dir)) foreach (var f in g) if (File.Exists(f)) files++;
            Expect(files == 2, $"{files} files to read in place of 2");
        }
        catch (Exception e) { Expect(false, e.ToString()); }
        finally { Directory.Delete(dir, true); }
        GD.Print(failures == 0 ? "file cache check: ok" : $"file cache check: {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
