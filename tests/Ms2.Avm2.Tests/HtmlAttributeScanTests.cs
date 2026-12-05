using System.Text.RegularExpressions;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// HtmlText's attribute scan finds the value the Regex it replaced found (the name in any case and not inside a longer
/// word, white space around '=', a "quoted" or 'quoted' value, else the run up to white space, '>' or '/'), for every
/// attribute name the parser asks for, over tags with the shapes the game's htmls and odd markup have.
/// </summary>
public class HtmlAttributeScanTests
{
    static readonly string[] Names =
    {
        "href", "color", "size", "align", "indent", "blockindent", "leading", "leftmargin", "rightmargin", "tabstops",
        "width", "height", "src", "id", "vspace", "hspace",
    };

    static readonly string[] Tags =
    {
        " color='#FFD200'>", " COLOR=\"#ff5ad35f\" size='14'>", " size = 12 color=#fff>", " fontsize='9' size='13'>",
        " Src='export_common_icon_meso_h21' vspace='-6'/>", " src=\"a b\" width=20 height='16' hspace=2 id=x/>",
        " align='center'>", " align=right>", " ALIGN = \"justify\" >", " href='event:1' target='_self'>", " href=\"\">",
        " href=>", " href= >", " color=\"#ff0000>", " color='#00ff00 size=4>", " size=\"3' color='#123456'>",
        " leftmargin='4' rightmargin='6' indent='-2' blockindent='3' leading='2' tabstops='10,20,30'>",
        " xsize='1' size='2'>", " _size='1' size='3'>", " size2='1' size='4'>", " é size='5'>", " ésize='6' size='7'>",
        " size\t=\r\n'8'>", " size", " size=", " size='", "", " id=a/b>", " id='a>b'>", " vspace=-6/>",
        " size='1' size='2'>", " sizesize='3' size='9'>",
    };

    static string ByRegex(string attrs, string name)
    {
        var m = Regex.Match(attrs, "\\b" + name + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>/]+))", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
    }

    [Test]
    public void ScanFindsWhatTheRegexFound()
    {
        foreach (var tag in Tags)
            foreach (var name in Names)
                Assert.That(HtmlText.Attribute(tag, name), Is.EqualTo(ByRegex(tag, name)), $"{name} in [{tag}]");
    }
}
