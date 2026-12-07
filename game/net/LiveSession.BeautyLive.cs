using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's beauty shop steps (MS2_LIVE_COMBAT_STEP), after a talk that opened the shop:
/// beautyshop:look waits for the shop and logs its page and items; beautyshop:pick:&lt;index&gt; raises the movie's onchangeitem for that
/// listed item; beautyshop:save raises onclicksave and logs whether the bill opened; beautyshop:billcancel answers the open bill with a result other than 0 (no purchase); beautyshop:drag:&lt;dx&gt; right-drags dx pixels mid screen (the camera edit dialog turns the avatar); beautyshop:camedit logs that dialog; beautyshop:close raises onclickclose and answers a leave box yes.
/// </summary>
public partial class LiveSession
{
    internal async Task<bool> BeautyShopStep(string step, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        if (!step.StartsWith("beautyshop:")) return false;
        var a = step.Split(':');
        var hud = player?.GetTree().CurrentScene as Ms2Godot.Ui.HudScene;
        if (hud == null) { check($"{step}: the HUD", false); return true; }
        switch (a[1])
        {
            case "look":
                await until(() => hud.BeautyShopScripted, 60 * 20);
                check($"{step}: the beauty shop opened", hud.BeautyShopScripted);
                await frames(120);
                GD.Print($"live: beautyshop look: {hud.BeautyShopLine()}");
                shot("beautyshop_look.png");
                break;
            case "pick":
            {
                int index = int.Parse(a[2]);
                int id = hud.BeautyShopItemId(index);
                check($"{step}: a listed item", id != 0);
                bool ok = id != 0 && hud.BeautyShopCallback("onchangeitem", id.ToString(), index);
                await frames(120);
                GD.Print($"live: beautyshop pick {index} (item {id}): callback {ok}, {hud.BeautyShopLine()}");
                shot($"beautyshop_pick{index}.png");
                break;
            }
            case "save":
            {
                bool ok = hud.BeautyShopCallback("onclicksave");
                await until(() => hud.BeautyBillScripted, 60 * 5);
                await frames(60);
                GD.Print($"live: beautyshop save: callback {ok}, bill open {hud.BeautyBillScripted}, {hud.BeautyShopLine()}");
                shot("beautyshop_bill.png");
                break;
            }
            case "close":
            {
                bool ok = hud.BeautyShopCallback("onclickclose");
                await frames(60);
                if (!Ms2.Ui.Hud.MessageBoxQueue.IsIdle)
                {
                    GD.Print($"live: beautyshop close: leave box \"{Ms2.Ui.Hud.MessageBoxQueue.Current()?.Msg}\" answered yes");
                    shot("beautyshop_leavebox.png");
                    Ms2.Ui.Hud.MessageBoxQueue.Layer?.ProcessKey("enter");
                    await frames(60);
                }
                GD.Print($"live: beautyshop close: callback {ok}, {hud.BeautyShopLine()}");
                shot("beautyshop_closed.png");
                break;
            }
            case "billcancel":
            {
                bool ok = hud.BeautyBillSubmit(1);
                await frames(60);
                GD.Print($"live: beautyshop billcancel: callback {ok}, bill open {hud.BeautyBillScripted}, {hud.BeautyShopLine()}");
                shot("beautyshop_billcancel.png");
                break;
            }
            case "drag":
            {
                // beautyshop:drag:<dx>: a right-button drag of dx pixels at the middle of the screen through the scene's _Input, as
                // a player turns the avatar in the shop (the camera edit dialog's vfunc_36 / vfunc_38 / vfunc_35)
                int dx = int.Parse(a[2]);
                check($"{step}: the camera edit dialog is open", hud.CameraEditOpenScripted);
                var vp = hud.GetViewport();
                var at = vp.GetVisibleRect().Size / 2;
                Input.WarpMouse(at);
                await frames(5);
                float before = hud.OwnFacingScripted ?? float.NaN;
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = at, GlobalPosition = at });
                await frames(2);
                GD.Print($"live: beautyshop drag press: {hud.CameraEditLine()}");
                for (int i = 1; i <= 8; i++)
                {
                    var p = at + new Vector2(dx * i / 8f, 0);
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = new Vector2(dx / 8f, 0) });
                    await frames(2);
                }
                var end = at + new Vector2(dx, 0);
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = end, GlobalPosition = end });
                await frames(30);
                float after = hud.OwnFacingScripted ?? float.NaN;
                GD.Print($"live: beautyshop drag {dx}: facing {before:0.#} -> {after:0.#} (expected {before + dx / 256f * 180f:0.#} mod 360), {hud.CameraEditLine()}");
                shot($"beautyshop_drag{dx}.png");
                break;
            }
            case "camedit":
                GD.Print($"live: beautyshop camedit: {hud.CameraEditLine()}");
                break;
            default:
                check($"{step}: a known beautyshop step", false);
                break;
        }
        return true;
    }
}
