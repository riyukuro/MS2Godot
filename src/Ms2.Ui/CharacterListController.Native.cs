using Ms2.Avm2;
using Ms2.Ui.Hud;

namespace Ms2.Ui;

/// <summary>The list with the engine's window or the phone's page in place of the movie. What they ask for comes through the same
/// callbacks, so every rule of <see cref="OnCallback"/> holds for them too.</summary>
public sealed partial class CharacterListController
{
    CharacterListView native;
    public CharacterListView Native
    {
        get => native;
        set
        {
            native = value;
            if (native != null) native.Takes = () => Host?.Entity != null && InputOn;
        }
    }

    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };

    /// <summary>The panel stands at the right edge, in the middle of the height; the movie is as high as 1200 of the stage and a taller
    /// stage scales it (LobbyDialog.applyScale). A window of 1280x720 has a stage of 1028, where the movie still shows
    /// its title and buttons; it would lose them on a lower one, which scales the list too.</summary>
    protected override bool AlignEntity(double stageW, double stageH)
    {
        if (Native is not { } n) return base.AlignEntity(stageW, stageH);
        if (n.CoversStage) return true;
        double r = StageScale(stageH);
        Host.Set(Host.Entity, "scaleX", r);
        Host.Set(Host.Entity, "scaleY", r);
        Host.Set(Host.Entity, "x", stageW - CharacterListWindow.PanelWidth * r);
        Host.Set(Host.Entity, "y", (stageH - CharacterListWindow.PanelHeight * r) / 2);
        n.SetStage(stageW / r, stageH / r);
        return true;
    }

    /// <summary>The heights between which the list is drawn at its own size.</summary>
    const double LowStage = 1028, TallStage = 1200;
    public static double StageScale(double height) => height > TallStage ? height / TallStage : height < LowStage ? height / LowStage : 1;

    void FillNative()
    {
        var n = Native;
        if (Server is { } s) n.SetServer(s.Name, s.IconPath);
        n.SetButtons(ServerListEnabled, RegionListEnabled == true, HealthAdvice);
        RefreshLobby();
        AttachBurningLevelupDescButton();
    }

    void FillNativeRows(CharacterListView n, int select)
    {
        pending.Clear();
        var rows = new List<CharacterRow>();
        foreach (var c in Characters)
        {
            var row = new CharacterRow
            {
                Sn = c.CharSN ?? "", Name = ShownName(c.CharName, false), LevelJob = c.LevelJob ?? "", Date = c.CreatedDate ?? "", Place = c.LastPos ?? "",
                Picture = c.ImgPath ?? "", Job = c.JobCode,
            };
            var clock = Clock(c.CharSN);
            if (clock.DeleteTime > 0)
            {
                uint left = (uint)SecondsLeft(clock);
                (row.Delete, row.Wait) = left > 0 ? (CharacterDelete.Waiting, WaitText(left)) : (CharacterDelete.Ready, null);
                if (left > 0) AddPending(c.CharSN, n);
            }
            rows.Add(row);
        }
        bool other = n.SetRows(rows, select, CharacterLimit, CharacterRows);
        built = true;
        AttachBurningLevelupIcons();
        // the movie tells the pick it is built with; the saved character may wait for its deletion, then the preview goes to the one picked in
        // its place. A free place asks for nothing here: the empty list's map stands already
        if (other || n.Character != null) n.TellPicked();
    }

    void BeginNativeDelete(CharacterListView n, int index, string sn, int seconds)
    {
        if (seconds > 0) AddPending(sn, n);
        n.SetDelete(index, seconds > 0 ? CharacterDelete.Waiting : CharacterDelete.Ready, seconds > 0 ? WaitText((uint)seconds) : null);
    }

    bool SwapRows(int index, int other) => Native is { } n
        ? n.Swap(index, other)
        : Host.Get(Host.Entity, "m_charlist") is { } list && Rt.ToBoolean(Host.Invoke(list, "swapIndex", index, other));
}
