using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/ui_assets_share.tscn) of what the UiAssets of one pack set share:
/// <list type="bullet">
/// <item>the fonts: two UiAssets get the same font of a class, plain and readable; a readable font is the class's outlines
/// with light hinting at the asked oversampling; the class's TTF bytes are let go once the engine holds them;</item>
/// <item><see cref="UiAssets.Shared"/> is one object per pack set, and the string table is read once per language.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class UiAssetsShareCheck : Node
{
    const string FontClass = "$Font_SD_Neo_3";

    public override void _Ready()
    {
        var fails = new List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var packs = PackSet.Shared(Settings.DataDir);
        var a = new UiAssets(packs);
        var b = new UiAssets(packs);

        var plain = a.FontFor(FontClass);
        Is(plain is FontFile, $"{FontClass} is a game font (got {plain?.GetType().Name})");
        Is(ReferenceEquals(plain, b.FontFor(FontClass)), "two UiAssets made two plain fonts");
        var readable = a.FontFor(FontClass, true, 1.25f);
        Is(ReferenceEquals(readable, b.FontFor(FontClass, true, 1.25f)), "two UiAssets made two readable fonts");
        Is(!ReferenceEquals(readable, plain), "the readable font is the plain one");
        if (readable is FontFile rf)
            Is(rf.Hinting == TextServer.Hinting.Light && Mathf.IsEqualApprox(rf.Oversampling, 1.25f), $"readable font: hinting {rf.Hinting}, oversampling {rf.Oversampling}");
        if (plain is FontFile pf)
            Is(pf.Hinting == TextServer.Hinting.None && pf.Antialiasing == TextServer.FontAntialiasing.Gray, $"plain font: hinting {pf.Hinting}, antialiasing {pf.Antialiasing}");
        Is(!a.FontBytesHeld(FontClass), "the TTF bytes are still held after the font was made");
        // the same glyphs: a line shaped with either font measures the same at the same size
        var w1 = plain.GetStringSize("Maple 123", HorizontalAlignment.Left, -1, 12);
        var w2 = readable.GetStringSize("Maple 123", HorizontalAlignment.Left, -1, 12);
        Is(w1.X > 0 && Mathf.Abs(w1.X - w2.X) < 2, $"plain and readable widths differ ({w1.X} / {w2.X})");

        Is(ReferenceEquals(UiAssets.Shared(packs), UiAssets.Shared(packs)), "UiAssets.Shared made two instances");
        Is(a.Str("$") == "" && a.Str("$") == b.Str("$"), "the string table's \"$\" entry");

        GD.Print($"ui assets share: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
