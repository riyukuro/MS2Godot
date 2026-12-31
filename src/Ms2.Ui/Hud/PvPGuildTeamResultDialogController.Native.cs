using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>The guild battle's result drawn by the engine.</summary>
public sealed partial class PvPGuildTeamResultDialogController
{
    PvpGuildResultView native;
    /// <summary>The engine's own window; without one the movie is loaded.</summary>
    public PvpGuildResultView Native { get => native; set { native = value; if (value != null) value.Leave = Close; } }

    public override AsObject FindEntity()
    {
        if (Native == null) return base.FindEntity();
        Native.Model = Host.Model;
        return Native.Open(Host);
    }

    bool keeps;
    /// <summary>The window is about to be drawn in the other form (ours): it stays the same open window, so nothing is sent and nothing sounds.</summary>
    public void Keep() => keeps = loaded;

    static PvpGuildResultSide SideOf(Guild g, string name) => new(g.Result, g.Score, name, g.Time);
}
