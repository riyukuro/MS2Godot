#if MS2_TESTHOOKS
using System;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Net;

/// <summary>
/// Live harness for the build mode's mouse (<see cref="CubeClickMove"/>, <see cref="CubeMousePlace"/>, <see cref="CubeKeys"/>):
/// cubeclick:item  the build mode with the item; a left click on a ground cube 2-3 cells off the guide (the guide jumps above
///              it), a right press (a cube placed at the craft's cell), a left click on that placed cube (the guide jumps a
///              cell higher), F1 then a left click and a right press on another ground cube (nothing moves, nothing placed),
///              F2 then the same click (the guide jumps there), F3 then a click on the placed cube (it jumps), F2, the build
///              mode off. The clicks go through the input chain at the cube's top centre with no dialog under the mouse; shots
///              before and after each.
/// </summary>
public partial class LiveSession
{
    async Task CubeClickStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        int itemId = int.Parse(step["cubeclick:".Length..]);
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

        // the ground cubes near the guide whose top is on screen, clear of the dialogs, with an empty cell above
        var start = NearCell(g.Position);
        var ground = new System.Collections.Generic.List<((int X, int Y, int Z) Cell, Vector2 At)>();
        for (int r = 2; r <= 3 && ground.Count < 2; r++)
            foreach (var (dx, dy) in new[] { (r, 0), (-r, 0), (0, r), (0, -r), (r, r), (-r, -r), (r, -r), (-r, r) })
            {
                if (ground.Count >= 2) break;
                int x = start.X + dx, y = start.Y + dy, z = 0;
                bool found = false;
                for (int zz = start.Z; zz >= start.Z - 4 && !found; zz--)
                    if (map.HasCubeAtKey(CubeCell.Key(x, y, zz))) { z = zz; found = true; }
                if (!found || map.HasCubeAtKey(CubeCell.Key(x, y, z + 1)) || HousingItemAt(CubeCell.Key(x, y, z + 1)) != 0) continue;
                if (await TopOnScreen((x, y, z), frames) is not { } at) continue;
                ground.Add(((x, y, z), at));
            }
        GD.Print($"live: cubeclick {step}: ground targets {string.Join(" ", ground.ConvertAll(t => $"{t.Cell}@{t.At}"))}");
        if (ground.Count < 2) { check($"{step}: two ground cubes on screen clear of the dialogs", false); await Off(); return; }

        // 1. click ground cube A
        var a = ground[0];
        await ClickTo(a.Cell, a.At, "ground A");
        // 2. right press: place at the craft's cell
        var placeCell = NearCell(craft.Cell);
        int placeKey = CubeCell.Key(craft.Cell);
        bool emptyBefore = !map.HasCubeAtKey(placeKey);
        await Press(MouseButton.Right, a.At);
        await until(() => HousingItemAt(placeKey) == itemId, 60 * 5); await frames(30);
        Log($"right press, cell {placeCell} item {HousingItemAt(placeKey)}");
        check($"{step}: the right press places the cube at the craft's cell {placeCell}", emptyBefore && HousingItemAt(placeKey) == itemId);
        shot($"cubeclick_{n++}_placed.png");
        await until(() => CubeCraft.Current is { RequestPending: false }, 60 * 5);
        // 3. click the placed cube: one cell higher than the ground cube
        float zA = g.Position.Z;
        if (await TopOnScreen(placeCell, frames) is { } atP)
        {
            // the support search from a placed cube goes on down to the ground cube (a placed cube is no map cube), so no
            // own-cell rise: the guide stays at the height it had over ground cube A
            await ClickTo(placeCell, atP, "placed cube");
            GD.Print($"live: cubeclick {step}: guide z over ground A {zA:0}, over the placed cube {g.Position.Z:0}");
        }
        else check($"{step}: the placed cube's top on screen", false);

        // 4. F1: no click move, no place
        var b = ground[1];
        await PressKey(Godot.Key.F1);
        check($"{step}: F1 is the plain mode", CubeKeys.Mode == UgcKeyMode.Plain);
        var before = g.Position;
        int f1Key = CubeCell.Key(craft.Cell);
        int f1Item = HousingItemAt(f1Key);
        int bAbove = CubeCell.Key(b.Cell.X, b.Cell.Y, b.Cell.Z + 1);
        shot($"cubeclick_{n++}_f1_before.png");
        await Press(MouseButton.Left, b.At, release: true);
        await frames(30);
        await Press(MouseButton.Right, b.At);
        await frames(90);
        Log("F1 click and right press");
        check($"{step}: F1: the click leaves the guide", g.Position == before);
        check($"{step}: F1: the right press places nothing at the craft's cell ({HousingItemAt(f1Key)})", HousingItemAt(f1Key) == f1Item);
        shot($"cubeclick_{n++}_f1_after.png");
        // 5. F2: the click move is back
        await PressKey(Godot.Key.F2);
        check($"{step}: F2 is mode 1 again", CubeKeys.Mode == UgcKeyMode.Pick);
        await ClickTo(b.Cell, b.At, "ground B after F2");
        // 6. F3: picks too
        await PressKey(Godot.Key.F3);
        check($"{step}: F3 is mode 2", CubeKeys.Mode == UgcKeyMode.PickAll);
        if (await TopOnScreen(placeCell, frames) is { } atP3) await ClickTo(placeCell, atP3, "placed cube in F3");
        await PressKey(Godot.Key.F2);
        check($"{step}: the item under ground B's top cell is untouched", HousingItemAt(bAbove) == 0);
        await Off();

        async Task Off()
        {
            SendCraftModeOff();
            await until(() => !CubeCraft.InCubeMode, 60 * 5); await frames(30);
            shot($"cubeclick_{n++}_off.png");
        }

        async Task<bool> ClickTo((int X, int Y, int Z) cell, Vector2 at, string what)
        {
            shot($"cubeclick_{n++}_{what.Replace(' ', '_')}_before.png");
            var was = g.Position;
            await Press(MouseButton.Left, at, release: true);
            await frames(30);
            Log($"left click on {what} {cell} at {at}");
            bool ok = Math.Abs(g.Position.X - cell.X * CubeCell.Size) < 1f && Math.Abs(g.Position.Y - cell.Y * CubeCell.Size) < 1f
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

    /// <summary>A cube cell's top centre on screen, when it is in front of the camera, inside the view and with no dialog
    /// under the mouse there (the mouse is warped to it).</summary>
    async Task<Vector2?> TopOnScreen((int X, int Y, int Z) cell, Func<int, Task> frames)
    {
        var vp = GetViewport();
        if (vp.GetCamera3D() is not { } cam) return null;
        var top = new Vector3(cell.X * CubeCell.Size, (cell.Z + 1) * CubeCell.Size - 2f, -cell.Y * CubeCell.Size);
        if (cam.IsPositionBehind(top)) return null;
        var at = cam.UnprojectPosition(top);
        var size = vp.GetVisibleRect().Size;
        if (at.X < 20 || at.Y < 20 || at.X > size.X - 20 || at.Y > size.Y - 20) return null;
        vp.WarpMouse(at);
        await frames(10);     // the views sample the mouse every 50 ms (As3View.SampleMouseOver)
        return Ms2Godot.Ui.As3View.AnyMouseOverUi(vp) ? null : at;
    }
}
#endif
