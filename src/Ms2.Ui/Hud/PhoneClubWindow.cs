using Ms2.Avm2.Flash;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The clubs laid out for fingers: the clubs with what the player can do in the chosen one left, under the thumb, its members right; a tap on
/// a member opens the menu the right button opens with a mouse. What it shows and what a tap does is <see cref="ClubView"/>'s.
/// </summary>
public sealed class PhoneClubWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double ClubsWidth = 860, ClubHigh = 150, PersonHigh = 150;
    const uint AwayInk = 0x9aa3ae, Dimmed = 0x808080;
    public const string TitlePicture = "component_v1#export_common_mainmanu@399", Medal = "uiclubdialog#UIClubDialog_Renderer/m_masterIcon";
    public static readonly string[] Pictures = [TitlePicture, Medal];

    readonly PhoneArea clubs, members;
    public ClubView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Clubs => clubs;
    public PhoneArea Members => members;

    /// <summary>A member's menu was asked for at a place on the screen.</summary>
    public Action<int, double, double> MenuAsked = static (_, _, _) => { };

    public PhoneClubWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(ClubsWidth);
        clubs = AddArea("clubs", Inside.X, left);
        members = AddArea("members", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T(ClubView.Title), TitlePicture); MarkAll(); }

    long shown;
    void Changes()
    {
        Mark(clubs);
        Mark(members);
        if (View.Club?.Id is not { } id || id == shown) return;
        shown = id;
        members.List.Scroll.Jump(0);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == clubs) BuildClubs(); else if (area == members) BuildMembers();
    }

    void BuildClubs()
    {
        var content = ContentOf(clubs);
        int g = M.Gap, y = content.Y, high = Math.Max(M.S(ClubHigh), M.Tap), buff = M.S(96);
        for (int i = 0; i < View.Clubs.Count; i++)
        {
            int n = i;
            var c = View.Clubs[i];
            bool on = i == View.Chosen;
            var p = Card("club " + c.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), new PhoneRect(content.X, y, content.W, high), on ? null : () => View.Pick(n), on ? PhoneLook.CardOn : PhoneLook.Card);
            p.Chosen = on;
            int room = content.W - 4 * g - (c.BuffIcon != null ? buff + g : 0);
            Kit.Put(p, c.Name, M.S(48), PhoneKit.White, p.Box.X + 2 * g, y + high / 2 - M.S(30), room);
            Kit.Put(p, PhoneMarkup.Text(c.Count), M.S(38), Soft, p.Box.X + 2 * g, y + high / 2 + M.S(34), room);
            if (c.BuffIcon != null) p.Icons.Add(new PhoneIcon(c.BuffIcon, new PhoneRect(p.Box.Right - 2 * g - buff, y + (high - buff) / 2, buff, buff)));
            clubs.Parts.Add(p);
            y += high + g;
        }
        if (View.Club is not { } club) return;
        PhoneKit.Cell Of(ClubDeed deed) => new("do " + deed, PhoneMarkup.Text(T(ClubView.LabelOf(deed))), () => View.Do(deed), View.Can(deed) ? null : deed == ClubDeed.Rename && !club.Renames ? "" : T(WaitLabel));
        var foot = FootOf(clubs);
        if (!club.Leads) { Kit.ButtonRow(clubs.Parts, "deeds", foot, [Of(ClubDeed.Leave)], M.S(42), M.S(50)); return; }
        Kit.ButtonRow(clubs.Parts, "deeds", foot, [Of(ClubDeed.Leave), Of(ClubDeed.Invite)], M.S(42), M.S(50));
        Kit.ButtonRow(clubs.Parts, "more deeds", foot with { Y = foot.Y - foot.H - g }, [Of(ClubDeed.Rename), Of(ClubDeed.Buff)], M.S(42), M.S(50));
    }

    void BuildMembers()
    {
        var content = ContentOf(members);
        var view = content with { H = FootTop + M.Foot - content.Y };
        var l = members.List;
        int g = M.Gap;
        if (View.Club == null)
        {
            Rows(l, view, view.H, 0);
            Kit.Paragraph(members.Parts, "none", [new PhoneRun(PhoneMarkup.Text(T(ClubView.None)), Soft)], M.S(46), view.X + g, view.Y + g, view.W - 2 * g);
            Barred(members);
            return;
        }
        int high = Rows(l, view, Math.Max(M.S(PersonHigh), M.Tap), View.Members.Count), face = high - 2 * M.S(12);
        for (int i = 0; i < View.Members.Count; i++)
        {
            int n = i;
            var m = View.Members[i];
            var p = Card("member " + m.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), new PhoneRect(0, i * l.Row, view.W, high), () => MenuAsked(n, LastTap.X, LastTap.Y));
            int x = M.S(12) + face + 2 * g, middle = p.Box.Y + high / 2, end = view.W - 2 * g;
            if (m.Picture.Length > 0) p.Icons.Add(new PhoneIcon(m.Picture, new PhoneRect(M.S(12), p.Box.Y + M.S(12), face, face), m.Away ? Dimmed : 0xffffff));
            if (m.Leader)
            {
                int tall = M.S(100), wide = (int)Math.Round(tall * Math.Max(0.1, Kit.Font.Shape(Medal)));
                p.Icons.Add(new PhoneIcon(Medal, new PhoneRect(x, middle - tall / 2, wide, tall)));
                x += wide + g;
            }
            uint name = m.Away ? AwayInk : PhoneKit.White, soft = m.Away ? AwayInk : Soft;
            string place = PhoneMarkup.Text(m.Place);
            double half = (end - x) / 2, need = Math.Min(Kit.Width(place, M.S(38)), half);
            Kit.Put(p, place, M.S(38), soft, end, middle, half, align: PhoneAlign.Right);
            int room = (int)(end - x - need) - 2 * g;
            Kit.Put(p, m.Name, M.S(48), name, x, middle - M.S(30), room);
            Kit.Put(p, PhoneMarkup.Text(m.Info), M.S(38), soft, x, middle + M.S(34), room);
            l.Parts.Add(p);
        }
        Barred(members);
    }
}

/// <summary>The page on the stage of the dialogs: a member's menu opens where the finger was.</summary>
public sealed class PhoneClubHost : PhoneProgressHost
{
    (double X, double Y, double Scale) stage = (0, 0, 1);

    public PhoneClubHost(ClubDialogController c, PhoneClubWindow page) : base(c, page, () => { if (c.Native == page.View) c.Native = null; })
    {
        page.MenuAsked = (row, x, y) => page.View.Menu(row, (x - stage.X) / stage.Scale, (y - stage.Y) / stage.Scale);
        c.Native = page.View;
    }

    protected override void Placed(double x, double y, double scale) => stage = (x, y, scale);
}
