using Ms2.Net.Packets;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The lines of an extended server that come translated with a link holding the original (<see cref="TranslatedChat"/>):
/// how the link is read, what a stock server's line does with the same text, and the option that puts the original back.</summary>
public class TranslatedChatTests
{
    [TestCase("Hello%20there%21", "Hello there!")]
    [TestCase("abc-DEF_1.2~3", "abc-DEF_1.2~3")]
    [TestCase("%ED%95%9C%EA%B8%80", "\uD55C\uAE00")]
    [TestCase("%F0%9F%99%82", "\U0001F642")]
    public void AnArgumentOfEscapedTextReadsAsTheOriginal(string args, string text) => Assert.That(TranslatedChat.Read(args), Is.EqualTo(text));

    [TestCase(null)]
    [TestCase("")]
    [TestCase("%")]
    [TestCase("a%4")]
    [TestCase("a%4G")]
    [TestCase("a b")]
    [TestCase("a,b")]
    [TestCase("<b>")]
    [TestCase("%C3")]
    [TestCase("%FF%FE")]
    [TestCase("%00")]
    [TestCase("a%0Ab")]
    [TestCase("%7F")]
    [TestCase("%ED%A0%80")]
    public void AnArgumentThatIsNoSuchTextReadsAsNothing(string args) => Assert.That(TranslatedChat.Read(args), Is.Null);

    [Test]
    public void TheLongestOriginalReadsAndOneMoreDoesNot()
    {
        Assert.That(TranslatedChat.Read(new string('a', TranslatedChat.MostText)), Has.Length.EqualTo(TranslatedChat.MostText));
        Assert.That(TranslatedChat.Read(new string('a', TranslatedChat.MostText + 1)), Is.Null);
        Assert.That(TranslatedChat.Read(string.Concat(Enumerable.Repeat("%C3%A4", 512))), Has.Length.EqualTo(512), "the argument may be 3072 characters");
        Assert.That(TranslatedChat.Read(string.Concat(Enumerable.Repeat("%C3%A4", 513))), Is.Null, "and not one more");
        Assert.That(TranslatedChat.Read(new string('a', TranslatedChat.MostArgument + 1)), Is.Null);
    }
}

/// <summary>The same in the real chat browser (needs MS2_DATA).</summary>
[NonParallelizable]
[DataFixture]
public class TranslatedChatLineTests
{
    const string Link = "<a href='event:original,Hello%20there%21'>Hallo da</a>";

    static ChatMessage Line(string text) => new(11, 22, "Alice", false, 0, text, 0, false, 0, "", 0, 0, 0);

    static ExtendedFeatures Extended(bool on) => new() { Connected = () => on, LoggedIn = () => on, Data = _ => true };

    sealed class Setup
    {
        public MessengerBrowser Browser;
        public TranslatedChat Chat;
        public bool Original;
        public readonly List<string> Told = new();
    }

    static Setup Attached(bool serverOn, bool original = false)
    {
        var (c, _, _, _, _) = HudTests.ChatWindow();
        var s = new Setup { Browser = c.Browser, Original = original };
        s.Chat = TranslatedChat.Attach(c.Browser, Extended(serverOn), () => s.Original, s.Told.Add);
        return s;
    }

    static string Last(Setup s)
    {
        s.Browser.Process();
        return s.Browser.Logs.Last().Msg;
    }

    [Test]
    [GameData]
    public void AStockServersLineWithTheSameMarkupIsShownAsTypedText()
    {
        var s = Attached(false);
        s.Browser.OnUserChat(Line(Link));
        string msg = Last(s);
        Assert.That(msg, Does.Not.Contain("<a href='event:original"), "no link on a server that does not translate");
        Assert.That(msg, Does.Contain("&lt;a href="), "the markup is the player's text");
        Assert.That(s.Told, Is.Empty);
    }

    [Test]
    [GameData]
    public void ALineWithoutAnySecondTextHookIsTheSameAsBefore()
    {
        var (c, _, _, _, _) = HudTests.ChatWindow();
        c.Browser.OnUserChat(Line(Link));
        c.Browser.Process();
        Assert.That(c.Browser.Logs.Last().Msg, Does.Not.Contain("<a href='event:original"));
    }

    [Test]
    [GameData]
    public void AnExtendedServersLineKeepsTheWordsAndTheLink()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("hi " + Link + " bye"));
        string msg = Last(s);
        Assert.That(msg, Does.Contain("<a href='event:original,Hello%20there%21'>Hallo da</a>"));
        Assert.That(msg, Does.Contain("hi ").And.Contain(" bye"));
    }

    [Test]
    [GameData]
    public void AMalformedLinkKeepsItsWordsOnlyAndIsToldOnce()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("<a href='event:original,%ZZ'>Hallo</a>"));
        s.Browser.OnUserChat(Line("<a href='event:original,a b'>Welt</a>"));
        string msg = Last(s);
        Assert.That(msg, Does.Not.Contain("<a href='event:original"));
        Assert.That(msg, Does.Contain("Welt"));
        Assert.That(s.Told, Has.Count.EqualTo(1), "told once, however many lines");
    }

    [Test]
    [GameData]
    public void OtherMarkupInsideTheLinkWordsIsStillEscaped()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("<a href='event:original,Hi'><b>big</b></a>"));
        string msg = Last(s);
        Assert.That(msg, Does.Not.Contain("<b>"));
    }

    [Test]
    [GameData]
    public void TheOptionOffPutsTheOriginalInPlaceAndOnPutsTheWordsBack()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("hi " + Link));
        Assert.That(Last(s), Does.Contain("Hallo da"));
        s.Original = true;
        s.Chat.Sync();
        string msg = s.Browser.Logs.Last().Msg;
        Assert.That(msg, Does.Contain("Hello there!").And.Not.Contain("Hallo da").And.Not.Contain("<a href='event:original"));
        s.Original = false;
        s.Chat.Sync();
        Assert.That(s.Browser.Logs.Last().Msg, Does.Contain("Hallo da").And.Contain("event:original"));
    }

    [Test]
    [GameData]
    public void ALineThatArrivesWithTheOptionOffShowsTheOriginal()
    {
        var s = Attached(true, original: true);
        s.Browser.OnUserChat(Line(Link));
        string msg = Last(s);
        Assert.That(msg, Does.Contain("Hello there!").And.Not.Contain("Hallo da"));
    }

    [Test]
    [GameData]
    public void TheOriginalIsShownAsTextNeverAsMarkup()
    {
        var s = Attached(true, original: true);
        s.Browser.OnUserChat(Line("<a href='event:original,%3Cb%3Ex%3C%2Fb%3E'>words</a>"));
        string msg = Last(s);
        Assert.That(msg, Does.Not.Contain("<b>x"));
        Assert.That(msg, Does.Contain("&lt;b&gt;x"));
    }

    [Test]
    [GameData]
    public void TheLinkHoldsTheOriginalForTheHoverAndOnlyOnAnExtendedServer()
    {
        var on = Attached(true);
        Assert.That(on.Browser.SecondText.Say("original,Hello%20there%21"), Is.EqualTo("Hello there!"));
        Assert.That(on.Browser.SecondText.Say("original,%ZZ"), Is.Null);
        Assert.That(on.Browser.SecondText.Say("other,Hello"), Is.Null);
        Assert.That(on.Browser.SecondText.Say(null), Is.Null);
        Assert.That(on.Browser.SecondText.Matches("original,x"), Is.True);
        var off = Attached(false);
        Assert.That(off.Browser.SecondText.Say("original,Hello"), Is.Null);
        Assert.That(off.Browser.SecondText.Matches("original,Hello"), Is.False);
    }

    /// <summary>A server word list: "darn" is masked, "vile" hides its line, "C3" and "20" are words that also stand in escapes.</summary>
    static void Words(Setup s)
    {
        var words = new DynamicBanWords();
        words.Apply(new DynamicBanwordMessage(DynamicBanwordMessage.Load, 1,
        [
            new(1, DynamicBanwordMessage.Mask, "darn", ""), new(2, DynamicBanwordMessage.Mask + 1, "vile", ""),
            new(3, DynamicBanwordMessage.Mask, "C3", ""), new(4, DynamicBanwordMessage.Mask + 1, "20", ""),
        ]));
        s.Browser.ServerBanWords = () => words;
    }

    [TestCase(false)]
    [TestCase(true)]
    [GameData]
    public void TheWordFilterMasksTheOriginalToo(bool original)
    {
        var s = Attached(true, original);
        Words(s);
        s.Browser.OnUserChat(Line("darn <a href='event:original,oh%20d%61rn%20%C3%A4'>ach darn</a> darn"));
        string msg = Last(s);
        Assert.That(msg, Does.Not.Contain("darn").IgnoreCase);
        Assert.That(msg, Does.Contain(original ? "**** oh **** \u00E4 ****" : "**** <a href='event:original,oh%20%2A%2A%2A%2A%20%C3%A4'>ach ****</a> ****"));
        Assert.That(s.Browser.SecondText.Say("original,oh%20%2A%2A%2A%2A%20%C3%A4"), Is.EqualTo("oh **** \u00E4"));
    }

    [Test]
    [GameData]
    public void AWordThatHidesALineHidesItInTheOriginalToo()
    {
        var s = Attached(true);
        Words(s);
        s.Browser.OnUserChat(Line("first"));
        s.Browser.OnUserChat(Line("<a href='event:original,v%69le'>nice</a>"));
        Assert.That(Last(s), Does.Contain("first"));
    }

    [Test]
    [GameData]
    public void OnAStockServerTheFilterReadsTheTypedMarkupAsItAlwaysDid()
    {
        var s = Attached(false);
        Words(s);
        s.Browser.OnUserChat(Line(Link));      // the filter passes over what stands in a tag, "20" too
        Assert.That(Last(s), Does.Contain("&lt;a href='event:original,Hello%20there%21'&gt;Hallo da&lt;/a&gt;"));
        s.Browser.OnUserChat(Line("<a href='event:original,d%61rn'>darn</a>"));
        Assert.That(Last(s), Does.Contain("&lt;a href='event:original,d%61rn'&gt;****&lt;/a&gt;"));
    }

    [Test]
    [GameData]
    public void AnItemLinkInTheTranslatedWordsStaysALinkAndNoMarkupIsShown()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("<a href='event:original,Hi'>buy <A HREF=\"event:itemTooltip,1,2\">[Axe]</A> now</a> ok"));
        string msg = Last(s);
        Assert.That(msg, Does.Contain("event:itemTooltip,1,2").And.Contain("[Axe]").And.Contain(" now ok"));
        Assert.That(msg, Does.Not.Contain("original").And.Not.Contain("&lt;"));
    }

    [Test]
    [GameData]
    public void ASmallerSignInTheWordsKeepsTheLink()
    {
        var s = Attached(true);
        s.Browser.OnUserChat(Line("<a href='event:original,Hi'>love <3</a>"));
        Assert.That(Last(s), Does.Contain("<a href='event:original,Hi'>love &lt;3</a>"));
    }

    [Test]
    [GameData]
    public void AnItemLinkInTheOriginalIsItsName()
    {
        var s = Attached(true);
        string args = Uri.EscapeDataString("buy <A HREF=\"event:itemTooltip,1,2\">[Axe]</A> <b>");
        Assert.That(s.Browser.SecondText.Say("original," + args), Is.EqualTo("buy [Axe] &lt;b&gt;"));
    }

    [Test]
    [GameData]
    public void ManyOpenLinksWithoutAnEndAreTextInNoTime()
    {
        var s = Attached(true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        s.Browser.OnUserChat(Line(string.Concat(Enumerable.Repeat("<a href='event:original,Hi'>", 1100))));
        Assert.That(Last(s), Does.Not.Contain("<a href='event:original"));
        Assert.That(clock.ElapsedMilliseconds, Is.LessThan(1500));
    }

    [Test]
    [GameData]
    public void TheHoverTextIsEscapedForTheTooltip()
    {
        var on = Attached(true);
        Assert.That(on.Browser.SecondText.Say("original,%3Ci%3E"), Is.EqualTo("&lt;i&gt;"));
    }
}
