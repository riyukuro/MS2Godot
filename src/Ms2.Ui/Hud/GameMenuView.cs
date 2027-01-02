using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>One entry the game menu's controller gives to what draws it.</summary>
/// <param name="Name">The entry's name (with "_event" while its mark says so); also the picture it starts with.</param>
/// <param name="Row">The row from the bottom and <paramref name="Col"/> the column from the left; of a top entry only.</param>
/// <param name="Enabled">The kept state, null when none is kept (the entry is on).</param>
/// <param name="Caption">The text under a top entry's picture or beside a row's; empty for none.</param>
public readonly record struct GameMenuRow(string Name, int Row, int Col, bool? Enabled, string Caption);

/// <summary>A top entry's button. The names are entries': the top entry's own or one of its rows'.</summary>
public interface IGameMenuButton
{
    void SetNotifyCount(string name, int count);
    void SetNotifyNew(string name, bool on);
    void SetNotifyUp(string name, bool on);
    void SetNotifyRedCircle(string name, bool on);
    void SetEventPopup(string name, string text);
    void SetMenuEnable(string name, bool on);
    void SetFace(string face);
    /// <summary>Marks the button as the one whose window is open.</summary>
    void SetFocused(bool on);
    bool Enabled { get; }
    bool Expanded { get; }
}

/// <summary>What draws the game menu: the movie or the engine.</summary>
public interface IGameMenuView
{
    void Clear();
    /// <summary>The entries it has are the ones asked for again: each goes back to what <see cref="Add"/> made it, on and without a mark,
    /// at the place it has now, and the open list closes. False for a view that has to make them new.</summary>
    bool Renew() => false;
    /// <summary>Adds a top entry; <paramref name="rows"/> is null for one without a list.</summary>
    void Add(in GameMenuRow entry, IReadOnlyList<GameMenuRow> rows);
    /// <summary>All entries are there: the captions take the size they share.</summary>
    void Added();
    /// <summary>The button of the top entry of that name, null without one.</summary>
    IGameMenuButton Button(string name);
    /// <summary>Another caption for a row, shown the next time its list opens.</summary>
    void SetCaption(string name, string caption);
    void SetPetInfo(bool shown, int attackType, int auto);
    void SetPetAttack(int state);
    void SetQuest(bool any, bool epic);
}

/// <summary>A game menu drawn by the engine: also the object the HUD places.</summary>
public interface INativeGameMenu : IGameMenuView
{
    AsObject Open(UiHost host);
    /// <summary>The size the menu is put in its corner by.</summary>
    (int Width, int Height) Size { get; }
}

/// <summary>The size the captions under the entries share.</summary>
public static class GameMenuCaptions
{
    /// <summary>The smallest caption size <see cref="Fit"/> gives.</summary>
    public const double Least = 9;
    /// <summary>The smallest size of a caption alone, whose word does not fit its line at <see cref="Least"/> either.</summary>
    public const double LeastAlone = 6;

    /// <summary>
    /// Ours: a caption stands in a 56 px two-line field at 13 px made for the kr captions. A word wider than the line is broken
    /// inside the word, as the client's formatter does it (ParagraphFormatter::CheckWordWrap @0x14260e120 ends the line at the
    /// overflowing char when the line has no break point), so an English caption shows "Characte / r". When a caption's longest word
    /// does not fit its line, every caption takes the largest size that word fits in (not under <see cref="Least"/>), so the bar keeps
    /// one caption size; captions that fit (the kr ones) keep the movie's size. A word is what the formatter breaks nowhere inside
    /// (<see cref="WordWrapRules"/>, IsLineBreakOpportunityAt with WWT_All): Hangul wraps by words, kana and kanji break between
    /// characters.
    /// </summary>
    /// <param name="width">The width of a word at a size.</param>
    /// <param name="least">The size it stops at.</param>
    public static double Fit(string caption, double size, double line, Func<double, string, double> width, double least = Least)
    {
        double fit = size;
        foreach (var word in WordWrapRules.Unbreakable(caption))
        {
            double w = size;
            while (w > least && width(w, word) > line) w--;
            fit = Math.Min(fit, w);
        }
        return fit;
    }

    /// <summary>Whether a caption at the shared size stops wrapping: one word fits the line by the font's advances (what the client's
    /// formatter measures), and the drawn layout, shaped at its raster size with whole-pixel advances, would otherwise still break the
    /// widest one ("Communit / y").</summary>
    public static bool OneWord(string caption) => !WordWrapRules.Unbreakable(caption).Skip(1).Any();
}

/// <summary>The game menu as the client's movie draws it.</summary>
public sealed class GameMenuMovie : IGameMenuView
{
    readonly UiHost host;
    public UiHost Host => host;
    /// <summary>The rows' objects in the movie, by name.</summary>
    readonly Dictionary<string, AsObject> rows = new();

    public GameMenuMovie(UiHost host) => this.host = host;

    public void Clear() { rows.Clear(); host.Invoke("clearMenu"); }

    public void Add(in GameMenuRow entry, IReadOnlyList<GameMenuRow> children)
    {
        var obj = new List<(string, object)> { ("row", entry.Row), ("col", entry.Col) };
        Fields(obj, entry);
        if (children != null)
        {
            var dp = host.RT.Construct(host.RT.GetClass("scaleform.clik.data.DataProvider"), Array.Empty<object>());
            foreach (var child in children)
            {
                var co = new List<(string, object)>();
                Fields(co, child);
                var row = host.Obj(co.ToArray());
                rows[child.Name] = row;
                host.Invoke(dp, "push", row);
            }
            obj.Add(("child", dp));
        }
        host.Invoke("addMenuEntity", host.Obj(obj.ToArray()));
    }

    static void Fields(List<(string, object)> obj, in GameMenuRow row)
    {
        obj.Add(("name", row.Name));
        obj.Add(("layerName", row.Name));
        obj.Add(("isBig", 0));                         // m_28: RegisterDefs sets it on no entry
        if (row.Enabled is { } on) obj.Add(("enabled", on ? 1 : 0));
        obj.Add(("tooltipName", row.Caption));
    }

    /// <summary>The movie's UIGameMenuDialog.setMenuTag put each caption into its entry's "tag": they take the size of
    /// <see cref="GameMenuCaptions.Fit"/>.</summary>
    public void Added()
    {
        if (host.Child("m_menus") is not AsContainer menus) return;
        var tags = new List<AsTextField>();
        double size = 0, fit = double.MaxValue;
        foreach (var entry in menus.Children)
        {
            if (entry is not AsContainer c) continue;
            AsTextField tag = null;
            foreach (var o in c.Children)
                if (o is AsTextField t && t.InstanceName == "tag") { tag = t; break; }
            if (tag == null) continue;
            tags.Add(tag);
            string text = tag.text;
            if (text.Length == 0 || host.Invoke(tag, "getTextFormat") is not AsTextFormat f || f.size is null) continue;
            string font = f.font is null ? null : Rt.ToString(f.font);
            double s = Rt.ToNumber(f.size);
            size = Math.Max(size, s);
            fit = Math.Min(fit, GameMenuCaptions.Fit(text, s, tag.width - 4, (w, word) => TextMeasure.Width(font, w, word)));
        }
        if (fit >= size) return;
        var format = host.RT.Construct(host.RT.GetClass("flash.text.TextFormat"), new object[] { null, fit });
        foreach (var tag in tags)
        {
            host.Invoke(tag, "setTextFormat", format);
            if (GameMenuCaptions.OneWord(tag.text)) tag.wordWrap = false;
        }
    }

    /// <summary>FindMenuItem @0x14193b180: m_menus' entry of that name, its m_button (the SystemDropdown).</summary>
    public IGameMenuButton Button(string name)
    {
        if (host.Child("m_menus") is not AsObject menus) return null;
        var entry = host.Invoke(menus, "getChildByName", name);
        return !Rt.IsNullish(entry) && host.Invoke(entry, "getChildByName", "m_button") is AsObject b ? new MovieButton(host, b) : null;
    }

    public void SetCaption(string name, string caption)
    {
        if (rows.TryGetValue(name, out var row)) host.Set(row, "tooltipName", caption);
    }

    public void SetPetInfo(bool shown, int attackType, int auto) => host.Invoke("initPetInfo", shown, attackType, auto);
    public void SetPetAttack(int state) => host.Invoke("setPetAttackState", state);
    public void SetQuest(bool any, bool epic) => host.Invoke("setQuest", any, epic);

    sealed class MovieButton(UiHost host, AsObject b) : IGameMenuButton
    {
        public void SetNotifyCount(string name, int count) => host.Invoke(b, "setNotifyCount", name, count);
        public void SetNotifyNew(string name, bool on) => host.Invoke(b, "setNotifyNew", name, on ? 1 : 0);
        public void SetNotifyUp(string name, bool on) => host.Invoke(b, "setNotifyUp", name, on ? 1 : 0);
        public void SetNotifyRedCircle(string name, bool on)
        {
            if (host.Has(b, "setNotifyRedCircle")) host.Invoke(b, "setNotifyRedCircle", name, on);
        }
        public void SetEventPopup(string name, string text) => host.Invoke(b, "setEventPopup", name, text);
        public void SetMenuEnable(string name, bool on) => host.Invoke(b, "setMenuEnable", name, on);
        public void SetFace(string face) => host.Set(b, "layerName", face);
        public void SetFocused(bool on)
        {
            host.Set(b, "focused", on ? 1 : 0);
            if (!on && host.Player?.Stage is { } stage) host.Set(stage, "focus", null);
            host.Set(b, "selected", on);
        }
        public bool Enabled => Rt.ToBoolean(host.Get(b, "enabled"));
        public bool Expanded => Rt.ToBoolean(host.Invoke(b, "isExpand"));
    }
}
