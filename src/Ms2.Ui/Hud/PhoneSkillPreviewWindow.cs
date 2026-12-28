using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The look at an emote laid out for fingers: a finger that goes over the figure turns it, two buttons near it.</summary>
public sealed class PhoneSkillPreviewWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 1700;

    readonly PhoneArea figure;
    public PhoneArea Middle => figure;
    public override (PhoneArea Area, PhoneRect Box)? Figure => View.FigureShown ? (figure, picture) : null;
    public SkillPreviewView View { get; }
    public override WindowView Shown => View;
    PhoneRect picture;      // where it stands in the area

    public PhoneSkillPreviewWindow(PhoneKit kit, SkillPreviewView view) : base(kit)
    {
        View = view;
        figure = AddArea("figure", Inside.X, Inside.W, false);
        view.Moved = () => Mark(figure);
        Take(view);
    }

    public override void Start()
    {
        SetTitle(T(SkillPreviewView.TitleLabel), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != figure) return;
        int g = M.Gap;
        // down to the edge: nothing stands under the figure
        var room = ContentOf(figure) with { H = FootTop + M.Foot - ContentTop };
        int high = room.H, wide = high * SkillPreviewView.FigureWide / SkillPreviewView.FigureHigh;
        picture = new PhoneRect(room.X + (room.W - wide) / 2, room.Y, wide, high);
        if (!View.FigureShown) return;
        figure.Parts.Add(new PhonePart { Name = "turn", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = picture, Slide = Turn });
        int size = M.Button, right = room.X + room.W - size, middle = room.Y + room.H / 2;
        figure.Parts.Add(Quick(Kit.Button("nearer", new PhoneRect(right, middle - size - g, size, size), "+", () => View.Zoom(1), size: M.S(72))));
        figure.Parts.Add(Quick(Kit.Button("farther", new PhoneRect(right, middle + g, size, size), "-", () => View.Zoom(-1), size: M.S(72))));
    }

    void Turn(double at)
    {
        // as far as the mouse goes over the original's picture for the same share of it
        double x = at * SkillPreviewView.FigureWide;
        if (View.Grip.Held) View.Grip.Move(x, 0); else View.Grip.Take(FigureGrip.Turning, x, 0);
    }
    public override bool Counting => View.Grip.Held || base.Counting;
    public override void Advance(double dt)
    {
        if (!Pressing) View.Grip.Drop();
        base.Advance(dt);
    }
}
