#if MS2_TESTHOOKS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's steps on the house's page of a phone, each with a finger on the screen: homephone:tools taps every tool of the page
/// once, logs and shoots what it opened, and closes it with the phone's back key (the tools that move the field are answered and
/// taken back); homephone:house:&lt;button&gt;+&lt;button&gt; does so with these of the
/// page's house tab; homephone:edit:&lt;message&gt; opens the owner's edit window from the page and gives it the message; homephone:read:&lt;message&gt;
/// checks that the card says it and opens the page. homephone:furnish builds with the list for fingers: a search, the cheapest piece for
/// mesos bought and placed once with a double tap, turned, taken up again, the list closed and opened, and the building ended.
/// </summary>
public partial class LiveSession
{
    async Task PhoneHouseStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        PhoneHouseWindow House() => hud.PhoneHouseScripted;
        async Task Tap(PhoneArea area, string name)
        {
            House().Settle();
            if (area.Find(name) is not { } p) { check($"{step}: {name} is there", false); return; }
            bool swipes = !area.Parts.Contains(p);
            if (swipes) { area.List.Show(p); House().Mark(area); House().Settle(); p = area.Find(name); }
            var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
            var at = GetWindow().GetFinalTransform() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f);
            GD.Print($"live: phone house: tap {name} at {at}, screen {GetWindow().GetFinalTransform()}");
            Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = true });
            await frames(4);
            Input.ParseInputEvent(new InputEventScreenTouch { Position = at, Pressed = false });
            await frames(30);
        }
        async Task<bool> Page(PhoneHouseWindow.Tab tab)
        {
            await until(() => House() is { } h && (h.Open || !h.Card.Hidden || !h.BuildRow.Hidden), 60 * 20);
            await Talked();
            if (House() is not { } house) return false;
            if (!house.Open) await Tap(house.Card.Hidden ? house.BuildRow : house.Card, house.Card.Hidden ? "house" : "card");
            if (House() is { } now) now.Choose(tab);
            await frames(20);
            return House() is { Open: true };
        }
        int Pictures() => DirAccess.Open("user://screenshot")?.GetFiles().Length ?? 0;
        // the realtor speaks at the entry of a house: the talk is over the screen until the back key closes it
        async Task Talked()
        {
            for (int i = 0; i < 6 && (player?.GetTree().GetFirstNodeInGroup(World.FieldContents.Group) as World.FieldContents)?.Talk?.Open == true; i++)
            {
                GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest);
                await frames(60);
            }
        }
        string State() => $"plot mode {CubeMap?.PlotMode}, building {CubeCraft.InCubeMode}, box '{hud.ShownBoxScripted()?.Msg}'";

        var a = step.Split(':', 3);
        if (a[1] == "lab") { await PhoneFurnishStep(step, hud, House, frames, until, shot, check); return; }
        await until(() => House() is { Card.Hidden: false }, 60 * 20);
        await Talked();
        check($"{step}: the card shows", House() is { Card.Hidden: false });
        if (House() == null) return;
        shot($"phone_{a[1]}_card.png");
        switch (a[1])
        {
            case "tools":
            {
                if (!await Page(PhoneHouseWindow.Tab.Tools)) { check($"{step}: the page opens", false); return; }
                shot("phone_tools.png");
                // the moves of the field come last
                string[] moves = ["m_designMode", "m_blueprintMode"];
                var tools = House().Page.Parts.Concat(House().Page.List?.Parts ?? []).Where(p => p.Tap != null && p.Name?.StartsWith("m_") == true)
                    .Select(p => p.Name).Distinct().OrderBy(n => moves.Contains(n)).ToArray();
                GD.Print($"live: phone house: tools {string.Join(" ", tools)}");
                foreach (var tool in tools)
                {
                    if (!await Page(PhoneHouseWindow.Tab.Tools)) { check($"{step}: {tool}: the page opens", false); continue; }
                    var windows = hud.ShownWindowsScripted();
                    string before = State();
                    int pictures = Pictures();
                    var sent = new List<IOutPacket>();
                    void Note(IOutPacket p) { if (p is not UserSyncOut) sent.Add(p); }
                    int fields = 0;
                    void Entered(int map, long ms) => fields++;
                    SendTap += Note; FieldEntered += Entered;
                    await Tap(House().Page, tool);
                    await frames(90);
                    var opened = hud.ShownWindowsScripted();
                    opened.ExceptWith(windows);
                    string after = State();
                    shot($"phone_{tool}.png");
                    bool move = moves.Contains(tool);
                    if (move)
                    {
                        if (hud.ShownBoxScripted() != null) hud.MessageBoxClickScripted(0, null);
                        await until(() => fields > 0 || CubeMap?.PlotMode is 1 or 3, 60 * 60);
                        await frames(240);
                        shot($"phone_{tool}_in.png");
                        after = State();
                    }
                    GD.Print($"live: phone house: {tool}: opened [{string.Join(" ", opened)}], sent [{string.Join(" | ", sent)}], fields {fields}; {before} -> {after}");
                    check($"{step}: {tool} did something", opened.Count > 0 || sent.Count > 0 || fields > 0 || after != before
                        || tool == "m_screenshot" && Pictures() > pictures);
                    if (move)
                    {
                        fields = 0;
                        if (await Page(PhoneHouseWindow.Tab.Tools)) await Tap(House().Page, tool);
                        if (hud.ShownBoxScripted() != null) hud.MessageBoxClickScripted(0, null);
                        await until(() => CubeMap?.PlotMode == 0 && fields > 0, 60 * 60);
                        await frames(240);
                    }
                    else if (tool is "m_freeCamera" or "m_craftMode")
                    {
                        if (await Page(PhoneHouseWindow.Tab.Tools)) await Tap(House().Page, tool);
                        await frames(60);
                    }
                    for (int i = 0; i < 4 && (hud.ShownBoxScripted() != null || hud.ShownWindowsScripted().Overlaps(opened)); i++)
                    {
                        GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest);
                        await frames(40);
                    }
                    SendTap -= Note; FieldEntered -= Entered;
                    var left = hud.ShownWindowsScripted();
                    left.IntersectWith(opened);
                    check($"{step}: {tool} is closed or off again ({string.Join(" ", left)}; {State()})", left.Count == 0 && State() == before);
                }
                House()?.OpenPage(false);
                return;
            }
            case "house":
                foreach (var name in a[2].Split('+'))
                {
                    if (!await Page(PhoneHouseWindow.Tab.House)) { check($"{step}: {name}: the page opens", false); continue; }
                    if (name == a[2].Split('+')[0]) shot("phone_house_page.png");
                    var windows = hud.ShownWindowsScripted();
                    var sent = new List<IOutPacket>();
                    void Note(IOutPacket p) { if (p is not UserSyncOut) sent.Add(p); }
                    SendTap += Note;
                    await Tap(House().Page, name);
                    await frames(90);
                    SendTap -= Note;
                    var opened = hud.ShownWindowsScripted();
                    opened.ExceptWith(windows);
                    shot($"phone_house_{name}.png");
                    GD.Print($"live: phone house: {name}: opened [{string.Join(" ", opened)}], sent [{string.Join(" | ", sent)}], {State()}");
                    check($"{step}: {name} did something, and sent it once", (opened.Count > 0 || sent.Count > 0 || hud.ShownBoxScripted() != null) && sent.GroupBy(p => p.ToString()).All(g => g.Count() == 1));
                    for (int i = 0; i < 4 && (hud.ShownBoxScripted() != null || hud.ShownWindowsScripted().Overlaps(opened)); i++)
                    {
                        // the safe asks before it closes: a back key answers no
                        if (name == "bank" && hud.ShownBoxScripted() != null) hud.MessageBoxClickScripted(0, null);
                        else GetTree().Root.PropagateNotification((int)NotificationWMGoBackRequest);
                        await frames(40);
                    }
                }
                House()?.OpenPage(false);
                return;
            case "edit":
                if (!await Page(PhoneHouseWindow.Tab.House)) { check($"{step}: the page opens", false); return; }
                shot("phone_house.png");
                await Tap(House().Page, "edit");
                await until(() => hud.HomeInfoEditIsOpen, 60 * 5);
                await frames(30);
                shot("phone_edit.png");
                check($"{step}: confirmed", hud.HomeInfoEditConfirmScripted(CubeMap?.Name ?? "", a[2]));
                await until(() => CubeMap?.Message == a[2], 60 * 8);
                House()?.OpenPage(false);
                await frames(60);
                break;
            case "read":
                break;
            case "furnish":
                await PhoneFurnishStep(step, hud, House, frames, until, shot, check);
                return;
        }
        GD.Print($"live: phone house: owner {CubeMap?.Owner}, own account {OwnAccountId}, message '{CubeMap?.Message}', card '{House()?.CardWords}'");
        shot($"phone_{a[1]}_words.png");
        check($"{step}: the card says the owner's message", House()?.CardWords == a[2]);
        if (a[1] != "read") return;
        check($"{step}: the page opens", await Page(PhoneHouseWindow.Tab.House));
        shot("phone_read_page.png");
        House()?.OpenPage(false);
    }
}
#endif
