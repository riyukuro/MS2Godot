using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>The quest tables' object words agree with the client's link words (Rw_ExternalWeb @0x1416ff670, Rw_Maview @0x1416ff420).</summary>
public class ReservedWordsLinkTests
{
    [Test]
    public void LinkWordsFormatLikeTheClient()
    {
        var rw = new ReservedWords();
        Assert.That(rw.ReplaceObjectWords("$externalWeb:label,http://host/p,1e90ff$"),
            Is.EqualTo("<font color='#1e90ff'><a href ='event:externalWeb,http://host/p'><u>label</u></a></font></font>"));
        Assert.That(rw.ReplaceObjectWords("$maview:label,http://maview.nexon.com/a$"),
            Is.EqualTo("<a href ='event:webPage,maview:/a'><u>label</u></a></font>"));
        Assert.That(rw.ReplaceObjectWords("x$externalWeb:one$y"), Is.EqualTo("xy"));
    }
}
