#if MS2_TESTHOOKS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Net;

/// <summary>
/// Live harness for undo and redo while building (<see cref="Ms2.Ui.BuildHistory"/>):
/// buildundo:item:other[:count]  the build mode with the item; places count (10) of them by hand, turns the last, replaces the first
///            with the other item and takes the second away; then everything back with fast presses of the undo key, everything again
///            with the redo key, back with the window's button (a phone: the strip's) and again with it. After each round the cubes,
///            the furnishing storage and the wallet are compared with what they were. Leaving the build mode empties the list.
/// </summary>
public partial class LiveSession
{
    async Task BuildUndoStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        var a = step["buildundo:".Length..].Split(':');
        int itemId = int.Parse(a[0]), other = int.Parse(a[1]), count = a.Length > 2 ? int.Parse(a[2]) : 10;
        var notices = new List<string>();
        var sent = new List<(ulong At, IOutPacket Packet)>();
        void Note(IOutPacket p) { if (p is CubePlaceRequest or CubeRemoveRequest or CubeRotateRequest or CubeCraftItemRequest) sent.Add((Time.GetTicksMsec(), p)); }
        var sink = SystemNoticeSink;
        SystemNoticeSink = t => { notices.Add(t); GD.Print($"live: buildundo: notice '{t}'"); sink?.Invoke(t); };
        SendTap += Note;
        try
        {
            for (int i = 0; i < 4 && hud.ShownBoxScripted() is { } box; i++) { hud.BagBoxAnswerScripted(box, 0, box.Extra ?? ""); await frames(15); }
            hud.CloseAllDialogsScripted();
            await frames(20);
            if (!await EnterBuildModeWithItem(step, itemId, hud, frames, until, check)) return;
            await until(() => CubeCraft.Guide is { RiseSpeed: 0f }, 60 * 5);
            var cells = FieldCubeCells();
            var guide = CubeCraft.Guide;
            var free = cells == null || guide == null || OwnPlayer == null ? [] : FreeCells(cells, count);
            check($"{step}: {count} free cells ({free.Count})", free.Count == count);
            check($"{step}: the list of steps starts empty", !BuildSteps.CanUndo && !BuildSteps.CanRedo);
            if (free.Count < count) { SendCraftModeOff(); return; }

            Dictionary<int, (int Item, float Yaw)> Cubes()
            {
                var all = new Dictionary<int, (int, float)>();
                foreach (int key in cells.PlacedKeys) all[key] = (HousingItemAt(key), cells.TryRotation(key, out float yaw) ? (yaw % 360 + 360) % 360 : 0);
                return all;
            }
            // by item: a piece put back may come under another id or on another stack
            Dictionary<int, long> Stored() => Furnishing.StorageItems.GroupBy(s => s.ItemId).ToDictionary(g => g.Key, g => g.Sum(s => (long)(s.Item?.Amount ?? 0)));
            static bool Same<K, V>(Dictionary<K, V> x, Dictionary<K, V> y) => x.Count == y.Count && x.All(p => y.TryGetValue(p.Key, out var v) && Equals(p.Value, v));
            long Pieces(int item) => Cubes().Values.Count(c => c.Item == item) + Stored().GetValueOrDefault(item);
            void Log(string what) => GD.Print($"live: buildundo: {what}: cubes {Cubes().Count}, stored {itemId} x{Stored().GetValueOrDefault(itemId)} {other} x{Stored().GetValueOrDefault(other)}, "
                + $"all stored {Stored().Values.Sum()}, wallet {hud.HomeInfoWallet}, undo {BuildSteps.UndoCount} redo {BuildSteps.RedoCount}, notices {notices.Count}");
            async Task Aim((int X, int Y, int Z) c)
            {
                guide = CubeCraft.Guide ?? guide;
                // GuideCell takes the guide's point moved by (75, 75, -200), so this point lands on the cell
                guide.Position = new System.Numerics.Vector3(c.X * CubeCell.Size, c.Y * CubeCell.Size, c.Z * CubeCell.Size + 210f);
                await frames(10);
            }
            async Task<bool> Place((int X, int Y, int Z) c, int item)
            {
                await Aim(c);
                if (!await ConfirmBuildItemBeforePlace(step, "place", item, hud, until, check)) return false;
                var stop = ConfirmPlacement();
                await until(() => HousingItemAt(CubeCell.Key(c.X, c.Y, c.Z)) == item, 60 * 5);
                await frames(20);
                if (HousingItemAt(CubeCell.Key(c.X, c.Y, c.Z)) == item) return true;
                GD.Print($"live: buildundo: {item} is not on {c}: {stop}");
                return false;
            }

            var startCubes = Cubes();
            var startStored = Stored();
            var startWallet = hud.HomeInfoWallet;
            Log("the start");

            // ---- by hand: the pieces, a turn, a replacement, a removal
            int built = 0;
            foreach (var c in free) if (await Place(c, itemId)) built++;
            check($"{step}: {count} pieces placed ({built})", built == count);
            check($"{step}: each is a step ({BuildSteps.UndoCount})", BuildSteps.UndoCount == built);
            if (built < count) { SendCraftModeOff(); return; }
            int last = CubeCell.Key(free[^1].X, free[^1].Y, free[^1].Z), first = CubeCell.Key(free[0].X, free[0].Y, free[0].Z), second = CubeCell.Key(free[1].X, free[1].Y, free[1].Z);
            cells.TryRotation(last, out float was);
            CubeRotate();
            await until(() => cells.TryRotation(last, out float now) && now != was, 60 * 5);
            await frames(30);
            check($"{step}: the last is turned", cells.TryRotation(last, out float turned) && turned != was);
            await Aim(free[1]);
            if (CubeRemoveKey() == CubeCraftState.EditStop.Confirm) { MessageBoxQueue.Clear(0); await frames(20); if (cells.HasCubeAtKey(second)) CubeRemove(); }
            await until(() => !cells.HasCubeAtKey(second), 60 * 5);
            await frames(30);
            check($"{step}: the second is taken away", !cells.HasCubeAtKey(second));
            bool picked = hud.CubePaletteSelectItemScripted(other);
            await until(() => CubeCraft.Current is { RequestPending: false, Item: { } held } && held.ItemId == other, 60 * 10);
            await frames(30);
            check($"{step}: the first is replaced (picked {picked})", await Place(free[0], other));
            int steps = count + 3;
            var builtCubes = Cubes();
            var builtStored = Stored();
            var paid = hud.HomeInfoWallet;
            long ownItem = Pieces(itemId), ownOther = Pieces(other);
            Log("built");
            check($"{step}: {steps} steps ({BuildSteps.UndoCount}), nothing to do again", BuildSteps.UndoCount == steps && !BuildSteps.CanRedo);
            shot("buildundo_0_built.png");

            // ---- four rounds: keys fast, then the buttons
            async Task Round(string name, bool redo, Func<Task> press, int presses)
            {
                sent.Clear();
                int said = notices.Count;
                for (int i = 0; i < presses; i++) await press();
                await until(() => !BuildSteps.Busy && (redo ? !BuildSteps.CanRedo : !BuildSteps.CanUndo), 60 * 60);
                await frames(60);
                Log(name);
                var edits = sent.Where(s => s.Packet is not CubeCraftItemRequest).Select(s => s.At).ToList();
                ulong gap = edits.Count < 2 ? ulong.MaxValue : edits.Zip(edits.Skip(1), (x, y) => y - x).Min();
                GD.Print($"live: buildundo: {name}: {edits.Count} edits, {sent.Count - edits.Count} holds, the shortest time between two {gap} ms, notices [{string.Join(" | ", notices.Skip(said))}]");
                check($"{step}: {name}: one edit a step ({edits.Count})", edits.Count == steps);
                check($"{step}: {name}: never two within {BuildHistory.EditMs} ms ({gap})", gap >= BuildHistory.EditMs);
                check($"{step}: {name}: the cubes are as they were", Same(Cubes(), redo ? builtCubes : startCubes));
                if (redo) check($"{step}: {name}: the storage is as it was", Same(Stored(), builtStored));
                check($"{step}: {name}: no piece came or went", Pieces(itemId) == ownItem && Pieces(other) == ownOther);
                check($"{step}: {name}: the wallet stays ({paid} -> {hud.HomeInfoWallet})", hud.HomeInfoWallet == paid);
                check($"{step}: {name}: the list has the steps on its other side ({BuildSteps.UndoCount}, {BuildSteps.RedoCount})",
                    redo ? BuildSteps.UndoCount == steps && !BuildSteps.CanRedo : BuildSteps.RedoCount == steps && !BuildSteps.CanUndo);
            }
            async Task PressKey(Key key)
            {
                foreach (bool down in new[] { true, false })
                {
                    Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, KeyLabel = key, CtrlPressed = true, Pressed = down });
                    await frames(1);
                }
            }
            async Task Button(bool redo)
            {
                int left = redo ? BuildSteps.RedoCount : BuildSteps.UndoCount;
                if (hud.PhoneFurnitureScripted is { } strip)
                {
                    strip.Settle();
                    if (strip.Strip.Find(redo ? "redo" : "undo") is not { } part) { check($"{step}: the strip has the button", false); return; }
                    var spot = GetWindow().GetFinalTransform() * new Vector2(part.Box.X + part.Box.W / 2f, part.Box.Y + part.Box.H / 2f);
                    foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventScreenTouch { Position = spot, Pressed = down }); await frames(3); }
                }
                else
                {
                    if (hud.FindChild("CubePaletteCanvas", true, false) is not CanvasItem window) { check($"{step}: the window has the button", false); return; }
                    var at = window.GetGlobalTransformWithCanvas() * new Vector2((float)((redo ? CubePaletteWindow.RedoX : CubePaletteWindow.UndoX) + CubePaletteWindow.StepWidth / 2),
                        (float)(CubePaletteWindow.StepY + CubePaletteWindow.StepHigh / 2));
                    GetViewport().WarpMouse(at);
                    await frames(3);
                    foreach (bool down in new[] { true, false })
                    {
                        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, ButtonMask = down ? MouseButtonMask.Left : 0, Pressed = down, Position = at, GlobalPosition = at });
                        await frames(3);
                    }
                }
                await until(() => !BuildSteps.Busy && (redo ? BuildSteps.RedoCount : BuildSteps.UndoCount) < left, 60 * 8);
            }
            bool bought = !paid.Equals(startWallet);
            int before = notices.Count;
            await Round("undo by key", false, () => PressKey(Key.Z), 20);
            if (bought)
            {
                string line = BuildStepText(BuildHistoryNote.BoughtStays);
                check($"{step}: a bought piece's way is said", notices.Skip(before).Contains(line));
            }
            else check($"{step}: the storage is as at the start", Same(Stored(), startStored));
            shot("buildundo_1_back.png");
            await Round("redo by key", true, () => PressKey(Key.Y), 20);
            shot("buildundo_2_again.png");
            await Round("undo by button", false, () => Button(false), steps);
            shot("buildundo_3_back.png");
            await Round("redo by button", true, () => Button(true), steps);
            shot("buildundo_4_again.png");

            // ---- half of it back, then out: the list is empty in the next building session, the pieces stay as they are
            await Round("undo by key again", false, () => PressKey(Key.Z), 20);
            SendCraftModeOff();
            await until(() => !CubeCraft.InCubeMode, 60 * 5);
            await frames(30);
            check($"{step}: leaving the build mode empties the list", !BuildSteps.CanUndo && !BuildSteps.CanRedo);
            if (await EnterBuildModeWithItem(step, itemId, hud, frames, until, check))
            {
                sent.Clear();
                await PressKey(Key.Y);
                await frames(60);
                check($"{step}: the redo key does nothing in a new building session", sent.Count == 0 && Same(Cubes(), startCubes));
                SendCraftModeOff();
                await until(() => !CubeCraft.InCubeMode, 60 * 5);
            }
            Log("the end");
        }
        finally { SendTap -= Note; SystemNoticeSink = sink; }
    }

    /// <summary>Free cells of the own plot on the player's level, the nearest first, not the one the player stands in.</summary>
    List<(int X, int Y, int Z)> FreeCells(CubeCellMap cells, int count)
    {
        var g = OwnPlayer.GlobalPosition;
        var (px, py, pz) = NearCell(new System.Numerics.Vector3(g.X, -g.Z, g.Y + 10));
        var plot = cells.Bounds == null ? cells.OwnedPlotKeys(accountId, CubeMap?.MapId ?? 0) : null;
        var found = new List<(int, int, int)>();
        for (int r = 1; r <= 12 && found.Count < count; r++)
            for (int dx = -r; dx <= r && found.Count < count; dx++)
                for (int dy = -r; dy <= r && found.Count < count; dy++)
                {
                    var (x, y) = (px + dx, py + dy);
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && cells.IsCellInBounds(x, y) && !cells.HasCubeAtKey(CubeCell.Key(x, y, pz))
                        && (plot == null || plot.Contains(CubeCell.Key(x, y, pz - 1)))) found.Add((x, y, pz));
                }
        return found;
    }
}
#endif
