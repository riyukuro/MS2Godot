using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The counts and the last kills of a survival round, drawn from <see cref="NativeKillLog"/>.</summary>
public sealed partial class KillLogCanvas : GuildCanvasBase
{
    public const string Movie = "uisurvivalkilllogdialog";
    const string Dialog = "survival_kill_log_dialog", Alive = "m_textSurvivor", Own = "m_textKilledByMe", Watchers = "m_textObserverCount", OwnSign = "m_iconKillCount", WatchSign = "m_iconObserverCount";
    /// <summary>All lines are the same symbol; the newest one is the lowest.</summary>
    const string LineOf = "m_member1", By = "m_attackerName", Whom = "m_targetName", Sign = "m_attackIcon", LinePath = Dialog + "/" + LineOf, SignPath = LinePath + "/" + Sign;
    const float LineHigh = 27, LowestLine = 108, SignWide = 48, Gap = 5;
    static readonly Color OwnColor = new(0xff64faff);
    static readonly StringName NodeName = "KillLog";

    readonly NativeKillLog part;
    DrawLayer all;

    public KillLogCanvas(NativeKillLog part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    public static void Ask(NativePictures p)
    {
        Ground(p);
        foreach (var child in new[] { Alive, Own, Watchers, OwnSign, WatchSign }) Only(p, Dialog, child);
        Only(p, LinePath, By); Only(p, LinePath, Whom);
        p.Get(SignPath, 0); p.Get(SignPath, 1);
    }

    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "ground", static (name, _) => string.IsNullOrEmpty(name), 0, Transform2D.Identity);

    protected override void Make() => all = NewLayer();

    protected override void Fill()
    {
        part.Drawn();
        all.Clear();
        DrawPicture(all, Ground(pics), Vector2.Zero);
        Number(Alive, part.Alive);
        if (part.ShowsOwn)
        {
            DrawPicture(all, Only(pics, Dialog, OwnSign), Vector2.Zero);
            DrawPicture(all, Only(pics, Dialog, WatchSign), Vector2.Zero);
            Number(Own, part.Own);
            Number(Watchers, part.Watchers);
        }
        for (int i = 0; i < part.Kills.Count; i++)
        {
            var kill = part.Kills[i];
            var at = At(0, LowestLine - i * LineHigh);
            PictureText by = Field(LinePath, By), whom = Field(LinePath, Whom);
            Color? color = kill.Own ? OwnColor : null;
            One(all, by, kill.By, at, color: color);
            // the sign stands behind the first name, the second name behind the sign
            float sign = (float)WidthOf(by, kill.By) + Gap;
            DrawPicture(all, pics.Get(SignPath, kill.Own ? 1 : 0), at + new Vector2(sign, 0));
            One(all, whom, kill.Whom, at + new Vector2(sign + SignWide + Gap - whom.Rect.Position.X, 0), color: color);
        }
    }

    void Number(string field, int number) => One(all, Dialog, field, number.ToString(CultureInfo.InvariantCulture), Vector2.Zero);
}
