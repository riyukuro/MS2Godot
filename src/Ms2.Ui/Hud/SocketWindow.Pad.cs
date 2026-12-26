using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>The places of the socket window for the pad's focus.</summary>
public sealed partial class SocketWindow
{
    /// <summary>The close button and the tabs, the sockets, the items, and the button while it is lit.</summary>
    internal void PadPlaces(PadParts into)
    {
        into.Begin();
        into.Add(SocketPart.Close, 0, CloseX, CloseY, CloseWidth, CloseHeight);
        into.Begin();
        for (int i = 0; i < Tabs.Count; i++) into.Add(SocketPart.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight);
        for (int list = 0; list < MostLists; list++)
        {
            if (!ListShown(list)) continue;
            var scroll = scrolls[list];
            into.Begin(scroll.First > 0, scroll.First < scroll.Last);
            for (int i = 0; i < ShownSlots && IndexOf(list, i) < List(list).Count; i++)
            {
                var (x, y) = SlotPlace(list, i);
                into.Add(PartOf(list, SocketPart.Item), IndexOf(list, i), x, y, SlotSize, SlotSize);
            }
        }
        into.Begin();
        for (int i = 0; i < HoleSlots; i++)
            if (CanTakeOut(i) && PlaceOf(new(SocketPart.Take, i)) is var (x, y)) into.Add(SocketPart.Take, i, x, y, TakeWidth, TakeHeight);
        into.Begin();
        if (ButtonShown) into.Add(SocketPart.Submit, 0, ButtonX, ButtonY, ButtonWidth, ButtonHeight);
    }

    /// <summary>A part looks as under the mouse.</summary>
    internal void Light(SocketHit on, double x, double y)
    {
        (mouseX, mouseY) = (x, y);
        SetHover(on);
    }

    /// <summary>The list of the part scrolls; the pad's rows count within the area the focus is in.</summary>
    internal bool ScrollBy(SocketPart part, int rows) =>
        ListOf(part) is >= 0 and var list && scrolls[list].MoveTo(scrolls[list].First + rows);

    internal bool StepTab(int by)
    {
        if (Tabs.Count < 2) return false;
        int at = 0;
        for (int i = 0; i < Tabs.Count; i++) if (Tabs[i] == Tab) at = i;
        ChooseTab(Tabs[((at + by) % Tabs.Count + Tabs.Count) % Tabs.Count]);
        return true;
    }
}
