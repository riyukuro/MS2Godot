using System.Text;
using Ms2.Formats.Text;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class RecentStringsTests
{
    static readonly string Long = new('x', 65);

    [Test]
    public void A_text_that_comes_again_is_the_same_string()
    {
        foreach (var text in new[] { "script", "1", "\uC774\uBCA4\uD2B8", new string('y', 64), "\u00e9" })
        {
            var first = RecentStrings.Of(Encoding.UTF8.GetBytes(text));
            Assert.That(first, Is.EqualTo(text));
            Assert.That(RecentStrings.Of(Encoding.UTF8.GetBytes(text)), Is.SameAs(first));
            Assert.That(RecentStrings.Of(text.AsSpan()), Is.SameAs(first));
            Assert.That(RecentStrings.Of(new string(text.AsSpan())), Is.SameAs(first));
        }
        Assert.That(RecentStrings.Of(Encoding.UTF8.GetBytes(Long)), Is.EqualTo(Long));
        Assert.That(RecentStrings.Of(ReadOnlySpan<byte>.Empty), Is.EqualTo(""));
        Assert.That(RecentStrings.Of((string)null), Is.Null);
    }

    [Test]
    public void Every_text_comes_out_as_it_went_in()
    {
        var random = new Random(5);
        for (int i = 0; i < 20000; i++)
        {
            // any bytes, damaged ones too: as the plain decoder
            var bytes = new byte[random.Next(0, 70)];
            random.NextBytes(bytes);
            if (i % 2 == 0) for (int k = 0; k < bytes.Length; k++) bytes[k] = (byte)(97 + bytes[k] % 3);
            Assert.That(RecentStrings.Of(bytes), Is.EqualTo(Encoding.UTF8.GetString(bytes)));
        }
    }

    [Test]
    public void A_table_gives_one_string_for_a_value_of_many_rows()
    {
        using var x = TableXml.Read(Encoding.UTF8.GetBytes("<ms2><a kind=\"script\"/><a kind=\"script\"/></ms2>"));
        var kinds = new List<string>();
        foreach (var a in x.Root.Elements("a")) kinds.Add(a["kind"]);
        Assert.That(kinds[1], Is.SameAs(kinds[0]));
    }
}
