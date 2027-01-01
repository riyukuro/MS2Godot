using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/move_blend.tscn, needs the game data): a timeline move's blend mode on a
/// <see cref="MovieClipNode"/> child (DisplayList::MoveDisplayObject @0x1425fa410 sets it when the tag has one; a goto
/// merges it from the latest tag, SourceTags::Union). uidamagetext's npc critical ani places its number slots "dummy" and
/// "cridmy" additive and a move on frame 5 sets them back to normal; the recover critical's "dummy1" stays additive. The
/// number goes into its slot after the ani is built (DamageText's Fill), so the blend must cover content added later. Steps
/// every frame, jumps forward and back, and steps the whole timeline twice more counting the bytes (none). With
/// <c>-- --shot &lt;png&gt;</c> (a window, not headless) it also floats recover critical, miss and block numbers (their
/// additive copy and effect) and saves the view. Quits with 0 when all hold, else 1.
/// </summary>
public partial class MoveBlendCheck : Node
{
    int frame;
    readonly List<string> fails = new();
    DamageText text;
    string shot;

    void Is(bool ok, string what) { if (!ok) fails.Add(what); }

    static bool Additive(Node2D n) => n.Material is CanvasItemMaterial { BlendMode: CanvasItemMaterial.BlendModeEnum.Add };

    static Node2D Slot(MovieClipNode ani, string name) => ani.Children.First(c => c.Name == name).Node;

    /// <summary>A number as Fill puts one in its slot: a holder with a glyph, added after the build.</summary>
    static Node2D FillSlot(Node2D slot)
    {
        var number = new Node2D { Name = "DamageMovie" };
        number.AddChild(new Sprite2D());
        slot.AddChild(number);
        return number;
    }

    bool Inherits(Node2D number) => number.UseParentMaterial && number.GetChild<Sprite2D>(0).UseParentMaterial;

    void CheckNpcCritical(UiMovie movie)
    {
        var ani = movie.BuildClass("dmg_ani_npccri");
        AddChild(ani);
        var dummy = Slot(ani, "dummy");
        var cridmy = Slot(ani, "cridmy");
        var number = FillSlot(dummy);
        var crit = FillSlot(cridmy);
        Is(ani.FrameCount > 10, $"npc critical ani: {ani.FrameCount} frames");
        int stepped = 0;
        for (int f = 0; f < ani.FrameCount; f++)
        {
            ani.GotoFrame(f);
            if (!dummy.Visible) continue;
            stepped++;
            bool add = f < 5;
            Is(Additive(dummy) == add && Additive(cridmy) == add, $"stepped to {f}: dummy additive {Additive(dummy)}, cridmy {Additive(cridmy)}, want {add}");
            Is(Inherits(number) && Inherits(crit), $"stepped to {f}: the filled number does not take its slot's material");
        }
        Is(stepped > 10, $"the number slot shows on {stepped} frames");
        ani.GotoFrame(2);
        Is(Additive(dummy), "a jump back to 2 leaves dummy normal");
        ani.GotoFrame(30);
        Is(!Additive(dummy) && dummy.Material == null, "a jump to 30 leaves dummy additive");
        ani.GotoFrame(0);
        Is(Additive(dummy), "a jump back to 0 leaves dummy normal");

        // stepping allocates nothing once the materials exist
        for (int f = 0; f < ani.FrameCount; f++) ani.GotoFrame(f);
        long a0 = GC.GetAllocatedBytesForCurrentThread();
        for (int r = 0; r < 2; r++) for (int f = 0; f < ani.FrameCount; f++) ani.GotoFrame(f);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - a0;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int r = 0; r < 200; r++) for (int f = 0; f < ani.FrameCount; f++) ani.GotoFrame(f);
        double us = System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMicroseconds / (200.0 * ani.FrameCount);
        GD.Print($"move blend: npc critical {ani.FrameCount} frames, slot shown on {stepped}, {bytes} B over {2 * ani.FrameCount} steps, {us:0.00} us/step");
        Is(bytes == 0, $"stepping allocates {bytes} B");

        ani.QueueFree();
    }

    void CheckRecoverCritical(UiMovie movie)
    {
        var ani = movie.BuildClass("dmg_ani_recovercri");
        AddChild(ani);
        var dummy1 = Slot(ani, "dummy1");
        var copy = FillSlot(dummy1);
        int shown = 0;
        for (int f = 0; f < ani.FrameCount; f++)
        {
            ani.GotoFrame(f);
            if (!dummy1.Visible) continue;
            shown++;
            Is(Additive(dummy1) && Inherits(copy), $"recover critical frame {f}: dummy1 additive {Additive(dummy1)}, copy inherits {Inherits(copy)}");
        }
        Is(shown > 10, $"recover critical: dummy1 shows on {shown} frames");

        // a pooled copy taken out and a new one put back at the same blend: the slot's child count is as before
        ani.GotoFrame(3);
        dummy1.RemoveChild(copy);
        copy.Free();
        var again = FillSlot(dummy1);
        ani.GotoFrame(3);
        Is(Additive(dummy1) && Inherits(again), "a copy put back in its slot (same child count, same blend) does not take its material");
        ani.QueueFree();
    }

    /// <summary>
    /// A blended child inside another one draws with its own mode (Godot puts a parent's material first for an item set to
    /// take it), takes the outer mode again when its own goes back to normal, and a node with a material of its own keeps it
    /// for itself and what it holds.
    /// </summary>
    void CheckNestedAndOwnMaterials()
    {
        var outer = new Node2D(); var inner = new Node2D(); var leaf = new Sprite2D();
        inner.AddChild(leaf); outer.AddChild(inner); AddChild(outer);
        MovieClipNode.ApplyBlend(outer, 8);
        Is(Additive(outer) && inner.UseParentMaterial && leaf.UseParentMaterial, "nested: the outer blend does not cover what it holds");
        MovieClipNode.ApplyBlend(inner, 3);
        Is(MultiplyBlend.Is(inner.Material) && !inner.UseParentMaterial,
            $"nested: the inner multiply is drawn with the outer material (takes parent's {inner.UseParentMaterial})");
        MovieClipNode.ApplyBlend(inner, 1);
        Is(inner.Material == null && inner.UseParentMaterial && leaf.UseParentMaterial, "nested: the inner back to normal does not take the outer blend again");
        MovieClipNode.ApplyBlend(outer, 1);
        Is(outer.Material == null, "nested: the outer back to normal keeps a material");
        outer.QueueFree();

        // the client's table (HAL::applyBlendMode @0x142736ac0) blends screen as it does normal
        var screen = new Node2D(); AddChild(screen);
        MovieClipNode.ApplyBlend(screen, 4);
        Is(screen.Material == null, "screen: not drawn with ordinary blending");
        MovieClipNode.ApplyBlend(screen, 8);
        Is(Additive(screen), "add: not additive");
        screen.QueueFree();

        var own = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
        var holder = new Node2D { Material = own }; var content = new Sprite2D();
        holder.AddChild(content); AddChild(holder);
        MovieClipNode.ApplyBlend(holder, 8);
        Is(holder.Material == own && !content.UseParentMaterial, "own material: replaced, or its content set to take it");
        MovieClipNode.ApplyBlend(holder, 1);
        Is(holder.Material == own && !content.UseParentMaterial, "own material: cleared by a normal blend");
        holder.QueueFree();
    }

    public override void _Ready()
    {
        Settings.OriginalInventory = true;      // reads the numbers' nodes
        var args = OS.GetCmdlineUserArgs();
        int i = Array.IndexOf(args, "--shot");
        if (i >= 0 && i + 1 < args.Length) shot = args[i + 1];
    }

    public override void _Process(double delta)
    {
        frame++;
        if (frame == 2)
        {
            var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
            var movie = new UiMovie(assets, "uidamagetext");
            CheckNpcCritical(movie);
            CheckRecoverCritical(movie);
            CheckNestedAndOwnMaterials();
            if (shot != null)
            {
                // a field-like ground under the numbers, so an additive draw shows as brighter
                var bg = new CanvasLayer { Layer = -1 };
                bg.AddChild(new ColorRect { Color = new Color(0.36f, 0.45f, 0.30f), Size = new Vector2(1280, 720) });
                AddChild(bg);
                text = new DamageText(assets, Ms2.Ui.FeatureElements.Constants(assets.Packs), new Vector2(1280, 720));
                AddChild(text);
                // the clips that build on this data: recover criticals (dummy1's copy, additive throughout) on frames 3, 12
                // and 30, misses on a monster (exeff additive) on frames 3 and 8, a block on the player on frame 3. The
                // monster critical's text (dmg_mc_monstercri) is in commondamagefont, not uidamagetext; damage_fonts checks it.
                var poses = new (int Grade, bool Pc, string Name, int Frame, Vector2 At)[]
                {
                    (5, true, "RecoverCritical", 3, new Vector2(200, 220)), (5, true, "RecoverCritical", 12, new Vector2(560, 220)),
                    (5, true, "RecoverCritical", 30, new Vector2(920, 220)),
                    (2, false, null, 3, new Vector2(200, 500)), (2, false, null, 8, new Vector2(560, 500)), (3, true, null, 3, new Vector2(920, 500)),
                };
                int built = 0;
                foreach (var p in poses)
                {
                    if (!text.FloatForCheck(p.Grade, p.Pc, p.Name)) { Is(false, $"shot: grade {p.Grade} {p.Name} not built"); continue; }
                    text.PoseForCheck(built++, p.Frame, p.At);
                }
            }
        }
        else if (frame == 6 && shot != null)
        {
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(shot);
            GD.Print($"move blend: shot {img.GetWidth()}x{img.GetHeight()}");
        }
        else if (frame == 8)
        {
            GD.Print($"move blend: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails.Take(12)))}");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
    }
}
