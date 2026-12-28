namespace Ms2.Ui.Hud;

/// <summary>The messages a chat tab can show, in the order of the original's list; one that ends in "All" is its group's.</summary>
public enum ChatSwitch
{
    TalkAll, SuperWorld, World, Channel, Social, Party, Guild, Club, PartyInvite, DungeonHelp, Whisper,
    GainAll, Meso, Merat, Experience, Item, Token, Honor,
    NewsAll, User, Community, FriendNews, GuildNews, PartyNews, ClubNews, MentorNews, OtherNews, Trade,
    SystemAll, SystemEvent, SystemNotice,
}

/// <summary>A line of the list: what it is called, the switch of its group, and how far it stands in.</summary>
public readonly record struct ChatSwitchLine(string Label, ChatSwitch All, int Depth);

/// <summary>
/// The settings of a chat tab as their window holds them until they are applied: its name, how the chat looks, and which messages the tab
/// shows. A switch of a group stands for all of them, and is on while one of them is.
/// </summary>
public sealed class ChatTabView : WindowView
{
    /// <summary>How many letters the original's field for the name takes. Those of another alphabet than the Latin one count twice there
    /// (<see cref="Fits"/>).</summary>
    public const int NameChars = 6;
    public const int Count = (int)ChatSwitch.SystemNotice + 1, MostAlpha = 100;
    const string Key = "$s_talkpanelsetting_";
    public const string TitleLabel = Key + "title", NameLabel = Key + "tab", LookLabel = Key + "default", AlphaLabel = Key + "transparent", FontLabel = Key + "fontsize", DamageLabel = Key + "damage",
        ShowLabel = Key + "show", HideLabel = Key + "hide", EntireLabel = Key + "entire", EntireHint = Key + "tooltip_entire", ApplyLabel = Key + "apply", OkLabel = Key + "ok";

    static readonly ChatSwitchLine[] lines =
    [
        All("talk", ChatSwitch.TalkAll), Of("super"), Of("world"), Of("channel"), Of("social"), Of("party"), Of("guild"), Of("club"), Of("partyInvite"), Of("dungeonHelp"), Of("whisper"),
        All("require", ChatSwitch.GainAll), Of("meso"), Of("merat"), Of("exp"), Of("item"), Of("token"), Of("auth"),
        All("notify", ChatSwitch.NewsAll), Of("user"), Of("community"), Of("notice_friend", 2), Of("notice_guild", 2), Of("notice_party", 2), Of("notice_club", 2), Of("notice_mentoring", 2), Of("notice_etc", 2), Of("request"),
        All("system", ChatSwitch.SystemAll), Of("systemevent"), Of("systemnotify"),
    ];
    static ChatSwitch group;
    static ChatSwitchLine All(string label, ChatSwitch all) { group = all; return new(Key + label, all, 0); }
    static ChatSwitchLine Of(string label, int depth = 1) => new(Key + label, group, depth);
    public static ChatSwitchLine LineOf(ChatSwitch s) => lines[(int)s];

    /// <summary>What the window shows is other.</summary>
    public Action Moved = static () => { };

    readonly bool[] on = new bool[Count], hidden = new bool[Count];
    public bool On(ChatSwitch s) => on[(int)s];
    /// <summary>The game has it; one of a feature that is off is not in the list.</summary>
    public bool Has(ChatSwitch s) => !hidden[(int)s];

    /// <summary>The look of the chat is that of every tab.</summary>
    public bool Entire { get; private set; }
    public int Alpha { get; private set; }
    public int FontSize { get; private set; }
    public bool ShowsDamage { get; private set; }
    /// <summary>Something was changed since the settings were shown.</summary>
    public bool CanApply { get; private set; }

    /// <summary>Shows a tab's settings. A switch without a value is not in the list.</summary>
    public void Show(bool entire, int alpha, int fontSize, bool showsDamage, Func<ChatSwitch, bool?> state)
    {
        (Entire, Alpha, FontSize, ShowsDamage, CanApply) = (entire, alpha, fontSize, showsDamage, false);
        for (int i = 0; i < Count; i++)
        {
            var s = state((ChatSwitch)i);
            (on[i], hidden[i]) = (s == true, s == null);
        }
        Moved();
    }

    void Changed() { CanApply = true; Moved(); }

    public void Press(ChatSwitch s)
    {
        bool now = !On(s);
        on[(int)s] = now;
        var all = LineOf(s).All;
        if (s == all) SetGroup(all, 0, now);
        else
        {
            if (s == ChatSwitch.Community) SetGroup(all, 2, now);
            else if (LineOf(s).Depth == 2) on[(int)ChatSwitch.Community] = AnyOf(all, 2);
            on[(int)all] = AnyOf(all, 1);
        }
        Changed();
    }
    void SetGroup(ChatSwitch all, int depth, bool now)
    {
        for (int i = 0; i < Count; i++) if (lines[i].All == all && lines[i].Depth >= depth) on[i] = now;
    }
    bool AnyOf(ChatSwitch all, int depth)
    {
        for (int i = 0; i < Count; i++) if (lines[i].All == all && lines[i].Depth >= depth && on[i] && !hidden[i]) return true;
        return false;
    }

    public void PickEntire() { Entire = !Entire; Changed(); }
    public void PickDamage(bool shows) { if (shows == ShowsDamage) return; ShowsDamage = shows; Changed(); }
    public void PickAlpha(double share) => SetAlpha((int)Math.Round(share * MostAlpha));
    public void SetAlpha(int to) { to = Math.Clamp(to, 0, MostAlpha); if (to == Alpha) return; Alpha = to; Changed(); }
    public const int LeastFont = 12, MostFont = MessengerBrowser.MaxFontSize;
    public void PickFont(double share) => SetFont(LeastFont + (int)Math.Round(share * (MostFont - LeastFont)));
    public void SetFont(int to) { to = Math.Clamp(to, LeastFont, MostFont); if (to == FontSize) return; FontSize = to; Changed(); }
    public string AlphaWord => Alpha.ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
    public string FontWord => FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + "pt";
    public double AlphaShare => (double)Alpha / MostAlpha;
    public double FontShare => (double)(FontSize - LeastFont) / (MostFont - LeastFont);

    // ---- the tab's name

    /// <summary>The line it is written in, once the window has one.</summary>
    public ITextLine Line { get; private set; }
    string name = "";
    public string Name => Line?.Text ?? name;
    public void TakeLine(ITextLine line) { Line = line; line.SetText(name); count = CountOf(name); }
    public void SetName(string text) { name = text; Line?.SetText(text); count = CountOf(text); }
    /// <summary>The name is there to be written over.</summary>
    public Action NameShown = static () => { };
    public void NameTyped()
    {
        if (CountOf(Name) > count) Line?.TakeBack(Fits);
        count = CountOf(Name);
        CanApply = true;
        Moved();
    }
    int count;
    static int CountOf(string text) { int n = 0; foreach (char c in text) n += c < 0x100 ? 1 : 2; return n; }
    /// <summary>The field takes a letter as long as those it has count less than <see cref="NameChars"/>.</summary>
    static bool Fits(string before) => CountOf(before) < NameChars;

    // ---- what the buttons report

    /// <summary>Until the next change there is nothing more to apply, whether the tab took this or not.</summary>
    public void Apply()
    {
        if (!CanApply) return;
        CanApply = false;
        Tell("eventApply");
        Moved();
    }
    public void Ok() => Tell("OnOk");
}
