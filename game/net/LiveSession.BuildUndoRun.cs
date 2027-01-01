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
/// buildundo:item:other[:count[:old+old]]  the build mode with the item; places count (10) of them by hand, moves the third to a free cell (taken away, placed there), turns it, replaces the first
///            with the other item and takes the second away; one press of undo by mistake after each kind of change, which one press of
///            redo makes good; then everything back with fast presses of the undo key, everything again
///            with the redo key, back with the window's button (a phone: the strip's) and again with it. After each round the cubes,
///            the furnishing storage and the wallet are compared with what they were. Leaving the build mode empties the list.
///            Pieces of the named old items, left by an earlier run, go to the storage first. A conversation (a quest's, over the whole
///            screen) is ended before each part: undo and redo do nothing while one is open.
/// </summary>
public partial class LiveSession
{
    async Task BuildUndoStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        var a = step["buildundo:".Length..].Split(':');
        int itemId = int.Parse(a[0]), other = int.Parse(a[1]), count = a.Length > 2 ? int.Parse(a[2]) : 10;
        const int HomeMap = 62000000;
        int[] old = a.Length > 3 ? a[3].Split('+').Select(int.Parse).ToArray() : [];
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
            if (CurrentEntry?.MapId != HomeMap)      // the character logs in where it left: at home already, or in a town
            {
                int entered = 0;
                void Entered(int map, long ms) => entered++;
                FieldEntered += Entered;
                SendHomeWarp();
                await until(() => entered > 0, 60 * 90);
                FieldEntered -= Entered;
                check($"{step}: at home (map {CurrentEntry?.MapId})", CurrentEntry?.MapId == HomeMap);
                await frames(240);
            }
            await NoTalk(60 * 3);
            if (!await EnterBuildModeWithItem(step, itemId, hud, frames, until, check)) return;
            await until(() => CubeCraft.Guide is { RiseSpeed: 0f }, 60 * 5);
            await NoTalk(60);
            var cells = FieldCubeCells();
            var guide = CubeCraft.Guide;
            var left = cells?.PlacedKeys.Where(k => old.Contains(HousingItemAt(k))).Select(k => (Key: k, At: CubeCell.Unpack(k))).OrderByDescending(c => c.At.Z).ToList() ?? [];
            if (left.Count > 0)
            {
                foreach (var (key, at) in left) await TakeAway(at, key);
                GD.Print($"live: buildundo: {left.Count} old pieces, {left.Count(c => cells.HasCubeAtKey(c.Key))} still stand");
                SendCraftModeOff();
                await until(() => !CubeCraft.InCubeMode, 60 * 5);
                await frames(30);
                if (!await EnterBuildModeWithItem(step, itemId, hud, frames, until, check)) return;
                await until(() => CubeCraft.Guide is { RiseSpeed: 0f }, 60 * 5);
                await NoTalk(60);
                guide = CubeCraft.Guide;
            }
            var free = cells == null || guide == null || OwnPlayer == null ? [] : FreeCells(cells, count + 1);
            check($"{step}: {count + 1} free cells ({free.Count})", free.Count == count + 1);
            check($"{step}: the list of steps starts empty", !BuildSteps.CanUndo && !BuildSteps.CanRedo);
            shot("buildundo_0_empty.png");
            if (free.Count <= count) { SendCraftModeOff(); return; }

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
            // a piece placed or a house entered can bring a quest's conversation up
            async Task NoTalk(int wait)
            {
                var talk = (GetTree().GetFirstNodeInGroup(World.FieldContents.Group) as World.FieldContents)?.Talk;
                await until(() => talk?.Open == true, wait);
                if (talk?.Open != true) return;
                GD.Print("live: buildundo: a conversation is ended");
                talk.End();
                await until(() => !talk.Open, 60 * 5);
                await frames(60);
            }
            async Task TakeAway((int X, int Y, int Z) c, int key)
            {
                await Aim(c);
                if (CubeRemoveKey() == CubeCraftState.EditStop.Confirm) { MessageBoxQueue.Clear(0); await frames(20); if (cells.HasCubeAtKey(key)) CubeRemove(); }
                await until(() => !cells.HasCubeAtKey(key), 60 * 5);
                await frames(30);
            }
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

            // ---- by hand: the pieces, a move, a turn, a removal, a replacement
            int built = 0;
            foreach (var c in free.Take(count)) if (await Place(c, itemId)) built++;
            check($"{step}: {count} pieces placed ({built})", built == count);
            check($"{step}: each is a step ({BuildSteps.UndoCount})", BuildSteps.UndoCount == built);
            if (built < count) { SendCraftModeOff(); return; }
            int last = CubeCell.Key(free[^1].X, free[^1].Y, free[^1].Z), first = CubeCell.Key(free[0].X, free[0].Y, free[0].Z), second = CubeCell.Key(free[1].X, free[1].Y, free[1].Z);
            int third = CubeCell.Key(free[2].X, free[2].Y, free[2].Z);
            await TakeAway(free[2], third);
            check($"{step}: the third is moved to a free cell", !cells.HasCubeAtKey(third) && await Place(free[^1], itemId));
            cells.TryRotation(last, out float was);
            CubeRotate();
            await until(() => cells.TryRotation(last, out float now) && now != was, 60 * 5);
            await frames(30);
            check($"{step}: the moved one is turned", cells.TryRotation(last, out float turned) && turned != was);
            await TakeAway(free[1], second);
            check($"{step}: the second is taken away", !cells.HasCubeAtKey(second));
            bool picked = hud.CubePaletteSelectItemScripted(other);
            await until(() => CubeCraft.Current is { RequestPending: false, Item: { } held } && held.ItemId == other, 60 * 10);
            await frames(30);
            check($"{step}: the first is replaced (picked {picked})", await Place(free[0], other));
            int steps = count + 5;      // a move is two: taken away, placed
            var builtCubes = Cubes();
            var builtStored = Stored();
            var paid = hud.HomeInfoWallet;
            long ownItem = Pieces(itemId), ownOther = Pieces(other);
            Log("built");
            check($"{step}: {steps} steps ({BuildSteps.UndoCount}), nothing to do again", BuildSteps.UndoCount == steps && !BuildSteps.CanRedo);
            await NoTalk(60 * 3);
            shot("buildundo_0_built.png");

            // ---- four rounds: keys fast, then the buttons
            async Task Round(string name, bool redo, Func<Task> press, int presses)
            {
                await NoTalk(30);
                sent.Clear();
                int said = notices.Count;
                for (int i = 0; i < presses; i++) await press();
                await until(() => !BuildSteps.Busy && (redo ? !BuildSteps.CanRedo : !BuildSteps.CanUndo), 60 * 60);
                await frames(60);
                Log(name);
                var edits = sent.Where(s => s.Packet is not CubeCraftItemRequest).Select(s => s.At).ToList();
                ulong gap = edits.Count < 2 ? ulong.MaxValue : edits.Zip(edits.Skip(1), (x, y) => y - x).Min();
                GD.Print($"live: buildundo: {name}: {edits.Count} edits, {sent.Count - edits.Count} holds, the shortest time between two {gap} ms, notices [{string.Join(" | ", notices.Skip(said))}]");
                int wanted = redo ? steps : steps + 2;      // a piece turns one way only: a quarter turn is taken back with three more
                check($"{step}: {name}: one edit a step, three for the turn back ({edits.Count} of {wanted})", edits.Count == wanted);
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
            ulong tapped = 0;
            async Task Button(bool redo)
            {
                await NoTalk(1);
                int left = redo ? BuildSteps.RedoCount : BuildSteps.UndoCount;
                if (hud.PhoneFurnitureScripted is { } strip)
                {
                    while (Time.GetTicksMsec() - tapped < 400) await frames(1);      // two taps at one place within 0.35 s are one
                    tapped = Time.GetTicksMsec();
                    strip.Settle();
                    if (strip.Strip.Find(redo ? "redo" : "undo") is not { } part) { check($"{step}: the strip has the button", false); return; }
                    var spot = GetWindow().GetFinalTransform() * new Vector2(part.Box.X + part.Box.W / 2f, part.Box.Y + part.Box.H / 2f);
                    foreach (bool down in new[] { true, false }) { Input.ParseInputEvent(new InputEventScreenTouch { Position = spot, Pressed = down }); await frames(3); }
                    tapped = Time.GetTicksMsec();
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

            // ---- a press by mistake: one press of the other button brings the change back, at the same place and turned the same way
            foreach (string change in new[] { "replaced", "removed", "turned", "placed", "taken" })
            {
                var (had, stored) = (Cubes(), Stored());
                int undone = BuildSteps.UndoCount;
                await Button(false);
                await frames(40);
                check($"{step}: a wrong undo of what was {change} takes one step back", BuildSteps.UndoCount == undone - 1 && !Same(Cubes(), had));
                if (change == "replaced") shot("buildundo_0_wrong.png");
                await Button(true);
                await frames(40);
                check($"{step}: one redo brings back what was {change}: every piece, place and turn", BuildSteps.UndoCount == undone && Same(Cubes(), had));
                check($"{step}: one redo of what was {change}: storage and wallet as before", Same(Stored(), stored) && hud.HomeInfoWallet.Equals(paid));
                await Button(false);        // on to the change before it
                await frames(40);
            }
            while (BuildSteps.CanRedo) { int undone = BuildSteps.UndoCount; await Button(true); await frames(20); if (BuildSteps.UndoCount == undone) break; }
            check($"{step}: all of it stands again", BuildSteps.UndoCount == steps && Same(Cubes(), builtCubes) && Same(Stored(), builtStored));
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
                await NoTalk(60);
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

    /// <summary>Free cells of the own plot, the nearest first and not above or below the player: on the player's level, then, in a
    /// house, on the levels over it up to the house's height and on those under it.</summary>
    List<(int X, int Y, int Z)> FreeCells(CubeCellMap cells, int count)
    {
        var g = OwnPlayer.GlobalPosition;
        var (px, py, pz) = NearCell(new System.Numerics.Vector3(g.X, -g.Z, g.Y + 10));
        var plot = cells.Bounds == null ? cells.OwnedPlotKeys(accountId, CubeMap?.MapId ?? 0) : null;
        var levels = new List<int> { pz };
        if (cells.Bounds is { } b)
        {
            for (int z = pz + 1; z <= b.MinZ + cells.Height; z++) levels.Add(z);
            for (int z = pz - 1; z > b.MinZ; z--) levels.Add(z);
        }
        var found = new List<(int, int, int)>();
        foreach (int z in levels)
            for (int r = 1; r <= 12 && found.Count < count; r++)
                for (int dx = -r; dx <= r && found.Count < count; dx++)
                    for (int dy = -r; dy <= r && found.Count < count; dy++)
                    {
                        var (x, y) = (px + dx, py + dy);
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && cells.IsCellInBounds(x, y) && !cells.HasCubeAtKey(CubeCell.Key(x, y, z))
                            && (plot == null || plot.Contains(CubeCell.Key(x, y, z - 1)))) found.Add((x, y, z));
                    }
        GD.Print($"live: buildundo: free cells of levels {string.Join(" ", levels)}: {string.Join(" ", found)}");
        return found;
    }
}
#endif
