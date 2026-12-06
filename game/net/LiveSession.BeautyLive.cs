using System;
using System.Threading.Tasks;
using Godot;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's beauty shop steps (MS2_LIVE_COMBAT_STEP), after a talk that opened the shop:
/// beautyshop:look waits for the shop and logs its page and items; beautyshop:pick:&lt;index&gt; raises the movie's onchangeitem for that
/// listed item; beautyshop:save raises onclicksave and logs whether the bill opened; beautyshop:billcancel answers the open bill with a result other than 0 (no purchase); beautyshop:close raises onclickclose and answers a leave box yes.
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
                    Ms2.Ui.Hud.MessageBoxQueue.Clear(0);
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
            default:
                check($"{step}: a known beautyshop step", false);
                break;
        }
        return true;
    }
}
