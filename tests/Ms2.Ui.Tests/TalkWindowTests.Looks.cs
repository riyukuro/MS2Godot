using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class TalkWindowTests
{
    /// <summary>The wheel scrolls the choices where the movie's does: over them, the text and the bar.</summary>
    [Test, GameData]
    public void TheWheelScrollsWhereTheMoviesDoes()
    {
        (double X, double Y)[] places =
        {
            (150, 1000), (440, 1000), (600, 910), (900, 1000), (1300, 1110), (1450, 1000), (TalkWindow.ScrollX + 10, 1000), (1500, 1000), (1700, 1000),
            (900, 880), (600, 860), (900, 1140), (1380, 1170), (150, 1100),
        };
        string Of(bool native)
        {
            var t = Open(native, Page(9), 9, c => Setup(c, 9));
            t.Run(120);
            string Row() => System.Text.RegularExpressions.Regex.Match(t.Page(), "row (\\d+)").Value;
            return string.Join("\n", places.Select(p =>
            {
                t.MouseTo(900, 1000); t.Player.Wheel(9); t.Run(3);
                t.MouseTo(p.X, p.Y); t.Run(1);
                string before = Row();
                t.Player.Wheel(-1); t.Run(3);
                return $"{p}: {(Row() == before ? "nothing" : "scrolls")}";
            }));
        }
        string movie = Of(false);
        Assert.That(Of(true), Is.EqualTo(movie));
        Assert.That(movie, Does.Contain("scrolls").And.Contain("nothing"));
    }

    /// <summary>A clicked choice has no light of its own: when the keys take its focus away it is dark until the mouse comes anew.</summary>
    [Test, GameData]
    public void AClickedChoiceIsDarkWhenTheKeysLeaveIt()
    {
        List<string> Of(bool native)
        {
            var t = Open(native, Page(9), 9, c => Setup(c, 9));
            t.Run(120);
            string Look() => native ? t.Window.LookOf(new(TalkSpot.Choice, 1))
                : PartLooks.OfMovie(t.Host, (TalkWindow.TextX + TalkWindow.ChoiceX, ChoiceY(1) - 20, TalkWindow.ChoiceWidth, TalkWindow.RowHeight), 60).Replace("selected_", "");
            var seen = new List<string>();
            t.MouseTo(900, ChoiceY(1)); t.Run(10); seen.Add("over " + Look());
            t.Player.MouseButton(true); t.Run(3); t.Player.MouseButton(false); t.Run(10);
            t.C.Key(TalkCinematicController.TalkKey.Down); t.Run(10); seen.Add("key " + Look());
            t.MouseTo(150, 1100); t.Run(10); seen.Add("away " + Look());
            t.MouseTo(900, ChoiceY(1)); t.Run(10); seen.Add("again " + Look());
            return seen;
        }
        var movie = Of(false);
        Assert.That(string.Join(", ", Of(true)), Is.EqualTo(string.Join(", ", movie)));
        Assert.That(movie[0], Is.EqualTo("over over"));
    }

    /// <summary>The next page's choice under the resting mouse lights up, also when the one that was clicked stood there.</summary>
    [Test, GameData]
    public void TheNextPagesChoiceLightsUpUnderTheRestingMouse([Values(1, 2)] int clicks)
    {
        string Of(bool native)
        {
            var t = Open(native, Page(9), 9, c => Setup(c, 9));
            t.Run(120);
            t.MouseTo(900, ChoiceY(1)); t.Run(10);
            for (int i = 0; i < clicks; i++) { t.Player.MouseButton(true); t.Run(3); t.Player.MouseButton(false); t.Run(3); }
            t.C.OnServerPage(Page(9), 9);
            for (int i = 0; i < 120; i++) { t.Run(1); if (!native) t.Player.MouseRetest(false); }     // the game's view looks again what is under the mouse
            return native ? t.Window.LookOf(new(TalkSpot.Choice, 1))
                : PartLooks.OfMovie(t.Host, (TalkWindow.TextX + TalkWindow.ChoiceX, ChoiceY(1) - 20, TalkWindow.ChoiceWidth, TalkWindow.RowHeight), 60).Replace("selected_", "");
        }
        string movie = Of(false);
        Assert.That(Of(true), Is.EqualTo(movie));
        Assert.That(movie, Is.EqualTo("over"));
    }
}
