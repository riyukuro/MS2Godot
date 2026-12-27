using Ms2.Ui.Pad;

namespace Ms2.Ui.Hud;

/// <summary>What a version's picture of the search window has where.</summary>
/// <param name="Reward">The weekly rewards' panel; null where the version does not show it.</param>
/// <param name="SubY">The upper edge of the map with the other contents.</param>
public sealed record DungeonSearchPlaces(double Width, double Height, double BarHeight, (double Width, double Height) Centred, ChatRect Close, PopupRewardPlaces Reward, double SubY);

public enum DungeonSearchPart { None, Body, Bar, Close, Up, Down, Thumb, Track, Find, Cancel, Setting, Sub, Slot, Reset, Info }

/// <summary>The dungeon search of the versions without the finder (uidungeonsearchdialog): the two pages with their search, the weekly
/// rewards and the map with the buttons of the other contents.</summary>
public sealed class DungeonSearchWindow : PlainWindow<DungeonSearchModel>
{
    public const double PageY = 76, SubX = 23, SubWidth = 1374, SubHeight = 553;
    public static double PageX(int page) => page == 0 ? 23 : 722;
    static readonly ChatRect find = new(212, 114, 200, 56), cancel = new(211.5, 114, 200, 56), setting = new(412, 114, 54, 56);
    /// <summary>The buttons on the map, by their number in the movie.</summary>
    static readonly ChatRect[] subs =
    [
        new(1156, 258, 197, 204), new(354, 23, 159, 152), new(601, 103, 116, 119), new(145, 357, 142, 141), new(989, 90, 169, 153),
        new(390, 201, 159, 146), new(689, 312, 128, 129), new(865, 255.5, 149, 122), new(131, 133, 133, 159), new(1161.95, 9, 186, 172),
        new(748.8, 4.05, 232, 189), new(76, 108, 183, 187),
    ];
    static readonly string[] subNames = ["worldBoss", "darkStream", "info", "findParty", "chaosRaid", "vip", "event", "item", "reverseRaid", "fameChallenge", "lapenta", "colosseum"];
    static readonly string[] subKeys = [.. subNames.Select(static n => "$s_dungeonSearch_submenu_" + n)];
    static readonly string[] subTips = [.. subKeys.Select(static k => k + "_tooltip")];
    public static string SubKey(int i) => subKeys[i];
    public static string SubTip(int i) => subTips[i];
    /// <summary>The keys as the game's text table has them.</summary>
    public static string SettingTip(int page) => page == 0 ? "$s_dungeonSearch_settting_normal" : "$s_dungeonSearch_settting_raid";
    public const string InfoTip = "$s_dungeonSearch_united_reward_tooltip";

    public readonly DungeonSearchPlaces At;

    public DungeonSearchWindow(DungeonSearchPlaces places, DungeonSearchModel model = null) : base(model)
    {
        At = places;
        if (At != null) Model.CentredSize = At.Centred;
    }

    public override double Width => At?.Width ?? 0;
    public override double Height => At?.Height ?? 0;
    public override double BarHeight => At.BarHeight;

    static ChatRect OnPage(int page, in ChatRect b) => new(PageX(page) + b.X, PageY + b.Y, b.W, b.H);
    public static ChatRect FindBox(int page) => OnPage(page, find);
    public static ChatRect CancelBox(int page) => OnPage(page, cancel);
    public static ChatRect SettingBox(int page) => OnPage(page, setting);
    public ChatRect SubBox(int i) => new(SubX + subs[i].X, At.SubY + subs[i].Y, subs[i].W, subs[i].H);

    protected override void Lay(PlaceList into)
    {
        for (int n = 0; n < DungeonSearchModel.Pages; n++)
        {
            var p = Model.PageOf(n);
            if (p.Searching) Put(into, (int)DungeonSearchPart.Cancel, n, CancelBox(n), !p.Enabled || p.Waits);
            else Put(into, (int)DungeonSearchPart.Find, n, FindBox(n), !p.Enabled || p.Waits);
            Put(into, (int)DungeonSearchPart.Setting, n, SettingBox(n), !p.Enabled);
        }
        if (At.Reward is { } r)
        {
            var m = Model.Reward;
            for (int i = 0; i < m.Steps.Count; i++) Put(into, (int)DungeonSearchPart.Slot, i, r.Slot(m.Steps[i].X));
            if (r.Info.W > 0) Put(into, (int)DungeonSearchPart.Info, 0, r.Info, pad: false);
            if (m.ResetVisible) Put(into, (int)DungeonSearchPart.Reset, 0, r.Reset, !m.ResetEnabled);
        }
        for (int i = 0; i < DungeonSearchModel.Subs; i++)
            if (Model.HasSub(i)) Put(into, (int)DungeonSearchPart.Sub, i, SubBox(i));
        into.Begin();       // an area of its own: it stands alone in its corner, too far beside the others for the pad otherwise
        Put(into, (int)DungeonSearchPart.Close, 0, At.Close);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((DungeonSearchPart)hit.Part)
        {
            case DungeonSearchPart.Find: Model.Find(hit.Index); break;
            case DungeonSearchPart.Cancel: Model.Cancel(); break;
            case DungeonSearchPart.Setting: Model.Setting(hit.Index); break;
            case DungeonSearchPart.Sub: Model.Sub(hit.Index); break;
            case DungeonSearchPart.Reset: Model.Reward.AskReset(); break;
        }
    }

    public override string SlotOf(PlaceHit hit) =>
        hit.Part == (int)DungeonSearchPart.Slot && hit.Index < Model.Reward.Steps.Count ? Model.Reward.Steps[hit.Index].Binding : null;

    static readonly PressSounds sounds = PressSounds.Of((DungeonSearchPart.None, "no part"), (DungeonSearchPart.Body, "the window's picture"),
        (DungeonSearchPart.Bar, "the title bar"), (DungeonSearchPart.Up, "no list"), (DungeonSearchPart.Down, "no list"),
        (DungeonSearchPart.Thumb, "no list"), (DungeonSearchPart.Track, "no list"), (DungeonSearchPart.Slot, "an item that is only looked at"));
    public override PressSounds Sounds => sounds;

    public override (int Part, int Index) PadFirst => ((int)(Model.PageOf(0).Searching ? DungeonSearchPart.Cancel : DungeonSearchPart.Find), 0);
}

public sealed class DungeonSearchWindowHost(DungeonSearchController controller, DungeonSearchPlaces places, DungeonSearchModel model = null)
    : PlainWindowHost<DungeonSearchWindow, DungeonSearchModel>(controller, new(places, model))
{
    protected override string TipOf(PlaceHit hit) => (DungeonSearchPart)hit.Part switch
    {
        DungeonSearchPart.Sub => Localize(DungeonSearchWindow.SubTip(hit.Index)),
        DungeonSearchPart.Setting => Localize(DungeonSearchWindow.SettingTip(hit.Index)),
        DungeonSearchPart.Info => Localize(DungeonSearchWindow.InfoTip),
        _ => base.TipOf(hit),
    };
}
