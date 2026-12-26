using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// The name signs (<see cref="NameSigns"/>) in both forms (<see cref="HeadSignLook"/>): every background of the libraries, every
/// symbol, names of several scripts, guild lines, colours, fading and signs that overlap.
/// --frame &lt;n&gt; puts the moving parts at that frame, for looking at the pictures only: the original way leaves out the colour offsets and
/// the moves of the pieces inside a stretched background, which the engine draws like the client. Those differences are printed, not failed.
/// </summary>
public sealed partial class NameSignLookCheck : HeadSignLook
{
    NameSigns signs;
    Ms2.Ui.NametagSymbols table;
    string[] skins;

    protected override string Title => "name sign look";
    protected override int Shown => signs.All.Count;
    protected override int Paints => signs.Paints;
    protected override bool AnyClip => signs.All.Any(s => s.Node != null);
    protected override bool Settled => signs.Settled;
    protected override string Gap => signs.Art.Gap;
    // the original way leaves the moving parts at their first frame
    static int Frame => int.TryParse(Arg("--frame"), out int k) ? k : 0;
    protected override bool Judged => Frame == 0;
    // Godot hands the edges a piece is clamped at to the pixel shader as 16 bit floats. In the movie's atlases of 1014 and 490 rows they
    // miss the texel by up to half, so the last row of a stretched background's slice takes in the next one; the signs' page has 1024
    // rows, where they are exact
    protected override bool Rows => true;

    static readonly string[] Names = { "A", "Alice", "WWWWWWWWWWWW", "\uac00\ub098\ub2e4\ub77c", "\u98a8\u306e\u65c5\u4eba", "\u5192\u9669\u5c9b\u73a9\u5bb6", "\u0e1c\u0e39\u0e49\u0e40\u0e25\u0e48\u0e19", "J\u00f6rg \u00c9lan\u00e7on", "[Title of Titles] Someone" };

    protected override void Open()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        table = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).NametagSymbols;
        var entry = packs.List("Resource/Gfx").First(e => Path.GetFileNameWithoutExtension(e).Equals("commonnametag", StringComparison.OrdinalIgnoreCase));
        var lib = Ms2.Swf.SwfMovie.Parse(packs.Read("Resource/Gfx", entry));
        skins = lib.Exports.Values.Concat(lib.SymbolClasses.Values).Where(c => c.StartsWith("nametag_bg_")).Select(c => c[11..]).Distinct().OrderBy(c => c).ToArray();
        Ms2Godot.Ui.Native.NameSignArt.Still = Frame;
        signs = new NameSigns(Layer, FieldContents.Ui(packs));
    }

    protected override void Rescale(float u) => signs.Rescale(NpcPresence.TagScale(u));
    protected override void Clear() { foreach (var old in signs.All.ToArray()) signs.Remove(old); }

    protected override IEnumerable<(string, int, Func<int, float, int>)> Pages(Vector2 stage)
    {
        yield return ("skins", skins.Length, (from, u) => Grid(stage, from, skins.Length, 230, 110, (i, at) =>
        {
            var s = Put(Names[i % 3], i % 2 == 0 ? "<Guild>" : "", Colors.White, at, u);
            s.SetSkin(skins[i]);
        }));
        var ids = table.Ids;
        yield return ("symbols", ids.Count, (from, u) => Grid(stage, from, ids.Count, 128, 120, (i, at) =>
        {
            var s = Put("Alice", i % 2 == 0 ? "<Guild>" : "", new Color(1, 0.812f, 0.106f), at, u);
            s.SetSymbol(table, ids[i], true, 50, 10, i % 2 == 0, null, null, null);
        }));
        yield return ("names", 40, (from, u) => Grid(stage, from, 40, 200, 90, (i, at) =>
        {
            var s = Put(Names[i % Names.Length], i % 3 == 0 ? "<" + Names[(i + 3) % 8] + ">" : "", Color.FromHsv(i / 40f, 0.6f, 1), at, u);
            if (i % 4 == 1) s.SetAlpha(0.45f);
            if (i % 7 == 3) s.SetNameOn(false);
            if (i % 5 == 2) s.SetSkin(skins[i % skins.Length]);
        }));
        // each half over the one before it
        yield return ("crowd", 60, (from, u) =>
        {
            for (int i = 0; i < 60; i++)
            {
                var s = Put(Names[i % Names.Length], "<Guild>", i % 2 == 0 ? Colors.White : new Color(1, 0.4f, 0.4f), new Vector2(200 + i % 10 * 71.3f, 150 + i / 10 * 33.4f), u);
                if (i % 6 == 0) s.SetSkin(skins[i % skins.Length]);
                if (ids.Count > 0) s.SetSymbol(table, ids[i % ids.Count], true, 50, 10, true, null, null, null);
            }
            return 60;
        });
    }

    NameSign Put(string name, string guild, Color color, Vector2 stage, float u)
    {
        var s = signs.Add(name, guild, color);
        s.SetVisible(true);
        s.SetPosition(UiScale.StagePoint(stage * u, u));
        return s;
    }

    /// <summary>A crowd that comes in one frame is drawn over the next ones: with no time to spend, one sign a frame.</summary>
    protected override async Task After()
    {
        NameSigns.FrameMs = 0;
        for (int i = 0; i < 6; i++) Put("Crowd" + i, "", Colors.White, new Vector2(200, 100 + 40 * i), 1);
        int most = 0, frames = 0;
        for (int had = signs.Paints; !signs.Settled && frames < 60; frames++, had = signs.Paints)
        {
            await Frames(1);
            most = Math.Max(most, signs.Paints - had);
        }
        NameSigns.FrameMs = 4;
        if (!signs.Settled || most != 1 || signs.All.Count != 6) Fail($"a crowd: {most} names in one frame, {frames} frames, all drawn: {signs.Settled}");
        Clear();
    }

    static IEnumerable<MovieClipNode> Under(Node node)
    {
        if (node is MovieClipNode clip) yield return clip;
        foreach (var child in node.GetChildren()) foreach (var c in Under(child)) yield return c;
    }

    /// <summary>Puts the moving parts of the original way at a frame.</summary>
    protected override async Task Original()
    {
        int frame = Frame;
        if (frame == 0) return;
        await Frames(2);        // the clips are there now
        int moved = 0;
        foreach (var part in signs.All.SelectMany(s => Under(s.Node)).Where(k => k.ClassName is { } cls && (cls.StartsWith("nametag_bg_") || cls.StartsWith("nametag_mark_"))).ToArray())
            foreach (var clip in Under(part))
                if (clip != part && clip.FrameCount > 1 && !clip.FrameScripts) { clip.GotoFrame(frame % clip.FrameCount); moved++; }
        GD.Print($"name sign look: {moved} moving parts at frame {frame}");
    }
}
