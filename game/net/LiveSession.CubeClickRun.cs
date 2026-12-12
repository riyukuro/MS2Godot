#if MS2_TESTHOOKS
using System;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Net;

/// <summary>
/// Live harness for the build mode's mouse (<see cref="CubeClickMove"/>, <see cref="CubeMousePlace"/>, <see cref="CubeKeys"/>):
/// cubeclick:item  the build mode with the item; a left click on a ground cube 2-4 cells off the guide (the guide jumps above
///              it), a right press (the item placed at the craft's cell, its buy box answered yes; a taken cell is
///              retrieved first), F1 then a left click and a
///              right press on another ground cube (nothing moves, nothing placed), F2 then the same click (the guide
///              jumps there), a click on the placed item (the guide goes back over it), F3 then a click on a third
///              ground cube (it jumps), F2, the build
///              mode off. The clicks go through the input chain at the cube's top centre with no dialog under the mouse; shots
///              before and after each.
/// </summary>
public partial class LiveSession
{
    async Task CubeClickStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        int itemId = int.Parse(step["cubeclick:".Length..]);
        // the login's windows (daily missions) and a left box (the go home's "already there") would sit over the targets
        for (int i = 0; i < 4 && hud.ShownBoxScripted() is { } box; i++) { hud.BagBoxAnswerScripted(box, 0, box.Extra ?? ""); await frames(15); }
        hud.CloseAllDialogsScripted(); await frames(20);
        if (!await EnterBuildModeWithItem(step, itemId, hud, frames, until, check)) return;
        await until(() => CubeCraft.Guide is { RiseSpeed: 0f }, 60 * 5);
        await frames(30);
        if (CubeCraft.Guide is not { } g || CubeCraft.Current is not { } craft || FieldCubeCells() is not { } map || triggerField == null)
        { check($"{step}: guide, craft and cube map", false); return; }
        bool OnGuide() => triggerField.CameraTarget is { } t && t.DistanceTo(new Vector3(g.Position.X, g.Position.Z, -g.Position.Y)) < 1f;
        void Log(string phase) => GD.Print($"live: cubeclick {step}: {phase}: mode {CubeKeys.Mode}, guide ({g.Position.X:0},{g.Position.Y:0},{g.Position.Z:0}), craft cell {craft.Cell}, camera on guide {OnGuide()}");
        int n = 0;
        Log("start");
        shot($"cubeclick_{n++}_start.png");

        // 1. click ground cube A (each target is looked for round the guide right before its click: the camera follows it)
        // A at least 3 cells in from both of the guide's sides (the guide starts in the room's front corner): the camera draws
        // its guide low on the view, so an item placed by a front edge sits under the palette with no ground in front of it
        // left on screen to walk the guide to
        var startCell = NearCell(g.Position);
        if ((await NextGround("A", keep: c => c.X >= startCell.X + 3 && c.Y >= startCell.Y + 3, must: false) ?? await NextGround("A on any side"))
            is not { } a) { await Off(); return; }
        await ClickTo(a.Cell, "ground A");
        // 2. right press: place at the craft's cell
        var placeCell = NearCell(craft.Cell);
        int placeKey = CubeCell.Key(craft.Cell);
        // vfunc_5 (:2031-2046): a cube at the craft's cell is retrieved (FUN_140ef3840), else the held one placed (FUN_140ef2fb0)
        if (map.HasCubeAtKey(placeKey))
        {
            int had = HousingItemAt(placeKey);
            await Press(MouseButton.Right, a.At);
            await until(() => !map.HasCubeAtKey(placeKey), 60 * 5); await frames(30);
            Log($"right press on the taken cell {placeCell} (item {had})");
            check($"{step}: the right press on a taken cell {placeCell} retrieves its cube", !map.HasCubeAtKey(placeKey));
            shot($"cubeclick_{n++}_retrieved.png");
            await until(() => CubeCraft.Current is { RequestPending: false }, 60 * 5);
        }
        bool emptyBefore = !map.HasCubeAtKey(placeKey);
        await Press(MouseButton.Right, a.At);
        // an item not in the bag asks first (box 0x1a, PlaceOrBuySelected); yes buys and places it
        await until(() => HousingItemAt(placeKey) == itemId || hud.ShownBoxScripted() != null, 60 * 5); await frames(20);
        if (hud.ShownBoxScripted() is { } buy)
        {
            shot($"cubeclick_{n++}_buy_box.png");
            GD.Print($"live: cubeclick {step}: right press box \"{buy.Msg}\" yes: {(hud.BagBoxAnswerScripted(buy, 0, buy.Extra ?? "") ? "answered" : "no box")}");
        }
        await until(() => HousingItemAt(placeKey) == itemId, 60 * 5); await frames(30);
        Log($"right press, cell {placeCell} item {HousingItemAt(placeKey)}");
        check($"{step}: the right press places the cube at the craft's cell {placeCell}", emptyBefore && HousingItemAt(placeKey) == itemId);
        shot($"cubeclick_{n++}_placed.png");
        await until(() => CubeCraft.Current is { RequestPending: false }, 60 * 5);
        float zA = g.Position.Z;

        // 3. F1: no click move, no place
        // B no further toward the view's top than the placed item: the home camera looks along +x +y, so a cell with a lower
        // x + y than the guide's draws lower, and from a guide past the item the item would sit under the palette
        // (a guide next to the room's front edge, or with the palette over every such cell, has none: then any side, and the
        // walk toward the placed item below brings it back clear)
        if ((await NextGround("B", keep: c => c.X + c.Y <= placeCell.X + placeCell.Y, must: false) ?? await NextGround("B on any side"))
            is not { } b) { await Off(); return; }
        await PressKey(Godot.Key.F1);
        check($"{step}: F1 is the plain mode", CubeKeys.Mode == UgcKeyMode.Plain);
        var before = g.Position;
        int f1Key = CubeCell.Key(craft.Cell);
        int f1Item = HousingItemAt(f1Key);
        int bAbove = CubeCell.Key(b.Cell.X, b.Cell.Y, b.Cell.Z + 1);
        var bAt = await Aim(b.Cell) ?? b.At;
        shot($"cubeclick_{n++}_f1_before.png");
        await Press(MouseButton.Left, bAt, release: true);
        await frames(30);
        await Press(MouseButton.Right, bAt);
        await frames(90);
        Log("F1 click and right press");
        check($"{step}: F1: the click leaves the guide", g.Position == before);
        check($"{step}: F1: the right press places nothing at the craft's cell ({HousingItemAt(f1Key)})", HousingItemAt(f1Key) == f1Item);
        check($"{step}: F1: the right press asks nothing", hud.ShownBoxScripted() == null);
        shot($"cubeclick_{n++}_f1_after.png");
        // 4. F2: the click move is back
        await PressKey(Godot.Key.F2);
        check($"{step}: F2 is mode 1 again", CubeKeys.Mode == UgcKeyMode.Pick);
        await ClickTo(b.Cell, "ground B after F2");
        // 5. from B, click the placed item: the support search from a placed item goes on down to the ground cube under it (a
        // placed item is no map cube), so the guide lands at the height it had over ground cube A
        // (a KFM function cube's actor is picked by its own meshes, FieldCubes.Pick)
        bool actor = triggerField.PlacedCubes is { } fieldCubes && fieldCubes.AnimatedAtScripted(placeKey);
        if (actor) GD.Print($"live: cubeclick {step}: the placed item {itemId} at {placeCell} is a KFM function cube actor");
        {
            // the camera on B can leave the placed item under the palette or off the view's bottom: walk the guide to the
            // ground cell nearest the item's column (cell steps) until the item is clear
            for (int i = 0; i < 4 && await Aim(placeCell) == null; i++)
                if (await NextGround($"toward the placed item {i}", keep: c => c.X + c.Y <= placeCell.X + placeCell.Y, score: (c, _) => MathF.Abs(c.X - placeCell.X) + MathF.Abs(c.Y - placeCell.Y)) is { } near)
                    await ClickTo(near.Cell, $"ground toward the placed item {i}");
            if (await ClickTo(placeCell, "placed item", exact: !actor))
            {
                GD.Print($"live: cubeclick {step}: guide z over ground A {zA:0}, over the placed item {g.Position.Z:0}");
                // the craft's cell is the item's own again, so a right press retrieves it (and leaves the home as it was); over a
                // KFM actor's raised mesh the craft can sit a cell higher, where a right press would place, not retrieve
                if (CubeCell.Key(craft.Cell) != placeKey)
                    GD.Print($"live: cubeclick {step}: the craft over the placed item is at {NearCell(craft.Cell)}, not its cell: no right press");
                else if (await Aim(placeCell) is { } itemAt)
                {
                    await Press(MouseButton.Right, itemAt);
                    await until(() => HousingItemAt(placeKey) == 0, 60 * 5); await frames(30);
                    Log($"right press on the placed item {placeCell}");
                    check($"{step}: the right press on the placed item retrieves it", HousingItemAt(placeKey) == 0);
                    shot($"cubeclick_{n++}_item_retrieved.png");
                    await until(() => CubeCraft.Current is { RequestPending: false }, 60 * 5);
                }
            }
        }
        // 6. F3: picks too (ground C)
        await PressKey(Godot.Key.F3);
        check($"{step}: F3 is mode 2", CubeKeys.Mode == UgcKeyMode.PickAll);
        if (await NextGround("C") is { } c) await ClickTo(c.Cell, "ground C in F3");
        await PressKey(Godot.Key.F2);
        check($"{step}: the item under ground B's top cell is untouched", HousingItemAt(bAbove) == 0);
        await Off();

        // a ground cube 2-6 cells round the guide (or round a given cell) whose top is on screen, clear of the dialogs, with
        // an empty cell above, not under the guide; with a score, the lowest-scored of all of them
        async Task<((int X, int Y, int Z) Cell, Vector2 At)?> NextGround(string name, (int X, int Y, int Z)? around = null,
            Func<(int X, int Y, int Z), Vector2, float> score = null, Func<(int X, int Y, int Z), bool> keep = null, bool must = true)
        {
            ((int X, int Y, int Z) Cell, Vector2 At)? best = null;
            await until(OnGuide, 60 * 3); await frames(20);
            var start = around ?? NearCell(g.Position);
            var guideCell = NearCell(g.Position);
            for (int r = 2; r <= 6; r++)
                for (int dx = -r; dx <= r; dx++)
                for (int dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    int x = start.X + dx, y = start.Y + dy, z = 0;
                    if (x == guideCell.X && y == guideCell.Y || keep != null && !keep((x, y, start.Z))) continue;
                    bool found = false;
                    for (int zz = start.Z; zz >= start.Z - 4 && !found; zz--)
                        if (map.HasCubeAtKey(CubeCell.Key(x, y, zz))) { z = zz; found = true; }
                    // a map cube, no placed item (an item left by an earlier run sits in the map too)
                    if (!found || HousingItemAt(CubeCell.Key(x, y, z)) != 0 || map.HasCubeAtKey(CubeCell.Key(x, y, z + 1)) || HousingItemAt(CubeCell.Key(x, y, z + 1)) != 0) continue;
                    if (await TopOnScreen((x, y, z), frames) is not { } at) continue;
                    // a folded or hidden map cube is in the map but not drawn: take only a cell whose own mesh is the first
                    // pick record under that point
                    if (FirstPickCell(at) != (x, y, z)) continue;
                    if (score != null) { if (best is not { } b0 || score((x, y, z), at) < score(b0.Cell, b0.At)) best = ((x, y, z), at); continue; }
                    GD.Print($"live: cubeclick {step}: ground {name} ({x}, {y}, {z}) at {at}");
                    return ((x, y, z), at);
                }
            if (best is { } pick)
            {
                GD.Print($"live: cubeclick {step}: ground {name} {pick.Cell} at {pick.At}");
                return pick;
            }
            if (must) check($"{step}: a ground cube {name} on screen round the guide, clear of the dialogs", false);
            else GD.Print($"live: cubeclick {step}: no ground {name} on screen round the guide");
            return null;
        }

        async Task Off()
        {
            SendCraftModeOff();
            await until(() => !CubeCraft.InCubeMode, 60 * 5); await frames(30);
            shot($"cubeclick_{n++}_off.png");
        }

        // a cell's top centre on screen once the camera is back on the guide, when that cell's own mesh is the first pick
        // record there
        async Task<Vector2?> Aim((int X, int Y, int Z) cell)
        {
            await until(OnGuide, 60 * 3); await frames(20);
            // the top centre, then lower in the cell: a placed item's mesh need not fill its cell
            foreach (float rise in new[] { CubeCell.Size - 2f, CubeCell.Size * 0.5f, 20f })
                if (await TopOnScreen(cell, frames, rise) is { } at && FirstPickCell(at) == cell)
                    return at;
            return null;
        }

        // exact: the guide over the cell's centre (a map cube or a placed cube mesh has its translate there); a KFM actor's hit
        // mesh hangs off a bone, and the click move puts the guide over that mesh's world translate (vfunc_1 :1999-2016,
        // CubeCraftState.ClickMoveGuide), so only its column is checked
        async Task<bool> ClickTo((int X, int Y, int Z) cell, string what, bool exact = true)
        {
            if (await Aim(cell) is not { } at)
            {
                // what each aim height saw: the point, a dialog there, the first pick records
                var cam = GetViewport().GetCamera3D();
                foreach (float rise in new[] { CubeCell.Size - 2f, CubeCell.Size * 0.5f, 20f })
                {
                    var p = cam.UnprojectPosition(new Vector3(cell.X * CubeCell.Size, cell.Z * CubeCell.Size + rise, -cell.Y * CubeCell.Size));
                    var hits = triggerField.PlacedCubes.PickCubes(cam.ProjectRayOrigin(p), cam.ProjectRayNormal(p));
                    var list = new System.Text.StringBuilder();
                    for (int i = 0; i < hits.Length && i < 4; i++) list.Append($" ({hits[i].MeshOrigin.X:0},{hits[i].MeshOrigin.Y:0},{hits[i].MeshOrigin.Z:0})");
                    GD.Print($"live: cubeclick {step}: aim {what} rise {rise}: at {p}, view {GetViewport().GetVisibleRect().Size}, records{list}");
                }
                check($"{step}: {what} {cell} on screen, clear of the dialogs and first under the mouse", false);
                return false;
            }
            shot($"cubeclick_{n++}_{what.Replace(' ', '_')}_before.png");
            var was = g.Position;
            await Press(MouseButton.Left, at, release: true);
            await frames(30);
            Log($"left click on {what} {cell} at {at}");
            // the guide keeps the hit mesh's x and y, so its truncated cell is the one the aim checked
            var over = CubeCell.Of(g.Position);
            bool ok = (exact ? Math.Abs(g.Position.X - cell.X * CubeCell.Size) < 1f && Math.Abs(g.Position.Y - cell.Y * CubeCell.Size) < 1f
                    : over.X == cell.X && over.Y == cell.Y)
                && g.Position.Z > (cell.Z + 1) * CubeCell.Size && g.Position != was;
            check($"{step}: the click on {what} {cell} takes the guide over it ({g.Position.X:0},{g.Position.Y:0},{g.Position.Z:0})", ok);
            check($"{step}: the camera follows the guide after the click on {what}", OnGuide());
            shot($"cubeclick_{n++}_{what.Replace(' ', '_')}_after.png");
            return ok;
        }

        async Task Press(MouseButton button, Vector2 at, bool release = false)
        {
            GetViewport().WarpMouse(at);
            await frames(10);
            var mask = button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right;
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = true, ButtonMask = mask, Position = at, GlobalPosition = at });
            await frames(3);
            Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false, Position = at, GlobalPosition = at });
            await frames(3);
        }

        async Task PressKey(Key key)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
            await frames(3);
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
            await frames(10);
            Log($"{key} released");
        }
    }

    /// <summary>The cell the click move tests for the first pick record under a screen point: GetCubeAtPoint of the mesh's
    /// world translate 75 up (uiugccubepalettedialog.cpp:2007-2012), so the truncated cell (FUN_1408a1430). A KFM actor's
    /// pole hangs off a bone whose translate can truncate into the next cell, and the ground under an item has its column
    /// but not its cell: both would let the click take a record behind. The target check only; the click itself goes
    /// through the input chain.</summary>
    (int X, int Y, int Z)? FirstPickCell(Vector2 at)
    {
        if (triggerField is not { } f || !IsInstanceValid(f) || f.PlacedCubes is not { } cubes || GetViewport().GetCamera3D() is not { } cam)
            return null;
        var hits = cubes.PickCubes(cam.ProjectRayOrigin(at), cam.ProjectRayNormal(at));
        if (hits.Length == 0) return null;
        return CubeCell.Of(hits[0].MeshOrigin + new System.Numerics.Vector3(0f, 0f, CubeCraftState.ClickMoveCellRise));
    }

    /// <summary>A cube cell's top centre (or the point <paramref name="rise"/> above its floor) on screen, when it is in front of the camera, inside the view and with no dialog
    /// under the mouse there or 16 px round it (the mouse is warped to each).</summary>
    async Task<Vector2?> TopOnScreen((int X, int Y, int Z) cell, Func<int, Task> frames, float rise = CubeCell.Size - 2f)
    {
        var vp = GetViewport();
        if (vp.GetCamera3D() is not { } cam) return null;
        var top = new Vector3(cell.X * CubeCell.Size, cell.Z * CubeCell.Size + rise, -cell.Y * CubeCell.Size);
        if (cam.IsPositionBehind(top)) return null;
        var at = cam.UnprojectPosition(top);
        var size = vp.GetVisibleRect().Size;
        if (at.X < 20 || at.Y < 20 || at.X > size.X - 20 || at.Y > size.Y - 20) return null;
        // the point and 16 px round it clear of the dialogs: a dialog's frame can take a click a few pixels off its art
        foreach (var off in new[] { new Vector2(0, 16), new Vector2(0, -16), new Vector2(16, 0), new Vector2(-16, 0) })
        {
            vp.WarpMouse(at + off);
            await frames(10);     // the views sample the mouse every 50 ms (As3View.SampleMouseOver)
            if (Ms2Godot.Ui.As3View.AnyMouseOverUi(vp)) return null;
        }
        vp.WarpMouse(at);
        await frames(10);     // the views sample the mouse every 50 ms (As3View.SampleMouseOver)
        return Ms2Godot.Ui.As3View.AnyMouseOverUi(vp) ? null : at;
    }
}
#endif
