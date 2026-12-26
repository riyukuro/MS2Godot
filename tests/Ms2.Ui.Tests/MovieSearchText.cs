using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Text;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The bank's search field in its movie (needs MS2_DATA).</summary>
[NonParallelizable]   // sets the process-wide tooltip movie
[DataFixture]
public class StoreMovieSearchTests
{
    /// <summary>The movie's search field, its list and the tooltip of a row read no tags in a name a player wrote, also after a
    /// search that found nothing, whose clearing turns the field's html mode on.</summary>
    [Test]
    [GameData]
    public void TheMoviesSearchShowsANameWithTagsAsItWasTyped([Values] bool cleared, [Values] bool cut) =>
        StoreDialogTests.CheckMovieSearch(cleared, cut);
}

/// <summary>What the search field of a movie (AutoCompleteTextInput m_inputSearch, the bag's and the bank's) shows of a name with tags.</summary>
static class MovieSearchText
{
    /// <summary>A name with tags; the long one is cut in its row, which then has a tooltip.</summary>
    public static string Tagged(bool cut) => "<font size='40'>Rex" + (cut ? " the Longest Name of All Pets There Are" : "") + "</font><img src='x'>";

    /// <summary>The name is offered for what is typed; the text field of its row, and the input's after the row was taken with
    /// Enter and after the focus changed, show the typed name; so does the tooltip of a row that is cut. <paramref name="cleared"/>: after a search that found nothing.</summary>
    public static void Check(UiHost h, Func<string, List<string>> matching, Func<string, object[], bool> call, bool cleared, bool cut)
    {
        string tagged = Tagged(cut);
        var input = h.Child("m_inputSearch");
        var field = (AsTextField)h.Get(input, "textField");
        void Tick() { for (int i = 0; i < 3; i++) h.Player.Tick(); }
        void Type(string text)
        {
            field.text = text;
            h.Invoke(field, "dispatchEvent", h.RT.Construct(h.RT.GetClass("flash.events.Event"), new object[] { "change" }));
        }
        // a tag that is read is gone from the field's text
        void Shows(AsTextField f, string text, string what) => Assert.That(f.text, Is.EqualTo(text), what);
        string name = matching(JamoSearchText.Of("rex")).Single();
        Assert.That(name, Does.Contain(tagged));
        if (cleared) call("OnItemSearch", new object[] { "no such item" });
        h.Set(input, "focused", 1);
        Tick();
        // by hand, with a tag that is not finished and one that is
        foreach (string typed in new[] { "<fo", tagged })
        {
            Type(typed);
            Tick();
            Shows(field, typed, "typed");
            Assert.That(Rt.ToString(h.Get(input, "text")), Is.EqualTo(typed), "what the search reads");
            h.Invoke(input, "invalidate");
            h.Invoke(input, "validateNow");
            Shows(field, typed, "typed, drawn again");
        }
        var list = h.GetSlot(input, "_dropdownRef");
        Assert.That(Rt.IsNullish(list), Is.False, "offered");
        h.Invoke(list, "validateNow");
        Tick();
        var row = h.Invoke(list, "getRendererAt", 0u, 0);
        var rowField = (AsTextField)h.Get(row, "textField");
        string shown = rowField.text;
        Assert.That(shown, Is.EqualTo(name), "the row");
        var tips = new Tips();
        UiHost.Tooltips = tips;   // parallel-ok: both fixtures that call this are [NonParallelizable]
        try
        {
            var at = ((AsDisplayObject)row).GetBounds(null);
            h.Player.MouseMove(at.X + at.W * 0.5, at.Y + at.H * 0.5);
            Tick();
        }
        finally { UiHost.Tooltips = null; }   // parallel-ok: both fixtures that call this are [NonParallelizable]
        Assert.That(tips.Texts, cut ? Is.Not.Empty.And.All.EqualTo(PlayerText.Escape(name)) : Is.Empty, "the tooltip of a row that is cut reads html");
        h.Set(list, "selectedIndex", 0);
        h.Invoke(input, "processEnterKey");
        Tick();
        Shows(field, name, "taken with Enter");
        h.Set(input, "focused", 0);
        h.Invoke(input, "invalidate");
        h.Invoke(input, "validateNow");
        Shows(field, name, "the focus gone");
        Assert.That(Rt.ToString(h.Get(input, "text")), Is.EqualTo(name));
    }

    /// <summary>The texts of the tooltips a movie asks for.</summary>
    sealed class Tips : ITooltipMovie
    {
        public readonly List<string> Texts = new();
        public void Call(string method, object[] args)
        {
            if (method == "createTooltip") Texts.Add(((IReadOnlyDictionary<string, object>)args[1])["text"] as string);
        }
    }
}
