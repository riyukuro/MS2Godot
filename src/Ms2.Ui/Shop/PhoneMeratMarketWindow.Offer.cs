using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

// the page of one offer: the figure with what it tries on, what the offer is, and its buttons
public sealed partial class PhoneMeratMarketWindow
{
    const double PictureMost = 1150;

    readonly PhoneArea figure, offer;
    /// <summary>What the character wears, and the character.</summary>
    public PhoneArea Worn => figure;
    MarketRow chosen;
    bool open;
    /// <summary>The offer whose page is open, null for none; the figure can be open by itself.</summary>
    public MarketRow Chosen => chosen;
    public bool OnFigure => open;
    /// <summary>The address of the figure's picture in a size.</summary>
    public Func<int, int, string> FigureAt = static (_, _) => "";
    /// <summary>Where the figure stands, empty while it is not shown.</summary>
    public PhoneRect Figure { get; private set; }

    /// <summary>Opens the page of an offer; the figure tries it on, as with a click of the mouse.</summary>
    public void Choose(MarketRow r)
    {
        var tab = View.Tab;
        View.PickOffer(r);
        // a press on some offers of the home leads to another shop
        if (View.Tab != tab || !Holds(r)) return;
        (chosen, open) = (r, true);
        offer.List.Scroll.Jump(0);
        LeaveLine();
        Place();
    }

    void OpenFigure()
    {
        (chosen, open) = (null, true);
        LeaveLine();
        Place();
    }

    void CloseOffer()
    {
        (chosen, open) = (null, false);
        View.Grip.Drop();
        Figure = default;
        Place();
    }

    void LeaveLine() { if (View.Line is { Focused: true } line) line.Focus(false); }

    // ---- the figure

    void BuildFigure()
    {
        var f = View.Figure;
        int g = M.Gap;
        var c = ContentOf(figure);
        var l = figure.List;
        l.Clear();
        l.Bar = default;
        l.View = default;
        l.Content = 0;
        var dress = new List<PhoneKit.Cell>
        {
            new("bare", Btn("unequip_all"), View.PickBare, f.CanBare ? null : Btn("unequip_all")),
            new("own clothes", Btn("myequip"), View.PickOwnClothes, f.CanWearOwn ? null : Btn("myequip")),
        };
        if (f.Blueprint.Length > 0) dress.Add(new("house", Btn("modelhouse"), View.PickModelHouseShown));
        else dress.Add(new("buy worn", Btn("buy_equip_all"), View.PickBuyWorn, View.CanBuyWorn ? null : Btn("buy_equip_all"), Look: PhoneLook.Yellow));
        Kit.ButtonRow(figure.Parts, "dress", FootOf(figure), dress, M.Small);
        int bottom = FootTop - g, top = c.Y;
        if (f.Radio)
        {
            var models = new[] { new PhoneKit.Cell("model 0", PhoneMarkup.Text(T(f.Radio1)), () => View.PickModel(0)), new PhoneKit.Cell("model 1", PhoneMarkup.Text(T(f.Radio2)), () => View.PickModel(1)) };
            Kit.TabRow(figure.Parts, "models", new PhoneRect(c.X, top, c.W, M.Button), models, f.Model, M.S(40));
            top += M.Button + g;
        }
        if (f.HasSkins && f.Skins.Count > 0) { bottom = BuildSkins(f, c, bottom); }
        if (f.HasColoring)
        {
            bottom -= M.Button;
            figure.Parts.Add(Check("coloring", new PhoneRect(c.X, bottom, c.W, M.Button), PhoneMarkup.Text(T("$s_meratmarket_check_preview_coloring")), f.Coloring, View.PickColoring));
            bottom -= g;
        }
        if (f.HasMusic) bottom = BuildMusic(f, c, bottom);
        BuildWorn(f, c, top, bottom);
    }

    int BuildSkins(MarketFigure f, PhoneRect c, int bottom)
    {
        int g = M.CellGap, n = f.Skins.Count, most = Math.Max(1, (c.W + g) / (M.Tap + g)), rows = (n + most - 1) / most, columns = (n + rows - 1) / rows, wide = (c.W + g) / columns - g;
        bottom -= rows * (M.Button + g) - g;
        for (int i = 0; i < n; i++)
        {
            int at = i;
            var p = Kit.Button("skin " + Id(i), new PhoneRect(c.X + i % columns * (wide + g), bottom + i / columns * (M.Button + g), wide, M.Button), "", () => View.PickSkin(at), i == f.Skin ? PhoneLook.CellOn : PhoneLook.Grey);
            p.Chosen = i == f.Skin;
            p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, p.Box.Less(M.S(22)), f.Skins[i].Shown & 0xffffff));
            figure.Parts.Add(p);
        }
        return bottom - M.Gap;
    }

    int BuildMusic(MarketFigure f, PhoneRect c, int bottom)
    {
        int g = M.Gap, wide = Math.Max(M.S(170), M.Tap), time = M.S(150);
        bottom -= M.Button;
        figure.Parts.Add(Kit.Button("rewind", new PhoneRect(c.X, bottom, wide, M.Button), "\u25c4\u25c4", View.PickRewind, size: M.S(40)));
        figure.Parts.Add(Kit.Button("play", new PhoneRect(c.X + wide + g, bottom, wide, M.Button), f.Playing ? "\u25a0" : "\u25ba", View.PickPlay, f.Playing ? PhoneLook.CellOn : PhoneLook.Yellow, size: M.S(48)));
        var bar = new PhoneRect(c.X + 2 * (wide + g), bottom, c.W - 2 * (wide + g) - time - g, M.Button);
        var line = bar with { Y = bar.Y + (bar.H - M.S(30)) / 2, H = M.S(30) };
        Gauge(figure.Parts, "music", line, Math.Clamp((double)f.Second / Math.Max(1, f.Seconds), 0, 1), "");
        figure.Parts.Add(new PhonePart { Name = "seek", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = bar, Slide = at => View.SeekMusic((int)Math.Round(at * f.Seconds)) });
        figure.Parts.Add(Kit.Text("time", f.Time, M.S(40), PhoneKit.White, c.Right - g / 2, bottom + M.Button / 2, PhoneAlign.Right, time));
        return bottom - g;
    }

    /// <summary>The figure between its poses and a column of what it tries on: a tap takes one off.</summary>
    void BuildWorn(MarketFigure f, PhoneRect c, int top, int bottom)
    {
        int g = M.Gap, slot = M.Button, pitch = slot + g, high = bottom - top;
        // the poses stand on the other side of the figure, so it is in the middle
        for (int i = 0; i < (f.HasPoses ? MeratMarketWindow.Poses : 0); i++)
        {
            int n = i;
            string icon = Poses + Id(i + 1);
            bool drawn = Kit.Font.Shape(icon) > 0;
            var pose = Kit.Button("pose " + Id(i), new PhoneRect(c.X, top + i * pitch, slot, slot), drawn ? null : Id(i + 1), () => View.PickPose(n), f.Pose == i ? PhoneLook.CellOn : PhoneLook.Grey, icon: drawn ? icon : null, iconHeight: M.S(84), size: M.S(40));
            pose.Chosen = f.Pose == i;
            figure.Parts.Add(pose);
        }
        var l = figure.List;
        var view = new PhoneRect(c.Right - slot, top, slot, Math.Max(1, (high + g) / pitch) * pitch - g);
        (l.View, l.Row, l.Rim) = (view, pitch, M.Rim);
        for (int i = 0; i < f.Worn.Count; i++)
        {
            var w = f.Worn[i];
            var p = Kit.SlotAt("worn " + Id(w.Slot), 0, new PhoneRect(0, i * pitch, slot, slot), () => View.PickTakeOff(w));
            p.Key = w.Oid;
            if (w.Icon.Length > 0) p.Icons.Add(new PhoneIcon(w.Icon, p.Box.Less(M.S(10))));
            l.Parts.Add(p);
        }
        l.Content = Math.Max(0, f.Worn.Count * pitch - g);
        l.Sized();
        if (l.Content > view.H) l.Bar = new PhoneRect(figure.Box.Right - M.S(11), view.Y, M.S(6), view.H);
        // the picture keeps the shape the camera was made for
        int tall = Math.Min(high, (int)((c.W - 2 * pitch) * MeratMarketWindow.TurnHeight / MeratMarketWindow.TurnWidth)), wide = (int)Math.Round(tall * MeratMarketWindow.TurnWidth / MeratMarketWindow.TurnHeight);
        Figure = new PhoneRect(c.X + (c.W - wide) / 2, bottom - tall, wide, tall);
        var part = new PhonePart { Name = "figure", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = Figure, Slide = Turn };
        double less = Math.Min(1, PictureMost / tall);
        part.Icons.Add(new PhoneIcon(f.Blueprint.Length > 0 ? f.Blueprint : FigureAt((int)(wide * less), (int)(tall * less)), Figure));
        figure.Parts.Add(part);
    }

    // a finger turns the figure as the mouse's right button does

    void Turn(double at)
    {
        double x = at * Figure.W;
        if (View.Grip.Held) View.Grip.Move(x, 0); else View.Grip.Take(FigureGrip.Turning, x, 0);
    }

    public override bool Counting => View.Grip.Held || base.Counting;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        if (!Pressing) View.Grip.Drop();
    }

    // ---- what the offer is

    void BuildOffer()
    {
        var r = chosen;
        Sheet.Clear();
        if (r == null) { (Sheet.Nothing, Sheet.Empty) = (true, T("$s_ms2godot_bag_choose")); BuildSheet(offer, Sheet); return; }
        if (View.OwnTip(r) is { } tip)
        {
            if (tip.ContainsKey("itemName")) ItemSheet.Fill(Sheet, tip, "", "");
            else if (tip.TryGetValue("text", out var text)) foreach (var line in PhoneMarkup.Titled(text as string ?? "", PhoneKit.White)) Sheet.Lines.Add(line);
        }
        Sheet.Slot = 0;
        if (Sheet.Name.Length == 0) Sheet.Name = View.Tab == MeratMarketView.Own ? r.Name : PhoneMarkup.Text(r.Name);
        var (note, color) = Note(r);
        if (note.Length > 0) (Sheet.Under, Sheet.UnderColor) = (PhoneMarkup.Text(note), color);
        if (r.Option.Length > 0) (Sheet.Limit, Sheet.LimitColor) = (PhoneMarkup.Text(r.Option), PhoneKit.White);
        if (Sheet.Lines.Count == 0) Sheet.Lines.AddRange(PhoneMarkup.Titled(r.Desc, PhoneKit.OnCell));
        if (View.Tab != MeratMarketView.Own) AddButtons(r);
        BuildSheet(offer, Sheet);
        foreach (var p in offer.Parts)
        {
            if (p.Kind == PhoneKind.Slot && r.Icon.Length > 0) p.Icons.Add(new PhoneIcon(r.Icon, p.Box.Less(M.S(12))));
        }
    }

    static Action Heard(MeratSpot part, Action what) => () => { UiSound.Play(MeratMarketView.SoundOf(part)); what(); };

    void AddButtons(MarketRow r)
    {
        string why = View.CanBuy(r) ? null : PhoneMarkup.Text(Note(r).Text) is { Length: > 0 } s ? s : T("$s_ms2godot_shop_not_now");
        // the price before the sale stands over the button, which has the one that is asked
        if (r.Price.Length > 0) Sheet.Lines.Insert(0, Before(r.Price));
        if (View.MustDraw(r))
            Sheet.Main = new("draw", PhoneMarkup.Text(T(DrawLabel(r))), () => View.PickBuy(r), why, Key: BuyKey(r, false));
        else if (!r.TwoPrices) Sheet.Main = Price("buy", false) with { Look = PhoneLook.Yellow };
        else { Sheet.Row.Add(Price("buy", false)); Sheet.Row.Add(Price("buy 2", true)); }
        if (View.Tab != MeratMarketView.Basket && !r.HasBlueprint && View.HasBasket(r)) Sheet.Small.Add(new("to basket", Head("btn_to_basket"), Heard(MeratSpot.ToBasket, () => View.PickToBasket(r)), Key: r.Oid));
        var more = new List<PhoneKit.Cell>();
        if (r.Extra.Length > 0) more.Add(new("extra", PhoneMarkup.Text(r.Extra), () => View.PickExtra(r)));
        if (r.HasBlueprint) { more.Add(new("estimate", Head("btn_blueprint_calculate"), () => View.PickEstimate(r))); more.Add(new("model house", Head("btn_blueprint_modelhouse"), () => View.PickModelHouse(r))); }
        if (r.HasRecipe) more.Add(new("recipe", Head("btn_recipe"), Heard(MeratSpot.Recipe, () => View.PickRecipe(r))));
        if (r.HasInside) more.Add(new("inside", Head("btn_preview"), Heard(MeratSpot.Inside, () => View.PickInside(r))));
        if (!r.Premium && View.HasDesigners && View.Tab is not (MeratMarketView.Basket or MeratMarketView.Saved)) more.Add(new("save", Head("btn_add_bookmark"), Heard(MeratSpot.Save, () => View.PickSave(r))));
        if (!r.Premium && View.Tab != MeratMarketView.Basket) more.Add(new("report", Head("btn_report"), Heard(MeratSpot.Report, () => View.PickReport(r))));
        if (more.Count == 1) Sheet.Small.Add(more[0] with { Key = r.Oid });
        else if (more.Count > 1) Sheet.Small.Add(new("more", T(More), () => ShowMenu("more", offer, more, M.S(720)), Key: r.Oid));

        PhoneKit.Cell Price(string name, bool second)
        {
            var (coin, text) = PhonePrice.Of(r.Free ? T(MarketRow.Receive) : second ? r.SalePrice2 : r.SalePrice, Kit);
            return new(name, r.Free ? text : Btn("buy") + "  " + text, () => View.PickBuy(r, second), why, coin, PhoneLook.Yellow, Key: BuyKey(r, second));
        }
        static PhoneLine Before(string html) => new(PhoneLineKind.Small, PhoneMarkup.Paragraphs(html, PhoneKit.Quiet) is { Count: > 0 } lines ? lines[0] : []) { Struck = true };
    }

    /// <summary>What a press on a price is for: when it changes under the finger, the press does nothing.</summary>
    static string BuyKey(MarketRow r, bool second) => FormattableString.Invariant($"{MeratMarketWindow.PriceThing(r, second)}");
}
