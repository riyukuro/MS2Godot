using System;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless run (res://tests/backdrop_image.tscn, MS2_DATA = the data folder): the largest field background picture up to
/// 4 MB in Image.m2d (bg/) loads through <see cref="FieldBackdrop.LoadImage"/> twice, and the second load makes no array the
/// size of the file (the read buffer comes from the read pool and goes back; a field change loads its backdrop again).
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class BackdropImageCheck : Node
{
    public override void _Ready()
    {
        int rc = 0;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var entry = packs.List(FieldBackdrop.Archive)
                .Where(e => e.StartsWith("bg/", StringComparison.Ordinal) && (e.EndsWith(".dds", StringComparison.Ordinal) || e.EndsWith(".png", StringComparison.Ordinal)))
                .Select(e => (Name: e, Size: packs.Read(FieldBackdrop.Archive, e).Length))
                .Where(e => e.Size <= 4 << 20).OrderByDescending(e => e.Size).ThenBy(e => e.Name, StringComparer.Ordinal)
                .FirstOrDefault();
            if (entry.Name == null) throw new InvalidOperationException("no field background picture up to 4 MB in " + FieldBackdrop.Archive);
            FieldBackdrop.LoadImage(packs, entry.Name)?.Dispose();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var img = FieldBackdrop.LoadImage(packs, entry.Name);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            GD.Print($"backdrop image: {entry.Name} ({entry.Size / 1024} KB) loaded again allocated {made / 1024} KB, {img?.GetWidth()}x{img?.GetHeight()} {img?.GetFormat()}");
            if (img == null || img.IsEmpty()) { GD.Print("backdrop image: FAIL, the picture did not load"); rc = 1; }
            else if (made >= 256 * 1024) { GD.Print($"backdrop image: FAIL, {entry.Name} loaded again allocated {made / 1024} KB (a new array of the file)"); rc = 1; }
            else GD.Print("backdrop image: ok");
            img?.Dispose();
        }
        catch (Exception e) { GD.Print("backdrop image: FAIL " + e); rc = 1; }
        GetTree().Quit(rc);
    }
}
