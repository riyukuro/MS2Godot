#if MS2_TESTHOOKS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's homephone:furnish: the build mode's list on a phone, each step with a finger on the screen. As a guest with the
/// owner's leave: homephone:furnish:guest (no question, the house's budget pays) and homephone:furnish:refused (the budget is too
/// small: nothing is placed or paid). homephone:furnish:blueprint goes to the blueprint designer first, where a piece costs nothing.
/// homephone:lab: a room that is no house (the Design Lab's), with its own buttons: the building begun, a piece placed, turned and
/// taken up, the building ended.
/// </summary>
public partial class LiveSession
{
    async Task PhoneFurnishStep(string step, Ui.HudScene hud, Func<PhoneHouseWindow> house, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        PhoneFurnitureWindow Win() => hud.PhoneFurnitureScripted;
        var palette = () => hud.CubePaletteScripted;
        var sent = new List<IOutPacket>();
        void Note(IOutPacket p) { if (p is not UserSyncOut) sent.Add(p); }
        int Count<T>() => sent.Count(p => p is T);
        void Say(string what) { GD.Print($"live: phone furnish: {what}: sent [{string.Join(" | ", sent)}], mesos {hud.MesosScripted}, box '{hud.ShownBoxScripted()?.Msg}'"); sent.Clear(); }
        async Task Tap(PhoneWindow w, PhoneArea area, string name, int times = 1, int wait = 30)
        {
            w.Settle();
            if (area.Find(name) is not { } p) { check($"{step}: {name} is there", false); return; }
            bool swipes = !area.Parts.Contains(p);
            if (swipes) { area.List.Show(p); w.Mark(area); w.Settle(); p = area.Find(name); }
            var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
            var at = GetWindow().GetFinalTransform() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f);
            for (int i = 0; i < times; i++)
            {
                Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = true });
                await frames(3);
                Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = false });
                await frames(3);
            }
            await frames(wait);
        }
        Task Tool(string key, int times = 1) => Tap(house(), house().BuildRow, "$s_construct_slot_" + key, times);
        async Task Back() { GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest); await frames(30); }

        string how = step.Split(':') is { Length: > 2 } a ? a[2] : "";
        bool helps = how is "guest" or "refused", free = how == "blueprint", lab = step == "homephone:lab";
        long Money() => helps ? CubeMap.BalanceMeso : hud.MesosScripted;
        string shots = lab ? "lab" : how.Length > 0 ? "furnish_" + how : "furnish";
        var picture = shot;
        shot = file => picture(file.Replace("furnish", shots));

        SendTap += Note;
        try
        {
            if (free)
            {
                int fields = 0;
                void Entered(int map, long ms) => fields++;
                FieldEntered += Entered;
                house().OpenPage(true);
                house().Choose(PhoneHouseWindow.Tab.Tools);
                await frames(20);
                await Tap(house(), house().Page, "m_blueprintMode");
                if (hud.ShownBoxScripted() != null) hud.MessageBoxClickScripted(0, null);
                await until(() => fields > 0 && CubeMap?.PlotMode == 3 && house() != null, 60 * 60);
                FieldEntered -= Entered;
                await frames(240);
                Say($"the move, fields {fields}, plot mode {CubeMap?.PlotMode}, the house's window {house() != null}");
                shot("furnish_room.png");
                check($"{step}: the blueprint designer is entered and the phone has the house's page there", CubeMap?.PlotMode == 3 && house() != null);
                if (CubeMap?.PlotMode != 3 || house() == null) return;
                // the real estate agent's offer of a first housing quest lies over the room until it is closed
                if ((GetTree().GetFirstNodeInGroup(FieldContents.Group) as FieldContents)?.Talk is { Open: true } offer)
                {
                    await Back();
                    await until(() => !offer.Open, 60 * 5);
                    check($"{step}: the back key closes the offer over the room", !offer.Open && house() != null);
                    await frames(60);
                }
            }
            if (lab)
            {
                Say($"map {FieldId}, plot mode {CubeMap?.PlotMode}, the house's window {house() != null}");
                shot("furnish_room.png");
                if (house() is not { Card.Hidden: false }) { check($"{step}: the room has the button that begins the building", false); return; }
                await Tap(house(), house().Card, "card");
                await until(() => Win() != null && CubeCraft.Current?.RequestPending == false, 60 * 10);
                await frames(60);
                Say($"building {CubeCraft.InCubeMode}, the strip {Win() is { Strip.Hidden: false }}, the place buttons {house() is { BuildRow.Hidden: false }}");
                shot("furnish_strip.png");
                // a tablet has the original's list, with its first piece in the hand
                if (Win() is { } inLab)
                {
                    await Tap(inLab, inLab.Strip, "list");
                    await until(() => Win() is { Open: true } && !palette().FocusActive, 60 * 5);
                    await frames(40);
                    Say($"the list {Win().Open}, {palette().Holder.Cubes.Count} pieces");
                    shot("furnish_list.png");
                    check($"{step}: the list has pieces", Win().Open && palette().Holder.Cubes.Count > 0);
                    await Tap(Win(), Win().Goods, "piece " + Math.Min(1, palette().Holder.Cubes.Count - 1));
                    await frames(30);
                    if (Win().Open) await Tap(Win(), Win().Details, "use");
                    await frames(60);
                    Say($"the hand {palette().Holder.SelectedItemId}, the list {Win()?.Open}");
                    shot("furnish_hand.png");
                    check($"{step}: the list is closed again", !Win().Open);
                }
                check($"{step}: a piece is in the hand", palette().Holder.SelectedItemId > 0);
                await Tool("place");
                if (hud.ShownBoxScripted() != null) { hud.MessageBoxClickScripted(0, null); await frames(60); }
                await until(() => Count<CubePlaceRequest>() > 0, 60 * 5);
                await frames(60);
                check($"{step}: the place button places it", Count<CubePlaceRequest>() == 1);
                Say("placed");
                shot("furnish_placed.png");
                await Tool("rotate");
                await frames(60);
                check($"{step}: the turn button turns it", Count<CubeRotateRequest>() == 1);
                Say("turned");
                shot("furnish_turned.png");
                await Tool("remove");
                await frames(60);
                check($"{step}: the button to take it up does", Count<CubeRemoveRequest>() == 1);
                Say("taken up");
                shot("furnish_taken.png");
                await Tap(house(), house().BuildRow, "craft");
                await until(() => Win() == null, 60 * 5);
                await frames(60);
                check($"{step}: the row's first button ends the building", Win() == null && !CubeCraft.InCubeMode && house() is { Card.Hidden: false });
                shot("furnish_end.png");
                return;
            }
            house().OpenPage(true);
            house().Choose(PhoneHouseWindow.Tab.Tools);
            await frames(20);
            await Tap(house(), house().Page, "m_craftMode");
            await until(() => Win() != null && CubeCraft.Current?.RequestPending == false, 60 * 10);
            if (Win() == null) { check($"{step}: the building begins with the strip", false); return; }
            await frames(60);
            Say("the building begins");
            check($"{step}: the strip shows, the list is closed", !Win().Open && !Win().Strip.Hidden);
            shot("furnish_strip.png");

            await Tap(Win(), Win().Strip, "list");
            await until(() => Win() is { Open: true } && !palette().FocusActive, 60 * 5);
            await frames(40);
            check($"{step}: a tap opens the list", Win().Open);
            shot("furnish_list.png");
            Say("the list");

            // the cheapest one for mesos of which none is owned
            var cheap = palette().Holder.Cubes.Where(c => c.Buyable && c.PriceCount == 1 && c.SalePrice > 0 && c.OwnedCount == 0 && !c.IsLocked && (how == "refused" || c.SalePrice <= Money()))
                .OrderBy(c => c.SalePrice).FirstOrDefault();
            if (cheap == null) { check($"{step}: a piece can be paid with {Money()} mesos", false); return; }
            var (id, name, price) = (cheap.ItemId, cheap.Name, cheap.SalePrice);
            GD.Print($"live: phone furnish: {id} for {price} mesos is searched");
            await Tap(Win(), Win().Bar, "search");
            check($"{step}: the search field has the keyboard", Win().Searching);
            foreach (char ch in name) { Input.ParseInputEvent(new InputEventKey { Unicode = ch, Pressed = true, Keycode = Key.Unknown }); await frames(1); }
            await until(() => palette().Filter.Text == name && !palette().FocusActive, 60 * 5);
            await frames(40);
            int row = palette().Holder.Cubes.ToList().FindIndex(c => c.ItemId == id);
            check($"{step}: the piece is found", row >= 0);
            shot("furnish_found.png");
            // the first piece found is chosen already: a tap on it goes back to the house with it, as "use" does
            bool already = row == palette().ShownRow;
            await Tap(Win(), Win().Goods, "piece " + row);
            await until(() => palette().Holder.SelectedItemId == id, 60 * 5);
            await frames(30);
            Say("the piece is chosen");
            check($"{step}: it is in the hand", palette().Holder.SelectedItemId == id);
            shot("furnish_chosen.png");
            if (!already) await Tap(Win(), Win().Details, "use");
            check($"{step}: the house is free again", !Win().Open);

            int Placed() => player?.Cubes?.Cells?.CountCubesByItemId(id) ?? 0;
            int had = Placed();
            long mesos = Money(), own = hud.MesosScripted;
            await Tool("place", 2);
            Say("two quick taps on the place button");
            shot("furnish_question.png");
            if (helps || free) check($"{step}: no question", hud.ShownBoxScripted() == null);
            if (how == "refused")
            {
                await frames(60);
                Say($"refused, the budget {mesos} -> {Money()}, own mesos {own} -> {hud.MesosScripted}");
                check($"{step}: nothing is placed ({Placed() - had}) and nothing paid", Placed() == had && Money() == mesos && hud.MesosScripted == own);
                await Back();
                await until(() => Win() == null, 60 * 5);
                check($"{step}: the back key ends the building", Win() == null && !CubeCraft.InCubeMode);
                return;
            }
            if (hud.ShownBoxScripted() != null) { hud.MessageBoxClickScripted(0, null); hud.MessageBoxClickScripted(0, null); }
            await until(() => Placed() > had, 60 * 8);
            await frames(60);
            int asked = Count<CubePlaceRequest>();
            Say("the question is answered");
            long pays = free ? 0 : price;
            check($"{step}: one is placed ({Placed() - had}), asked for once ({asked}), paid once ({mesos - Money()} of {pays})", Placed() == had + 1 && asked <= 1 && mesos - Money() == pays);
            if (helps) check($"{step}: the guest's own mesos stay ({own} -> {hud.MesosScripted})", hud.MesosScripted == own);
            shot("furnish_placed.png");

            await Tool("rotate");
            await frames(60);
            check($"{step}: it is turned", Count<CubeRotateRequest>() == 1);
            Say("turned");
            shot("furnish_turned.png");
            await Tool("remove");
            await until(() => Placed() == had, 60 * 8);
            await frames(30);
            check($"{step}: it is taken up", Placed() == had && Count<CubeRemoveRequest>() == 1);
            Say("taken up");
            shot("furnish_taken.png");

            await Tap(Win(), Win().Strip, "hand");
            check($"{step}: the piece in the hand opens the list again", Win() is { Open: true });
            await frames(30);
            shot("furnish_again.png");
            await Back();
            check($"{step}: the back key closes the list and not the building", Win() is { Open: false } && CubeCraft.InCubeMode);
            await Back();
            await until(() => Win() == null, 60 * 5);
            check($"{step}: the next one ends the building", Win() == null && !CubeCraft.InCubeMode);
            Say("the end");
            shot("furnish_end.png");
        }
        finally { SendTap -= Note; }
    }
}
#endif
