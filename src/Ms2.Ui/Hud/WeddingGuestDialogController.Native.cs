using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Quest;

namespace Ms2.Ui.Hud;

/// <summary>The guest list in the window drawn by the engine: the same people, rules and packets as the movie gets.</summary>
public sealed partial class WeddingGuestDialogController
{
    const int FindKey = 0;

    public WeddingGuestDialogController() => Unloaded += () =>
    {
        if (keeps) { keeps = false; return; }
        asked.Clear();
        all = false;
        page = null;
    };

    /// <summary>The window drawn by the engine; null while the movie shows the list.</summary>
    public WeddingGuestView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.TabPicked = ShowTab;
            value.RowPicked = Toggle;
            value.AllPicked = PickAll;
            value.AddAsked = Add;
            value.FindAsked = Find;
            value.IsPicked = IsGuestSelected;
            value.AllOn = AllOn;
            value.Waits = () => asked.Out(FindKey);
        }
    }
    WeddingGuestView native;

    /// <summary>The name that is being looked for: a second one is sent only when the first is answered.</summary>
    readonly OnceEach asked = new();
    public Func<long> Clock { set => asked.Now = value; }

    /// <summary>The page stays open while an open window changes its form.</summary>
    bool keeps;
    public void Keep() => keeps = true;

    /// <summary>The tick of the whole page: it stays while one of the page is still picked.</summary>
    bool all;
    bool AllOn()
    {
        if (!all) return false;
        foreach (var r in native.Rows) if (IsGuestSelected(r.Guest.Name)) return true;
        return false;
    }

    public void Tick()
    {
        if (asked.Any && asked.Expire()) Native?.Moved();
    }

    /// <summary>The server refused: a name can be looked for again.</summary>
    public void OnAnswered(byte mode)
    {
        if (mode is 2 or 0x11 && asked.End(FindKey) && !IsClosed) Native?.Moved();
    }

    void Find(string name)
    {
        if (!asked.Begin(FindKey)) return;
        Send(WeddingAction.Find(name));
        Native?.Moved();
    }

    void ShowTab(int tab)
    {
        page = Pages[tab];
        all = false;
        FillPage();
    }

    void Toggle(int row)
    {
        var g = native.Rows[row].Guest;
        if (IsGuestSelected(g.Name)) RemoveGuest(g.Name);
        else if (Refuses(g.AccountId, g.CharacterId, g.Name) is var why and not 0) Say(why);
        else AddGuest(g);
        native.Moved();
    }

    /// <summary>Everyone of the page is picked, or dropped. Who cannot be invited is left out, and one notice says why.</summary>
    void PickAll()
    {
        int why = 0;
        if (AllOn())
        {
            all = false;
            foreach (var r in native.Rows) guests.Remove(r.Guest.Name);
        }
        else
        {
            all = true;
            foreach (var r in native.Rows)
            {
                if (IsGuestSelected(r.Guest.Name)) continue;
                int no = Refuses(r.Guest.AccountId, r.Guest.CharacterId, r.Guest.Name);
                if (no == 0) { guests[r.Guest.Name] = r.Guest; continue; }
                if (why == 0 || no is TooMany or Full) why = no;
                if (no is TooMany or Full) break;
            }
        }
        UpdateCounter();
        native.Moved();
        if (why != 0) Say(why);
    }

    /// <summary>Escape leaves the name field before it closes the window.</summary>
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : FindByClass(EntityClass);
    public override bool CoversStage => Native is { CoversStage: true };
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    /// <summary>vfunc_43 (uiweddingguestdialog.cpp:162): beside the talk window when it is open, else top centre.</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } view) view.Layout(this, Place, stageW, stageH);
        else Place(stageW, stageH);
    }

    void Place(double stageW, double stageH) => TalkCinematicController.PlaceBesideTalk(Host, LowerCutGlobalY(), IllustGlobalX(), size: Native?.Counted);
}
