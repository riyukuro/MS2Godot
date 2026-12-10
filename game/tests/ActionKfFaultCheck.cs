using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/action_kf_fault.tscn) of what ActionAnims.Load keeps of a kf that failed to load, per body
/// (BodyData.ActionKfs), across two loads of the male body (a field change rebuilds the player on a new model). On the
/// first load the test seam ActionAnims.KfReadFault fails the first two kf entries read (the idle action's comes first):
/// - the first with a read error (an IOException on an entry the pack has): not kept, so the second load reads it again
///   and has its sequence (the idle);
/// - the second with a parse failure (an InvalidDataException): kept as none, so the second load does not read it again
///   and still lacks its sequence.
/// Quits with 0 when both hold, else 1.
/// </summary>
public partial class ActionKfFaultCheck : Node
{
    public override void _Ready()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var fails = new List<string>();
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
        var md = builder.LoadModel("male/m_body.nif");
        string readError = null, parseError = null;
        int readErrorReads = 0, parseErrorReads = 0;
        try
        {
            ActionAnims.KfReadFault = e =>
            {
                if (readError == null) readError = e;
                else if (parseError == null && e != readError) parseError = e;
                if (e == readError) { readErrorReads++; return new System.IO.IOException("check: a read error"); }
                if (e == parseError) { parseErrorReads++; return new System.IO.InvalidDataException("check: a parse failure"); }
                return null;
            };
            var first = Load(builder, md, packs, out var v1);
            v1.Free();
            ActionAnims.KfReadFault = e =>
            {
                if (e == readError) readErrorReads++;
                if (e == parseError) parseErrorReads++;
                return null;
            };
            var second = Load(builder, md, packs, out var v2);
            v2.Free();
            string readKey = Key(readError), parseKey = Key(parseError);
            GD.Print($"action kf fault: read error on {readError}: {readErrorReads} reads, second load has it {second.Kf.ContainsKey(readKey ?? "")}, idle '{second.Name(ActionAnims.Act.Idle)}'; " +
                     $"parse failure on {parseError}: {parseErrorReads} reads, second load has it {second.Kf.ContainsKey(parseKey ?? "")}");
            if (readError == null || parseError == null) fails.Add("fewer than two kf entries were read: the check cannot tell");
            else
            {
                if (first.Kf.ContainsKey(readKey) || first.Kf.ContainsKey(parseKey)) fails.Add("a faulted kf loaded on the first load: the seam did not apply");
                if (readErrorReads != 2 || !second.Kf.ContainsKey(readKey)) fails.Add($"the read error was kept: {readErrorReads} reads (want 2), the second load lacks '{readKey}'");
                if (parseErrorReads != 1 || second.Kf.ContainsKey(parseKey)) fails.Add($"the parse failure was not kept: {parseErrorReads} reads (want 1)");
            }
        }
        catch (System.Exception ex) { fails.Add($"{ex.GetType().Name}: {ex.Message}"); }
        finally { ActionAnims.KfReadFault = null; }
        GD.Print($"action kf fault: {(fails.Count == 0 ? "ok" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The library key of a kf entry (ActionAnims.Load: the sequence name, lower case, is the entry's file name).</summary>
    static string Key(string entry) => entry == null ? null : System.IO.Path.GetFileNameWithoutExtension(entry).ToLowerInvariant();

    static ActionAnims Load(ModelBuilder builder, Ms2.Formats.Model.ModelData md, PackSet packs, out Node3D visual)
    {
        visual = builder.Build(md, "Male");
        var anim = visual.GetNode<AnimationPlayer>("Model/AnimationPlayer");
        return ActionAnims.Load(packs, builder, md, anim, "male");
    }
}
