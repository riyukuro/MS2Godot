using System.Globalization;
using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>One look a salon offers.</summary>
/// <param name="Index">Its place in the shop's list, -1 for the worn look the shop does not sell.</param>
/// <param name="Worn">The one the character came with.</param>
/// <param name="Locked">It asks for a level or a trophy the character has not.</param>
public sealed record BeautyLook(int Id, string Name, string Icon, bool Editable, bool SkinGround, int SaleTag, int Index, bool Worn, bool Locked);

/// <summary>What the salon's service costs, as the window says it.</summary>
/// <param name="Was">The price before the sale, null without one.</param>
/// <param name="Sale">The sale's sign shows.</param>
public readonly record struct BeautyFee(string Price, string Was, bool Sale);

/// <summary>
/// The salon's window (UIBeautyShopDialog), whoever draws it: the looks, the colours, what can be changed at the shown look, the cost, and
/// the choice between the old hair and the new one after the random hair. It reports as the movie does; the controller decides.
/// </summary>
public sealed class BeautyView : WindowView
{
    public const string SaveCall = "OnClickSave", ResetCall = "OnClickReset", CloseCall = "OnClickClose", ItemCall = "OnChangeItem",
        CapCall = "OnCheckPreviewWithCap", LookCall = "onChangeSelectedIndexItem", TakeCall = "onClickRandomSelect";
    const string Words = "$s_common_custom_";
    /// <summary>A second press on the button that takes everything back does nothing for so long.</summary>
    public const double ResetRest = 0.5;

    /// <summary>Something else is shown now.</summary>
    public Action Moved = static () => { };
    /// <summary>Only a slider, a place or the mixed colour changed.</summary>
    public Action Slid = static () => { };
    /// <summary>The window takes presses: no bill is open and no answer is waited for.</summary>
    public Func<bool> Takes = static () => true;

    /// <summary>The page: looks, the random hair, the skin, the colours alone (<see cref="BeautyShopDialogController.PageItems"/> and the others), 0 before it is known.</summary>
    public int Page { get; private set; }
    public int Kind { get; private set; }
    public bool HasLooks => Page is BeautyShopDialogController.PageItems or BeautyShopDialogController.PageSpecial;
    public bool Special => Page == BeautyShopDialogController.PageSpecial;
    public bool IsSkin => Page == BeautyShopDialogController.PageColors;
    /// <summary>The random hair has no colours to choose.</summary>
    public bool HasColors => Page != 0 && !Special;
    /// <summary>The palettes with more colours, which scroll.</summary>
    public bool LongColors { get; private set; }
    /// <summary>The lesson of how the hand changes the part on the character, "" without one.</summary>
    public string Film { get; private set; } = "";
    /// <summary>The words of the lesson: the left button, the right one, the wheel.</summary>
    public string[] FilmLines => Kind == BeautyShopDialogController.KindHair ? hairLines : makeupLines;
    static readonly string[] hairLines = ["$s_cameraedit_desc_hair_leftclick", "$s_cameraedit_desc_hair_rightclick", "$s_cameraedit_desc_hair_wheel"],
        makeupLines = ["$s_cameraedit_desc_makeup_leftclick", "$s_cameraedit_desc_ makeup_rightclick", "$s_cameraedit_desc_makeup_wheel"];
    public string FilmTitle => Kind == BeautyShopDialogController.KindHair ? "$s_cameratedit_title_hair" : "$s_cameratedit_title_makeup";

    public string Title => Kind switch { 3 => "$s_beauty_title_face", 4 => "$s_beauty_title_skin", _ => "$s_beauty_title" };
    public string LooksTitle => Words + (Special ? "random_hair_style" : Kind switch { BeautyShopDialogController.KindMakeup => "makeup_style", 3 => "face_style", _ => "hair_style" });
    public string ColorsTitle => Words + Kind switch { BeautyShopDialogController.KindMakeup => "makeup_color", 3 => "eye_color", 4 => "skin_color", _ => "hair_color" };
    public string SaveWord => Words + (Special ? "modify_random" : "modify");
    public const string ResetWord = Words + "reset", CapWord = "$s_beauty_check_preview_with_cap", BasicWord = Words + "color_basic", OwnWord = Words + "color_detail", NoColors = "$s_beauty_color_impossible_change",
        FindWord = "$s_ms2godot_beauty_find", FightWord = "$s_ms2godot_beauty_fight",
        FeeWord = "$s_beauty_fee", SaleWord = "$s_beauty_pcbang_sale", RandomWord = "$s_beauty_random_comment",
        ChoiceTitle = "$s_beauty_style_select_title_special_hair", ChoiceNotice = "$s_beauty_style_select_notice", ChoiceWord = "$s_beauty_style_select_btn_ok";

    public BeautyFee Fee { get; private set; }
    /// <summary>The looks that are listed: the shop's own, or those of them whose name has the text of <see cref="Find"/>.</summary>
    public IReadOnlyList<BeautyLook> Looks { get; private set; } = [];
    /// <summary>The look that is tried on, as an index of <see cref="Looks"/>; -1 for none, also when the search hides it.</summary>
    public int Chosen { get; private set; } = -1;
    IReadOnlyList<BeautyLook> shop = [];     // the shop's looks
    int tried = -1;                         // the look that is tried on, as an index of shop
    string find = "";
    /// <summary>Whether the list can be searched by name and the face can rest in the fighting pose; set by whoever offers it, never on its own.</summary>
    public Func<bool> Extras = static () => false;
    /// <summary>The face's resting look is told to follow the box of the fighting face.</summary>
    public Action<bool> Fought = static _ => { };
    public const int FindChars = 30;
    public bool CanFind => HasLooks && !Special && Extras();
    public bool CanFight => Extras();
    public bool Fight { get; private set; }
    public string Find => find;
    public readonly ColorField Colors = new();
    bool colored;       // the page showed colours before
    public CreateCustom Custom { get; private set; }
    /// <summary>The box of the hat: whether it can be used, and what it is.</summary>
    public bool CanCap { get; private set; }
    public bool Cap { get; private set; }
    public bool CanSave { get; private set; }
    public bool CanReset { get; private set; }

    /// <summary>The character takes a colour of the palette, or a mixed one for one channel (<see cref="ColorField.Mixed"/>).</summary>
    public Action<FieldColor> TakeColor = static _ => { };
    public Func<uint, int, (uint R, uint G, uint B)?, string> Mix = static (_, _, _) => "";
    /// <summary>The words of the price list, null for none; the tooltip of a look and of a colour.</summary>
    public Func<BeautyBill> Bill = static () => null;
    public Func<int, object> LookTip = static _ => null;
    public Func<int, object> ColorTip = static _ => null;

    public BeautyView()
    {
        Colors.Moved = () => Moved();
        Colors.Slid = () => Slid();
        Colors.Takes = () => Takes();
        Colors.Picked = i => TakeColor(Colors.Colors[i]);
        Colors.Mixed = (color, channel, tone) => Mix(color, channel, tone);
    }

    // ---- filled by the controller

    public void Build(int page, int kind, bool wearsCap, bool sale, bool longColors, string film)
    {
        (Page, Kind, CanCap, Cap, LongColors, Film) = (page, kind, wearsCap, false, longColors, film);
        Fee = Fee with { Sale = sale };
        (Looks, Chosen, Custom, Old, New, colored) = ([], -1, null, null, null, false);
        (shop, tried, find) = ([], -1, "");
        Colors.Refuse(kind switch { BeautyShopDialogController.KindMakeup => "$s_beauty_notice_makeup_select", 3 => "$s_beauty_notice_face_select", _ => "$s_beauty_notice_hair_select" });
    }

    public void SetFee(BeautyFee fee) { if (fee == Fee) return; Fee = fee; Moved(); }
    public void SetSale(bool sale) => SetFee(Fee with { Sale = sale });
    public void SetButtons(bool save, bool reset) { if ((CanSave, CanReset) == (save, reset)) return; (CanSave, CanReset) = (save, reset); Moved(); }

    /// <summary>The looks, of which one is tried on at once; -1 for none.</summary>
    public void SetLooks(IReadOnlyList<BeautyLook> looks, int chosen)
    {
        if (!HasLooks) return;      // the page of the colours alone gets the shop's looks too, and tries none on
        (shop, tried) = (looks, chosen >= 0 && chosen < looks.Count ? chosen : -1);
        Narrow();
        Moved();
        if (tried >= 0) TellLook();
    }

    /// <summary>The list is cut to the looks whose name has <paramref name="text"/> (any case); empty shows all. What is tried on stays.</summary>
    public void SetFind(string text)
    {
        text = (text ?? "").Trim();
        if (text == find) return;
        find = text;
        Narrow();
        Moved();
    }

    /// <summary>What the list says when no look has the searched name; null while there is something to show.</summary>
    public string NoneWord => CanFind && find.Length > 0 && Looks.Count == 0 ? "$s_ms2godot_shop_none_found" : null;

    void Narrow()
    {
        string word = CanFind ? find : "";
        if (word.Length == 0) Looks = shop;
        else
        {
            var kept = new List<BeautyLook>();
            foreach (var look in shop) if (Ms2.Formats.World.ReservedWords.StripTags(look.Name ?? "").Contains(word, StringComparison.CurrentCultureIgnoreCase)) kept.Add(look);
            Looks = kept;
        }
        Chosen = tried < 0 ? -1 : IndexIn(Looks, shop[tried]);
    }

    static int IndexIn(IReadOnlyList<BeautyLook> list, BeautyLook look)
    {
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], look)) return i;
        return -1;
    }

    /// <summary>The salon is left: the face rests as it does otherwise.</summary>
    public void EndFight()
    {
        if (!Fight) return;
        Fight = false;
        Fought(false);
    }

    /// <summary>The face rests in the fighting pose or not; only where it is offered.</summary>
    public void ToggleFight()
    {
        if (!CanFight) return;
        Fight = !Fight;
        Fought(Fight);
        Moved();
    }

    /// <summary>No look is tried on any more, and there is nothing of it to change.</summary>
    public void Unpick() { if (Chosen < 0 && tried < 0) return; (Chosen, tried, Custom) = (-1, -1, null); Moved(); }

    /// <summary>The colours and the changeable parts of the shown look (<see cref="ItemColoringPayload"/>).</summary>
    public void SetCurrent(IDictionary<string, object> look)
    {
        if (look.TryGetValue("skincolor", out var skin)) { SetColors(skin, look, "skinSelectedIndex", mixes: false); return; }
        if (look.TryGetValue("color", out var colors)) SetColors(colors, look, "colorSelectedIndex", mixes: true);
        else Colors.Refuse(NoColors);
        if (look.TryGetValue("option", out var option)) SetOption(option as IDictionary<string, object>, (int)Of(look, "optionflag"));
    }

    static uint Of(IDictionary<string, object> from, string name) => from.TryGetValue(name, out var v) ? Rt.ToUint32(v) : 0;
    static double Real(IDictionary<string, object> from, string name) => from.TryGetValue(name, out var v) ? Rt.ToNumber(v) : 0;

    void SetColors(object rows, IDictionary<string, object> look, string at, bool mixes)
    {
        var list = new List<FieldColor>();
        foreach (var row in rows as IEnumerable<IDictionary<string, object>> ?? [])
            list.Add(new(Of(row, "visibleColor") & 0xffffff, row.ContainsKey("visibleColor2") ? Of(row, "visibleColor2") & 0xffffff : null, Of(row, "realColor"), Of(row, "ch2Color"),
                Of(row, "colorSN"), Of(row, "paletteID"), row.TryGetValue("colorLock", out var locked) && Rt.ToBoolean(locked)));
        int before = Colors.Chosen, chosen = look.TryGetValue(at, out var index) ? Rt.ToInt32(index) : -1;
        Colors.SetColors(list);
        if (mixes) Colors.Show(chosen, Of(look, "color0"), Of(look, "color2"), Of(look, "colorDetailEnable") != 0, Of(look, "color2enable") != 0, Of(look, "colorDetail") != 0);
        else Colors.Choose(chosen);
        // the list reports the colour it comes to stand on, as the movie's does, but not the one it began with
        if (HasColors && colored && Colors.Chosen >= 0 && Colors.Chosen != before) Colors.Picked(Colors.Chosen);
        colored = true;
    }

    void SetOption(IDictionary<string, object> option, int flags)
    {
        var look = tried >= 0 ? shop[tried] : null;
        if (option == null || flags <= 0 || look is not { Editable: true }) { if (Custom != null) { Custom = null; Moved(); } return; }
        var sizes = new List<CreateSize>();
        if (option.TryGetValue("sizedata", out var rows) && rows is List<object> all)
            foreach (var row in all.OfType<IDictionary<string, object>>())
                sizes.Add(new((int)Of(row, "id"), Real(row, "cur"), Real(row, "min"), Real(row, "max"), CreateCustom.WordOf((flags & 2) != 0, all.Count, (int)Of(row, "id"), Words)));
        var places = new List<string>();
        int picked = -1;
        if (option.TryGetValue("posdata", out rows) && rows is List<object> at)
            foreach (var row in at.OfType<IDictionary<string, object>>())
            {
                if (row.ContainsKey("selected")) picked = places.Count;
                places.Add(row["iconpath"] as string ?? "");
            }
        Custom = new CreateCustom
        {
            Name = look.Name, Sizes = sizes, Positions = places, Picked = picked, DegreeWord = Words + "degree", PositionWord = Words + "position",
            Degree = option.TryGetValue("degreedata", out var degree) && degree is IDictionary<string, object> d ? (int)Real(d, "cur") : null,
            Report = (name, args) => Tell(name, args), Slid = () => Slid(), Takes = () => Takes(),
        };
        Moved();
    }

    /// <summary>The hat's box follows the hat that is worn now.</summary>
    public void EnableCap(bool can) { if (CanCap == can) return; CanCap = can; Moved(); }
    /// <summary>Sets the box; gives what it is then.</summary>
    public bool ForceCap(bool on)
    {
        if (!CanCap || Cap == on) return CanCap && Cap;
        Cap = on;
        Moved();
        return on;
    }

    // ---- what a press does

    void TellLook() => Tell(ItemCall, shop[tried].Id.ToString(CultureInfo.InvariantCulture), shop[tried].Index);

    /// <summary>Tries a look on; the one that is tried on already stays.</summary>
    public void Pick(int look)
    {
        if (look < 0 || look >= Looks.Count || look == Chosen || Choosing || !Takes()) return;
        Chosen = look;
        tried = IndexIn(shop, Looks[look]);
        Moved();
        TellLook();
    }

    public void ToggleCap()
    {
        if (!CanCap || Choosing || !Takes()) return;
        Cap = !Cap;
        Moved();
        Tell(CapCall, Cap);
    }

    public void Save() { if (CanSave && !Choosing && Takes()) Tell(SaveCall); }

    double rest;
    public bool Rests => rest > 0;
    public void Reset()
    {
        if (!CanReset || Choosing || rest > 0 || !Takes()) return;
        rest = ResetRest;
        Moved();
        Tell(ResetCall);
    }
    public void Run(double dt) => rest = Math.Max(0, rest - dt);

    public void Close() { if (!Choosing) Tell(CloseCall); }

    // ---- the old hair or the new one

    public BeautyLook Old { get; private set; }
    public BeautyLook New { get; private set; }
    public bool Choosing => New != null;
    /// <summary>The new hair is the one to be kept: what the character shows now.</summary>
    public bool TakesNew { get; private set; }

    public void OpenChoice(BeautyLook old, BeautyLook now)
    {
        (Old, New, TakesNew) = (old, now, true);
        Moved();
    }

    public void LookAt(bool now)
    {
        if (!Choosing || TakesNew == now || !Takes()) return;
        TakesNew = now;
        Moved();
        Tell(LookCall, now ? 1 : 0);
    }

    public void TakeChoice()
    {
        if (!Choosing || !Takes()) return;
        int taken = TakesNew ? 1 : 0;
        (Old, New) = (null, null);
        Moved();
        Tell(TakeCall, taken);
    }

    // ---- the stage it stands on

    public (double Width, double Height) Stage { get; private set; } = (BeautyWindow.StageWidth, BeautyWindow.StageHeight);
    /// <summary>How many of the screen's pixels one unit of the window takes.</summary>
    public Func<double> Pixels = static () => 1;
    /// <summary>The panels stand on whole units: where these are whole pixels, a half one would only blur their lines.</summary>
    public bool Whole { get; private set; } = true;
    public void SetStage(double width, double height, bool whole)
    {
        if (Stage == (width, height) && Whole == whole) return;
        (Stage, Whole) = ((width, height), whole);
        Moved();
    }
}
