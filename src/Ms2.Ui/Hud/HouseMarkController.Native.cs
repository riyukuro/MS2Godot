using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The sale signs without their movie: each is a sprite of the size of the movie's button, for the mouse, and a drawing.</summary>
public sealed partial class HouseMarkController
{
    /// <summary>Where the movie's button stands in a mark.</summary>
    const double SpotX = -17.5, SpotY = -45, SpotSize = 35;

    /// <summary>Makes the drawing of a mark, hidden; used while a <see cref="NativePartHost"/> stands in for the movie. <see cref="Redraw"/>
    /// after a change.</summary>
    public Func<IHouseSign> Make;

    static bool Stands(Mark m) => m.Clip != null || m.Spot != null;

    void Draw(Mark m)
    {
        if (m.Spot == null)
        {
            var spot = m.Spot = (AsSprite)Host.RT.GetClass("flash.display.Sprite").Construct();
            var g = spot.graphics;
            g.beginFill(0, 0);
            g.drawRect(SpotX, SpotY, SpotSize, SpotSize);
            g.endFill();
            Listen("rollOver", () => { Look(m, HouseSignButton.Over); OpenPopup(m); });
            Listen("rollOut", () => { Look(m, HouseSignButton.Up); ClosePopup(m); });
            Listen("mouseDown", () => { Look(m, HouseSignButton.Down); UiSound.Play(UiSound.ButtonClick); });
            Listen("mouseUp", () => Look(m, HouseSignButton.Over));
            Listen("click", () => Click(m));
            ((AsContainer)Host.Entity).addChild(spot);

            void Listen(string type, Action then) => Host.Invoke(spot, "addEventListener", type,
                new AsPlainFunction(Host.RT, new NativeMethod(type, (_, _) => { Host.RT.Guard("house mark " + type, then); return Rt.Undef; })));
        }
        m.Sign = Make?.Invoke();
        SetVisible(m, false);
    }

    static void Look(Mark m, HouseSignButton look)
    {
        m.Look = look;
        m.Sign?.SetButton(look);
    }

    static void Drop(Mark m)
    {
        m.Sign?.Free();
        m.Sign = null;
        if (m.Spot is { Parent: { } on } spot) on.removeChild(spot);
        m.Spot = null;
    }

    /// <summary>Every mark is made anew in the way it is drawn now, and shows what it showed.</summary>
    public void Redraw()
    {
        if (Host?.Entity == null) return;
        foreach (var m in marks.Values)
        {
            bool visible = m.Visible;
            if (m.On != Host)
            {
                (m.Clip, m.Button, m.Look) = (null, null, HouseSignButton.Up);
                Drop(m);
            }
            else if (m.Spot == null) continue;      // the movie's clip stands already
            m.Sign?.Free();
            Stand(m);
            if (!Stands(m)) continue;
            Move(m);
            if (m.LastIcon != null) SendIcon(m);
            if (m.WaitingProgress != 0) SetWaitingProgress(m, m.WaitingProgress);
            SendApart(m);
            if (m.LastAddress is { } a) SendAddress(m, a);
            if (m.Popup && m.Spot == null) m.PopupLate = true;
            else if (m.Popup) SendPopup(m);
            if (m.Look != HouseSignButton.Up) m.Sign?.SetButton(m.Look);
            SetVisible(m, visible);
        }
    }

    /// <summary>The popup of a clip made anew: the clip's setup hides it with its first frame, so it is opened after that.</summary>
    void OpenLate(Mark m)
    {
        if (m.Clip != null && Host.Get(m.Clip, "m_popup") is AsDisplayObject { visible: true }) return;
        m.PopupLate = false;
        if (m.Popup) SendPopup(m);
    }
}
