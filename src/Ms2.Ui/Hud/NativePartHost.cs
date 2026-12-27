using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// What stands behind a part of the main display whose whole movie is gone: a player without a movie, and on its stage one empty
/// clip the controller places, shows and hides as it does the movie's. There is no window frame, no title bar and no box that
/// takes the mouse: only what a part on the clip (<see cref="NativeHudPart"/>) says it takes is hit, a click beside it goes to
/// what lies below.
/// </summary>
public class NativePartHost : INativeWindowHost
{
    const double Fps = 60;

    readonly UiController controller;
    readonly Runtime rt;
    readonly AsSprite area;

    public Player Player { get; }
    /// <summary>The clip the controller works with (<see cref="UiController.FindEntity"/>).</summary>
    public AsMovieClip Entity { get; }

    /// <summary>The controller is drawn by this host from its next load on.</summary>
    public NativePartHost(UiController controller, double stageWidth, double stageHeight)
    {
        this.controller = controller;
        rt = new Runtime { Budget = 20_000_000 };
        Player = new Player(rt, new JsonObject
        {
            ["movie"] = controller.Movie, ["fps"] = Fps,
            ["stage"] = new JsonObject { ["width"] = stageWidth, ["height"] = stageHeight },
        });
        Entity = (AsMovieClip)rt.GetClass("flash.display.MovieClip").Construct();
        area = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        area.visible = false;
        Entity.addChild(area);
        frame = new AsPlainFunction(rt, new NativeMethod("part motion", (_, _) => { Move(); return Rt.Undef; }));
        Function("startOpen", () => Start(Motion.Open));
        Function("startClose", () => Start(Motion.Close));
        Function("stopTweens", Stop);
        Function("stopOpenTweens", () => { if (motion is Motion.Open or Motion.Settle) Stop(); });
        controller.PartHost = this;

        void Function(string name, Action does) =>
            Entity.SetDynamic(name, new AsPlainFunction(rt, new NativeMethod(name, (_, _) => { does(); return Rt.Undef; })));
    }

    // ---- the opening and closing motion, for a dialog whose class has it on (UiController.TweenEnabled); times and ways are
    // measured on the running movies

    enum Motion { None, Open, Settle, Close }
    const double OpenMs = 160, SettleMs = 80, CloseMs = 100, StartOffset = 25, TopOffset = 7;
    readonly AsPlainFunction frame;
    Motion motion;
    int since;
    double restY, times, startOffset, topOffset;

    /// <summary>How far below its place the motion has the clip now, 0 at rest: whoever measures the part goes by its place.</summary>
    public double Drop => motion == Motion.None ? 0 : Entity.y - restY;

    void Start(Motion what)
    {
        Stop();
        bool snappy = controller.Host?.Model?.EffectiveWindowAnimation == WindowAnimationMode.Snappy;
        times = snappy ? WindowMotionOptions.SnappyDurationScale : 1;
        startOffset = StartOffset * (snappy ? WindowMotionOptions.SnappyStartOffsetScale : 1);
        topOffset = TopOffset * (snappy ? WindowMotionOptions.SnappyTopOffsetScale : 1);
        (motion, restY, since) = (what, Entity.y, Player.ASTimerMs);
        Player.Call(Entity, "addEventListener", ["enterFrame", frame]);
        if (what != Motion.Open) return;
        Entity.SetDynamic("m_openTween", Entity);        // UiController ends an opening that runs, which it reads from this member
        Entity.y = restY + startOffset;
        Entity.alpha = 0;
    }

    void Stop()
    {
        if (motion == Motion.None) return;
        End();
        Entity.alpha = 1;
    }

    void End()
    {
        motion = Motion.None;
        Player.Call(Entity, "removeEventListener", ["enterFrame", frame]);
        Entity.SetDynamic("m_openTween", null);
        Entity.y = restY;
    }

    void Move()
    {
        double part = (Player.ASTimerMs - since) / (times * motion switch { Motion.Open => OpenMs, Motion.Settle => SettleMs, _ => CloseMs });
        double way = part >= 1 ? 1 : 1 - (1 - part) * (1 - part);
        switch (motion)
        {
            case Motion.Open:
                Entity.y = restY + startOffset - (startOffset + topOffset) * way;
                Entity.alpha = way;
                if (part >= 1) (motion, since) = (Motion.Settle, Player.ASTimerMs);
                break;
            case Motion.Settle:
                Entity.y = restY - topOffset * (1 - way);
                if (part >= 1) Stop();
                break;
            case Motion.Close:
                Entity.y = restY + startOffset * way;
                Entity.alpha = 1 - way;
                if (part < 1) break;
                End();
                Player.External?.Invoke(Player.HostId, ["OnEndClose"]);        // the dialog unloads
                break;
        }
    }

    /// <summary>The clip, put on the stage at the first call: the player's root is there once the controller's load started it.</summary>
    internal AsObject Placed()
    {
        if (Entity.Parent == null) ((AsContainer)Player.Root).addChild(Entity);
        return Entity;
    }

    /// <summary>What <see cref="SetArea"/> was given last: what stands below the part goes by its height (<see cref="UiController.Bottom"/>),
    /// not by what the part shows now.</summary>
    public RectD Area { get; private set; }

    /// <summary>The room the part takes in the clip's own space, which its layout goes by (a clip that is centred, a part that
    /// stands below another). It is neither drawn nor hit.</summary>
    public void SetArea(RectD room)
    {
        Area = room;
        var g = area.graphics;
        g.clear();
        g.beginFill(0, 0);
        g.drawRect(room.X, room.Y, room.W, room.H);
        g.endFill();
    }

    public virtual void Join(UiStage stage) { }

    public virtual void Reset() { }

    /// <summary>The parts are objects on the clip, so a finger finds them as it finds a movie's.</summary>
    public WindowLook Look(double x, double y) => WindowTargets.At(Player, controller.ShownPart, controller.Movie, x, y);

    /// <summary>The controller lets go of this host, unless another one or the movie has taken its place.</summary>
    public virtual void Release()
    {
        if (controller.PartHost == this) controller.PartHost = null;
    }
}
