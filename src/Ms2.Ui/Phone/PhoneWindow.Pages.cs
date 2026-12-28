using System.Globalization;

namespace Ms2.Ui.Phone;

public abstract partial class PhoneWindow
{
    /// <summary>The movie that plays on the page and where, null for none.</summary>
    public virtual (PhoneArea Area, PhoneRect Box, string Movie)? Film => null;

    /// <summary>The arrows of <see cref="BuildTurn"/>: a window with pages names them among its pictures.</summary>
    protected const string PageBack = "uimaillistdialog#export_btn_page_prev:alpha", PageOn = "uimaillistdialog#export_btn_page_next:alpha";
    int TurnButton => Math.Max(M.S(150), M.Tap);
    /// <summary>What the pages take of a row of buttons.</summary>
    protected int TurnWidth => 2 * TurnButton + M.S(110);

    /// <summary>A page back, the number of the page and a page on, at the right end of a row.</summary>
    protected void BuildTurn(PhoneArea a, PhoneRect foot, int number, bool back, bool on, Action<bool> turn, string firstPage, string lastPage)
    {
        int g = M.Gap, page = TurnButton, x = foot.Right - TurnWidth;
        string shown = number.ToString(CultureInfo.InvariantCulture);
        void Turn(string name, int at, bool forth, string why, string icon)
        {
            var p = Kit.Button(name, new PhoneRect(at, foot.Y, page, foot.H), null, () => turn(forth), why: why, icon: icon, iconHeight: M.S(48), row: "foot");
            p.Key = shown;
            a.Parts.Add(p);
        }
        Turn("page back", x, false, back ? null : firstPage, PageBack);
        var field = new PhonePart { Name = "page", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = new PhoneRect(x + page + g, foot.Y, foot.Right - x - 2 * (page + g), foot.H), Row = "foot" };
        field.Texts.Add(new PhoneText(shown, M.Big, PhoneKit.White, field.Box.X + field.Box.W / 2, foot.Y + foot.H / 2, PhoneAlign.Middle));
        a.Parts.Add(field);
        Turn("page on", foot.Right - page, true, on ? null : lastPage, PageOn);
    }

    /// <summary>A list of rows that are all as high: at least <paramref name="least"/>, and so much more that whole ones fill the view and
    /// none is cut while the list rests. The height they have.</summary>
    protected int Rows(PhoneList l, PhoneRect view, int least, int count)
    {
        l.Clear();
        l.Rim = M.Rim;
        int g = M.Gap, fit = Math.Max(1, (view.H + g) / (least + g)), high = count > fit ? (view.H + g) / fit - g : least;
        l.Row = high + g;
        l.View = count > fit ? new PhoneRect(view.X, view.Y, view.W, fit * l.Row - g) : view;
        l.Content = Math.Max(0, count * l.Row - g);
        return high;
    }

    /// <summary>The bar beside a list that does not fit its view.</summary>
    protected void Barred(PhoneArea a)
    {
        var l = a.List;
        l.Bar = l.Content > l.View.H ? new PhoneRect(a.Box.Right - M.S(11), l.View.Y, M.S(6), l.View.H) : default;
        l.Sized();
    }
}
