using Ms2.Formats.Text;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>ArgumentFormat, the server string id formatter (Unk_TextFormat FUN_14083ff40), and CommonStringIds.</summary>
public class ArgumentFormatTests
{
    [Test]
    public void PlainArguments() =>
        Assert.That(ArgumentFormat.Format("{0} met {1}, {0} again", new[] { "A", "B" }), Is.EqualTo("A met B, A again"));

    [Test]
    public void FormattedArguments()
    {
        Assert.That(ArgumentFormat.Format("[{0:02d}:{1:02d}]", new[] { "7", "5" }), Is.EqualTo("[07:05]"));
        Assert.That(ArgumentFormat.Format("{0:.2f}%", new[] { "3.14159" }), Is.EqualTo("3.14%"));
        Assert.That(ArgumentFormat.Format("{0:d}", new[] { "12abc" }), Is.EqualTo("12"));     // _atoi64 reads the leading digits
        Assert.That(ArgumentFormat.Format("{0:x}", new[] { "255" }), Is.EqualTo("ff"));
    }

    [Test]
    public void LongerTagIsLeft() =>
        Assert.That(ArgumentFormat.Apply("{10} {1}", 1, "x"), Is.EqualTo("{10} x"));

    [Test]
    public void MissingArgumentStays() =>
        Assert.That(ArgumentFormat.Format("{0} {1}", new[] { "a" }), Is.EqualTo("a {1}"));

    [Test]
    public void CommonIds()
    {
        Assert.That(CommonStringIds.Key(0xa9), Is.EqualTo("s_timeevent_notice_chat"));
        Assert.That(CommonStringIds.Key(-1), Is.Null);
        Assert.That(CommonStringIds.Key(100000), Is.Null);
    }

    /// <summary>A key is the same string each time, and the first look makes one key, not the thousands beside it.</summary>
    [Test]
    public void AKeyIsMadeWhenItIsAskedFor()
    {
        var few = new NumberedKeys(() => "  s_a -\n\ts_bc  "u8);
        Assert.That(few.Count, Is.EqualTo(3));
        Assert.That(new[] { few.Key(0), few.Key(1), few.Key(2), few.Key(3), few.Key(-1) }, Is.EqualTo(new[] { "s_a", null, "s_bc", null, null }));
        Assert.That(few.Key(2), Is.SameAs(few.Key(2)));

        int id = 1000;
        CommonStringIds.Key(id);
        Assert.That(Alloc.Least(() => CommonStringIds.Key(++id)), Is.LessThan(300));
    }

    /// <summary>The numbers are the client's: the last id of each build's table, and where the two drift apart.</summary>
    [Test]
    public void BothTablesKeepTheirNumbers()
    {
        Assert.That(CommonStringIds.Key(3425), Is.EqualTo("s_pc_info_name_shield"));
        Assert.That(CommonStringIds.Key(3426), Is.Null);
        Assert.That(Gms2CommonStringIds.Key(3441), Is.EqualTo("s_itemgacha_dialog_gacha_type_special"));
        Assert.That(Gms2CommonStringIds.Key(3442), Is.Null);
        Assert.That(CommonStringIds.Key(74), Is.EqualTo("s_err_shop_expired"));
        Assert.That(Gms2CommonStringIds.Key(74), Is.Not.EqualTo("s_err_shop_expired").And.Not.Null);
    }
}
