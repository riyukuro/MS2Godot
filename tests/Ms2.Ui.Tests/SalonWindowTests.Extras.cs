using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What an extended server adds to the salon: a search over the looks and the tick for the fighting face. Without that server
/// the salon has neither, and nothing is sent either way (needs MS2_DATA).</summary>
public partial class SalonWindowTests
{
    static string Plain(string name) => Ms2.Formats.World.ReservedWords.StripTags(name ?? "");

    /// <summary>The salon with the extras of the server on or off, and the faces it was told to make.</summary>
    static (Rig R, List<bool> Faces) Extra(bool phone, bool on, PhoneScreen? screen = null)
    {
        var faces = new List<bool>();
        var r = new Rig(phone, screen: screen);
        r.C.Extras = () => on;
        r.C.FaceBattle = faces.Add;
        r.View.Moved();                  // the answer of the server is read when the page is drawn
        r.Hand.Run(0.2);
        return (r, faces);
    }

    [GameData]
    [Test]
    public void TheSearchNarrowsTheLooksAndTheChosenOneStaysTheOneToBeBought([Values] bool phone)
    {
        var (r, _) = Extra(phone, true);
        int all = r.View.Looks.Count;
        Assert.That(r.View.CanFind, Is.True);
        string word = Plain(r.View.Looks[3].Name);
        Assume.That(word, Is.Not.Empty);
        Assume.That(Enumerable.Range(0, all).Count(i => Plain(r.View.Looks[i].Name).Contains(word, StringComparison.CurrentCultureIgnoreCase)), Is.EqualTo(1), "a name of its own");
        r.Look(1);
        Assert.That(r.Worn, Is.EqualTo(r.Offered[1]));
        r.View.SetFind(word.ToUpperInvariant());
        r.Hand.Run(0.2);
        Assert.That(r.View.Looks, Has.Count.EqualTo(1));
        Assert.That(r.View.Chosen, Is.EqualTo(-1), "the look tried is not among those shown");
        Assert.That((r.View.CanSave, r.Worn), Is.EqualTo((true, r.Offered[1])), "but it is still tried on");
        if (phone) Assert.That(r.Hand.Has("look 0") && !r.Hand.Has("look 1"), Is.True);
        r.Look(0);
        Assert.That(r.Worn, Is.EqualTo(r.Offered[3]), "the place in the shown list is the look of that name");
        r.View.SetFind("");
        r.Hand.Run(0.2);
        Assert.That((r.View.Looks.Count, r.View.Chosen), Is.EqualTo((all, 3)));
        r.View.SetFind("no look has this name");
        Assert.That(r.View.Looks, Is.Empty);
        r.Reset();
        Assert.That(r.Worn, Is.Not.EqualTo(r.Offered[3]));
        Assert.That(r.Asked, Is.Empty, "a search asks the server nothing");
    }

    [GameData]
    [Test]
    public void WithoutThatServerThereIsNoSearchAndNoTick([Values] bool phone)
    {
        var (r, faces) = Extra(phone, false);
        int all = r.View.Looks.Count;
        Assert.That((r.View.CanFind, r.View.CanFight), Is.EqualTo((false, false)));
        r.View.SetFind(Plain(r.View.Looks[3].Name));
        r.View.ToggleFight();
        r.Hand.Run(0.2);
        Assert.That((r.View.Looks.Count, r.View.Fight, faces), Is.EqualTo((all, false, Array.Empty<bool>())), "a search and a tick are not taken");
        if (phone) Assert.That((r.Hand.Has("find"), r.Hand.Has("fight")), Is.EqualTo((false, false)));
        else Assert.That((r.Hand.Lit(BeautySpot.Find), r.Hand.Lit(BeautySpot.Fight)), Is.EqualTo((false, false)));
        Assert.That(r.Asked, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheFightingFaceFollowsTheTickAndEndsWithTheSalon([Values] bool phone)
    {
        var (r, faces) = Extra(phone, true);
        Assert.That(r.View.CanFight, Is.True);
        if (phone) r.Hand.Tap("fight"); else r.Hand.Click(BeautySpot.Fight);
        Assert.That((r.View.Fight, faces), Is.EqualTo((true, new[] { true })));
        r.Hand.Run(0.7);
        if (phone) r.Hand.Tap("fight"); else r.Hand.Click(BeautySpot.Fight);
        Assert.That((r.View.Fight, faces), Is.EqualTo((false, new[] { true, false })));
        r.View.ToggleFight();
        r.C.Leave();
        Assert.That((r.View.Fight, faces[^1]), Is.EqualTo((false, false)), "the face is the usual one again when the salon is left");
        Assert.That(r.Asked, Is.Empty, "no packet for a face");
    }

    [GameData]
    [Test]
    public void TheTickAndTheSearchStayInReachOnEveryPhone([ValueSource(nameof(Screens))] PhoneScreen screen)
    {
        var (r, _) = Extra(true, true, screen);
        Assert.That((r.Hand.Has("find"), r.Hand.Has("fight")), Is.EqualTo((true, true)));
        r.Hand.PartsFit("salon with the extras");
    }

    [GameData]
    [Test]
    public void TheMouseReachesTheStripUnderThePanelAndOnlyWhereItIs()
    {
        var (r, _) = Extra(false, true);
        Assert.That((r.Hand.Reaches(BeautySpot.Find), r.Hand.Reaches(BeautySpot.Fight)), Is.EqualTo((true, true)));
        var strip = (AsSprite)r.Hand.PcHost.Entity.getChildByName("m_extras");
        Assert.That(strip.visible, Is.True);
        r.C.Extras = () => false;
        r.View.Moved();
        r.Hand.Run(0.2);
        Assert.That(strip.visible, Is.False, "without the server the character behind takes the mouse there");
    }

    [GameData]
    [Test]
    public void NothingIsTypedIntoASearchThatIsNotShown()
    {
        var (r, _) = Extra(false, true);
        var field = ((BeautyWindow)r.Hand.Pc).Field;
        r.Hand.Click(BeautySpot.Find);
        Assert.That(field.Focused, Is.True);
        r.C.Extras = () => false;
        r.View.Moved();
        r.Hand.Run(0.2);
        Assert.That(field.Focused, Is.False);
    }

    [GameData]
    [Test]
    public void AListThatWasScrolledShowsItsFirstLooksWhenASearchCutsIt()
    {
        var (r, _) = Extra(false, true);
        var w = (BeautyWindow)r.Hand.Pc;
        string some = Plain(r.View.Looks[0].Name)[..1];
        w.Looks.Bar.MoveTo(int.MaxValue);
        Assume.That(w.Looks.Bar.First, Is.GreaterThan(0), "a list longer than its box");
        w.Field.SetText(some);
        var player = r.C.Host.Player;
        var rt = player.RT;
        player.Call(w.Field.Field, "dispatchEvent", new[] { rt.Construct(rt.GetClass("flash.events.Event"), new object[] { "change" }) });      // a key was typed
        r.Hand.Run(0.2);
        Assert.That((r.View.Find, w.Looks.Bar.First), Is.EqualTo((some, 0)));
    }

    [GameData]
    [Test]
    public void ASearchThatFindsNothingSaysSo([Values] bool phone)
    {
        var (r, _) = Extra(phone, true);
        Assert.That(r.View.NoneWord, Is.Null);
        r.View.SetFind("no look has this name");
        r.Hand.Run(0.2);
        Assert.That(r.View.NoneWord, Is.Not.Null);
        if (phone) Assert.That(r.Hand.Has("none 0"), Is.True);
        r.View.SetFind("");
        r.Hand.Run(0.2);
        Assert.That(r.View.NoneWord, Is.Null);
        if (phone) Assert.That(r.Hand.Has("none 0"), Is.False);
    }

    [GameData]
    [Test]
    public void TheFightingFaceEndsWhenTheWindowIsTakenAway()
    {
        var (r, faces) = Extra(false, true);
        var view = r.View;
        view.ToggleFight();
        Assert.That((view.Fight, faces[^1]), Is.EqualTo((true, true)));
        r.C.Native = null;
        Assert.That((view.Fight, faces[^1]), Is.EqualTo((false, false)));
    }
}
