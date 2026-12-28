using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>A picker of dungeon rooms on a phone: the groups or the "recommended" button at the top, a card for each room, OK and Cancel.</summary>
public sealed class PhoneRoomPickWindow : PhonePlainWindow<RoomPickModel>
{
    /// <summary>A room that cannot be entered now: the original's red, light enough for the dark card.</summary>
    const uint Blocked = 0xff8080;
    readonly PhoneArea head, rooms, foot;

    public PhoneRoomPickWindow(PhoneKit kit, RoomPickModel model = null) : base(kit, model)
    {
        head = AddArea("choice", Inside.X, Inside.W, false);
        rooms = AddArea("rooms", Inside.X, Inside.W, true);
        foot = AddArea("foot", Inside.X, Inside.W, false);
        int top = M.Button + 2 * M.Gap, end = M.Foot + 2 * M.Gap;
        var b = head.Box;
        head.Box = new PhoneRect(b.X, b.Y, b.W, top);
        foot.Box = new PhoneRect(b.X, b.Bottom - end, b.W, end);
        rooms.Box = new PhoneRect(b.X, b.Y + top + M.Gap, b.W, b.H - top - end - 2 * M.Gap);
    }

    protected override void Refreshed(PlainDirty what)
    {
        if ((what & PlainDirty.Content) != 0) { SetTitle(T(Model.Title), null); Mark(foot); }
        if ((what & (PlainDirty.Content | PlainDirty.Look)) != 0) Mark(head);
        if ((what & (PlainDirty.Rows | PlainDirty.Look)) != 0) Mark(rooms);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == rooms) BuildRooms(area);
        else if (area == head) BuildHead(area);
        else Kit.ButtonRow(area.Parts, "foot", area.Box.Less(M.Gap),
            [new PhoneKit.Cell("ok", T("$s_common_confirm"), () => Model.OkAsked(), Look: PhoneLook.Yellow), new PhoneKit.Cell("cancel", T("$s_common_cancel"), () => CloseAsked())], M.S(48));
    }

    void BuildHead(PhoneArea area)
    {
        var box = area.Box.Less(M.Gap);
        if (!Model.HasGroups)
        {
            area.Parts.Add(Kit.Button("recommended", box, T("$s_dungeonSearchSelect_radio_recommend"), () => Model.AllAsked(), Model.All ? PhoneLook.CellOn : PhoneLook.Cell, size: M.S(42)));
            return;
        }
        var cells = new PhoneKit.Cell[Model.Groups.Count];
        for (int i = 0; i < cells.Length; i++) { int group = i; cells[i] = new("group " + i, Model.Groups[i], () => Model.GroupAsked(group)); }
        Kit.TabRow(area.Parts, "groups", box, cells, Model.Group, M.S(42));
    }

    void BuildRooms(PhoneArea area)
    {
        var l = area.List;
        int high = Rows(l, area.Box.Less(M.Gap), M.Button, Model.Rows.Count);
        for (int i = 0; i < Model.Rows.Count; i++)
        {
            var r = Model.Rows[i];
            int row = i;
            bool on = Model.IsTicked(i);
            var p = new PhonePart
            {
                Name = "room " + r.Id, Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card,
                Box = new PhoneRect(0, i * l.Row, l.View.W, high), Tap = () => Model.TickAsked(row), Chosen = on,
            };
            int tick = M.S(72), x = p.Box.X + M.Gap + tick + M.Gap;
            p.Icons.Add(new PhoneIcon(on ? SmallWindow.TickOn : SmallWindow.TickOff, new PhoneRect(p.Box.X + M.Gap, p.Box.Y + (high - tick) / 2, tick, tick)));
            Kit.Put(p, r.Text, M.S(42), r.Open ? PhoneKit.White : Blocked, x, p.Box.Y + high / 2, p.Box.Right - 2 * M.Gap - x);
            l.Parts.Add(p);
        }
        Barred(area);
    }
}
