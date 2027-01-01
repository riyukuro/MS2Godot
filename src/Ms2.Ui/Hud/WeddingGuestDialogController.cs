using System.Globalization;
using Ms2.Avm2;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIWeddingGuestDialog (client/ms2/uiweddingguestdialog.cpp, 0x140fcc9c0-0x140fd8a50; "WeddingGuestDialog", UI id 0x4f94, movie
/// uiweddingguestdialog): the guest picker of the invitation window, in three pages (friends, guild members, strangers). It opens only while
/// the wedding proxy is in state 1 (vfunc_65 @0x140fccb80). The pages are a std::map keyed by their names, so the tab bar lists them in
/// that key order, PageFriend, PageGuild, PageStranger (FUN_140fcdcf0 @0x140fcdcf0). OnLoadComplete (@0x140fccc00) fills the tabs and the
/// counter (s_wedding_guest_counter: the picked count, the invitations still left). vfunc_28 (@0x140fcce80) answers onAddPage (the page
/// finds its list, vfunc_1), onRemovePage, onAdd (the picked guests go to the open invitation window, then this dialog closes) and CanAdd
/// (the manager's CanInvite with one more guest, then CanAddGuest @0x140fcdf30), and offers the rest to the open page (vfunc_4):
/// onSelectCheckbox for each page, onFind for the strangers' (Wedding mode 0x1B with the name). The finder's answer is
/// OnStrangerFound (@0x140fcd5b0).
/// </summary>
public sealed partial class WeddingGuestDialogController : UiController
{
    /// <summary>The talk window's GetLowerCutGlobalY and GetIllustGlobalX (FindTalkCinematic(0x4e40)); -1 without it.</summary>
    public Func<int> LowerCutGlobalY = () => -1, IllustGlobalX = () => -1;

    public const int UiId = 0x4f94;
    const string EntityClass = "scaleform.ms2.controls.dialog.Wedding.WeddingGuestDialog";
    public const string PageFriend = "PageFriend", PageGuild = "PageGuild", PageStranger = "PageStranger";

    public override string Movie => "uiweddingguestdialog";
    public override int LoadLayer => CommonDepth.CinematicDialog;   // m_2c = 0x1b (uiweddingguestdialog.cpp:108): shown during the npc talk, as the invitation that opens it
    protected override bool TweenEnabled => true;   // UIWeddingGuestDialog ctor: SetTweenEnabled(1) (uiweddingguestdialog.cpp:110)
    protected override string EntityMethod => "";
    /// <summary>GetTypeName (@0x140fccb30).</summary>
    public override string TypeName => "WeddingGuestDialog";
    public override bool KeysWhileTextFocused => true;   // FUN_1422dc3b0(1) in the ctor (uiweddingguestdialog.cpp:109)

    /// <summary>Another character's wedding is another list: the picks of the last one go.</summary>
    public WeddingManagerState Manager
    {
        get => manager;
        set
        {
            if (manager == value) return;
            manager = value;
            ClearGuests();
        }
    }
    WeddingManagerState manager = new();
    public BuddyBook Buddies = new();
    public GuildBook Guilds = new();
    /// <summary>The send of the guest finder (Wedding mode 0x1B).</summary>
    public Action<Ms2.Net.Wire.IOutPacket> Send = _ => { };
    /// <summary>WeddingManager::ShowError.</summary>
    public Action<int> ShowError = _ => { };
    /// <summary>ShowSystemNotice of a common string text.</summary>
    public Action<string> Notice = _ => { };
    /// <summary>GetProfileImagePath(character, code, 1).</summary>
    public Func<long, string, string> ProfileImagePath = (_, p) => p ?? "";
    /// <summary>The open invitation window's SetGuests (FUN_140fce870(0x4f8e)); null when none is open.</summary>
    public Action<IReadOnlyList<WeddingGuest>> SetInvitationGuests;

    /// <summary>m_guests: the picked guests by name (a std::map, so in the key order).</summary>
    readonly SortedDictionary<string, WeddingGuest> guests = new(StringComparer.Ordinal);
    /// <summary>The stranger page's found guests (m_strangers).</summary>
    readonly SortedDictionary<string, WeddingGuest> strangers = new(StringComparer.Ordinal);
    string page;

    public IReadOnlyList<WeddingGuest> Guests => guests.Values.ToList();
    /// <summary>The page the tab bar showed last (m_spPage), "" when none.</summary>
    public string CurrentPage => page ?? "";

    public static readonly string[] Pages = { PageFriend, PageGuild, PageStranger };

    /// <summary>vfunc_65 (@0x140fccb80): the dialog opens only while the wedding proxy is in state 1.</summary>
    public static bool CanOpen(WeddingManagerState m) => m.ProxyState == 1;

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        int at = Keeps ? Math.Max(0, Array.IndexOf(Pages, page)) : 0;
        if (Native != null)
        {
            Native.Model = Model;
            Native.Labels = Array.ConvertAll(Pages, PageLabel);
            ShowTab(at);
        }
        else RebuildTabs(at);
        UpdateCounter();
    }

    /// <summary>FUN_140fcdcf0 (@0x140fcdcf0): one tab row (page, label) for each page, the first selected (the open one when the window only changes its form).</summary>
    void RebuildTabs(int at)
    {
        if (Host?.Entity == null || Host.Child("m_tab") is not { } bar) return;
        var dp = Host.Get(bar, "dataProvider");
        if (!Rt.IsNullish(dp))
        {
            Host.Invoke(dp, "cleanUp");
            foreach (string p in Pages)
                Host.Invoke(dp, "push", Host.Obj(("page", p), ("label", PageLabel(p))));
        }
        Host.Set(bar, "selectedIndex", at);
        Host.Invoke(bar, "invalidate");
        Host.Invoke(bar, "validateNow");
    }

    /// <summary>vfunc_7 of each page: s_wedding_guest_tab_friend / _guild / _stranger.</summary>
    string PageLabel(string p) => Str(p switch
    {
        PageFriend => "s_wedding_guest_tab_friend",
        PageGuild => "s_wedding_guest_tab_guild",
        _ => "s_wedding_guest_tab_stranger",
    });

    /// <summary>FUN_140fce0a0 (@0x140fce0a0): the invitation maximum less those already invited.</summary>
    public int Remaining => Manager.InvitationMaxCount() - Manager.GetInvitedCount();

    /// <summary>The counter text of OnLoadComplete / AddGuest / RemoveGuest.</summary>
    public string CounterText => Fmt("s_wedding_guest_counter", guests.Count, Remaining);

    void UpdateCounter()
    {
        if (Host?.Entity == null) return;
        if (Native != null) Native.Count(CounterText);
        else if (Host.Child("m_counter") is { } t) Host.Set(t, "text", CounterText);
    }

    public override bool OnCallback(string name, object[] args)
    {
        switch (name.ToLowerInvariant())
        {
            case "onaddpage":
                if (args is { Length: > 0 }) AddPage(Arg(args, 0));
                return true;
            case "onremovepage":
                if (args is { Length: > 0 } && !Keeps) page = null;     // the movie that goes for our own window leaves the page chosen
                return true;
            case "onadd":
                Add();
                return true;
            case "canadd":
                if (args is { Length: > 0 }) Host.ReturnValue = CanAdd(Arg(args, 0), Arg(args, 1), Arg(args, 2));
                return true;
        }
        if (page == null) return false;
        return page switch
        {
            PageStranger => StrangerCallback(name, args),
            _ => SelectCallback(name, args),
        };
    }

    static string Arg(object[] a, int i) => a.Length > i ? Convert.ToString(a[i], CultureInfo.InvariantCulture) ?? "" : "";
    static bool BoolArg(object[] a, int i) => a.Length > i && a[i] is bool b ? b : a.Length > i && Rt.ToBoolean(a[i]);

    /// <summary>onAddPage: the page is found by its key and fills its list (vfunc_1).</summary>
    public void AddPage(string key)
    {
        if (!Pages.Contains(key)) return;
        page = key;
        FillPage();
    }

    /// <summary>The page clip (m_currentPage), null before the tab bar opens a page.</summary>
    object PageClip()
    {
        if (Host?.Entity == null) return null;
        var clip = Host.Get(Host.Entity, "m_currentPage");
        return Rt.IsNullish(clip) ? null : clip;
    }

    object PageList(object clip) => clip == null ? null : Host.Child("m_list", clip);

    /// <summary>Streamer mode switched: the page's guests again, the same row selected.</summary>
    public override void OnStreamerModeChanged()
    {
        if (IsClosed || Host?.Entity == null) return;
        if (Native != null) { FillPage(false); return; }
        var list = PageList(PageClip());
        var row = list == null ? null : Host.Get(list, "selectedIndex");
        FillPage();
        if (list != null) Host.Set(list, "selectedIndex", row);
    }

    /// <summary>The pages' vfunc_1: the list of their guests, the first row selected.</summary>
    void FillPage(bool fresh = true)
    {
        if (page == null) return;
        if (Native != null) { Native.Fill(Array.IndexOf(Pages, page), RowsOf(page), fresh); return; }
        var list = PageList(PageClip());
        if (list == null) return;
        var dp = Host.Get(list, "dataProvider");
        if (Rt.IsNullish(dp)) return;
        Host.Invoke(dp, "cleanUp");
        foreach (var r in RowsOf(page)) Host.Invoke(dp, "push", Row(r));
        Host.Set(list, "selectedIndex", 0);
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
    }

    List<WeddingGuestRow> RowsOf(string page) => page switch
    {
        PageFriend => Buddies.Buddies.Where(b => b.IsFriend).Select(b => new WeddingGuestRow(new WeddingGuest(1, b.AccountId, b.CharacterId, b.Name),
            ShownName(b.Name), ExtraText(b.Level, b.Job), ProfileImagePath(b.CharacterId, b.ProfilePath))).ToList(),
        PageGuild => Guilds.Members.Select(m => new WeddingGuestRow(new WeddingGuest(0, m.FirstId, m.CharId, m.Name),
            ShownName(m.Name), ExtraText(m.Level, m.JobCode), ProfileImagePath(m.CharId, m.Code))).ToList(),
        _ => strangers.Values.Select(Found).ToList(),
    };

    WeddingGuestRow Found(WeddingGuest g) => new(g, ShownName(g.Name), null, null);

    string ExtraText(int level, int job) => Fmt("s_wedding_guest_user", level, Model.Tables?.JobName(job) ?? "");

    AsObject Row(WeddingGuestRow r)
    {
        var members = new List<(string, object)>
        {
            ("name", r.Shown),
            ("accSN", r.Guest.AccountId.ToString(CultureInfo.InvariantCulture)),
            ("charSN", r.Guest.CharacterId.ToString(CultureInfo.InvariantCulture)),
            ("selected", IsGuestSelected(r.Guest.Name)),
        };
        if (r.Extra != null) members.Add(("extra", r.Extra));
        if (r.Picture != null) members.Add(("profile", r.Picture));
        return Host.Obj(members.ToArray());
    }

    /// <summary>The friend and guild pages' onSelectCheckbox (selected, name): the buddy or member is found by name, then picked or dropped.</summary>
    bool SelectCallback(string name, object[] args)
    {
        if (!name.Equals("onSelectCheckbox", StringComparison.OrdinalIgnoreCase) || args is not { Length: > 0 }) return false;
        bool selected = BoolArg(args, 0);
        string who = RealName(Arg(args, 1));
        if (page == PageFriend)
        {
            var b = Buddies.FindByName(who);
            if (b == null) return true;
            if (selected) AddGuest(new WeddingGuest(1, b.AccountId, b.CharacterId, who)); else RemoveGuest(who);
        }
        else
        {
            var m = Guilds.Members.FirstOrDefault(x => x.Name == who);
            if (m == null) return true;
            if (selected) AddGuest(new WeddingGuest(0, m.FirstId, m.CharId, who)); else RemoveGuest(who);
        }
        return true;
    }

    /// <summary>The stranger page's onFind (Wedding mode 0x1B with the name; no answer of its own) and onSelectCheckbox.</summary>
    bool StrangerCallback(string name, object[] args)
    {
        if (name.Equals("onFind", StringComparison.OrdinalIgnoreCase))
        {
            if (args is { Length: > 0 }) Find(Arg(args, 0));
            return true;
        }
        if (name.Equals("onSelectCheckbox", StringComparison.OrdinalIgnoreCase) && args is { Length: > 0 })
        {
            bool selected = BoolArg(args, 0);
            string who = RealName(Arg(args, 1));
            if (strangers.TryGetValue(who, out var g))
            {
                if (selected) AddGuest(g); else RemoveGuest(who);
            }
            return true;
        }
        return true;
    }

    /// <summary>OnStrangerFound (@0x140fcd5b0): the finder's answer. A zero character id is the notice s_wedding_result_err_not_find_character;
    /// otherwise the open stranger page adds the row (AddStranger @0x140fd88e0), once for each name.</summary>
    public void OnStrangerFound(long accountId, long characterId, string name)
    {
        bool waited = asked.End(FindKey);
        if (IsClosed) return;
        if (waited) Native?.Moved();
        if (characterId == 0)
        {
            Notice(Str("s_wedding_result_err_not_find_character"));
            return;
        }
        if (page != PageStranger) return;
        var g = new WeddingGuest(2, accountId, characterId, name);
        if (strangers.ContainsKey(name))
        {
            Native?.ShowRow(Native.Rows.FindIndex(r => r.Guest.Name == name));
            return;
        }
        strangers[name] = g;
        if (Native != null) Native.Append(Found(g));
        else if (PageClip() is { } clip) Host.Invoke(clip, "addUser", Row(Found(g)));
    }

    /// <summary>AddGuest (@0x140fcd850).</summary>
    public void AddGuest(WeddingGuest g)
    {
        guests[g.Name] = g;
        UpdateCounter();
    }

    /// <summary>RemoveGuest (@0x140fcd9d0).</summary>
    public void RemoveGuest(string name)
    {
        guests.Remove(name);
        UpdateCounter();
    }

    /// <summary>IsGuestSelected (@0x140fcdb30).</summary>
    public bool IsGuestSelected(string name) => guests.ContainsKey(name);

    /// <summary>ClearGuests (@0x140fcdba0): the picks go, and the stranger page forgets the found strangers (vfunc_3).
    /// An open list shows it at once.</summary>
    public void ClearGuests()
    {
        guests.Clear();
        strangers.Clear();
        if (IsClosed || Host?.Entity == null) return;
        all = false;
        FillPage();
        UpdateCounter();
    }

    /// <summary>CanAdd (name, account, character): the manager's CanInvite with one guest more, then CanAddGuest.</summary>
    public bool CanAdd(string name, string accountText, string characterText)
    {
        ulong.TryParse(accountText, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong first);
        ulong.TryParse(characterText, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong second);
        return Allows(Refuses((long)first, (long)second, RealName(name)));
    }

    /// <summary>CanAddGuest (@0x140fcdf30): the groom and the bride cannot be invited; more picks than the maximum are refused.</summary>
    public bool CanAddGuest(string name) => Allows(RefusesName(name));

    /// <summary>CanInvite's answer for one guest too many; CanAddGuest's two refusals have no number.</summary>
    const int TooMany = 0x33, Couple = -1, Full = -2;

    int Refuses(long account, long character, string name) =>
        Manager.CanInvite(account, character, guests.Count + 1) is var error and not 0 ? error : RefusesName(name);

    int RefusesName(string name) =>
        Manager.Proxy is { } p && (name == p.Groom.Name || name == p.Bride.Name) ? Couple : guests.Count > Manager.InvitationMaxCount() ? Full : 0;

    bool Allows(int why)
    {
        if (why != 0) Say(why);
        return why == 0;
    }

    void Say(int why)
    {
        if (why is Couple or Full) Notice(Str(why == Couple ? "s_wedding_invitation_error_user" : "s_wedding_invitation_error_max_user"));
        else ShowError(why);
    }

    /// <summary>onAdd: the picked guests go to the open invitation window, then vfunc_67 closes this dialog.</summary>
    void Add()
    {
        SetInvitationGuests?.Invoke(Guests);
        Close();
    }

    string Str(string key) => Model.Tables?.Common(key) ?? "";
    string Fmt(string key, params object[] a) => ClientFormat.Format(Str(key), a);
}
