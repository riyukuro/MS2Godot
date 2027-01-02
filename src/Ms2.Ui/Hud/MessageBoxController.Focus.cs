using Ms2.Avm2.Flash;
using Ms2.Ui.Accessibility;

namespace Ms2.Ui.Hud;

/// <summary>A part of a guarded box the keys can stand on: none yet, its first button, its last one or its first check.</summary>
public enum GuardFocus : byte { None, Yes, No, Check }

/// <summary>
/// The keys of a guarded box (<see cref="MessageBoxData.Guarded"/>). It opens with them on nothing, and Enter then is a no. Tab, an arrow
/// or the pad moves them onto a part, and a press counts on the yes or the check only after they stood there as long as the box itself
/// waits. The screen reader's focus keeps to the same.
/// </summary>
public sealed partial class MessageBoxController : IReaderGuard
{
    static bool Weighs(GuardFocus f) => f is GuardFocus.Yes or GuardFocus.Check;

    void SetFocus(GuardFocus f)
    {
        var box = data;
        if (box.Focus == f) return;
        box.Focus = f;
        box.FocusLeft = Weighs(f) ? box.GuardSeconds : 0;
        if (!Weighs(f)) return;
        if (!box.Waiting) guardSeen = false;
        GuardStarted?.Invoke();
    }

    /// <summary>The player took the mouse: the keys stand on nothing again.</summary>
    public void DropFocus()
    {
        if (data is not { Guarded: true } box || box.Focus == GuardFocus.None) return;
        SetFocus(GuardFocus.None);
        if (HasRoot) form.ShowFocus(GuardFocus.None, -1);
    }

    /// <summary>A key of a guarded box; false leaves it to the box as any other's.</summary>
    bool GuardedKey(string key, bool steps)
    {
        var box = data;
        if (key == "enter" && box.EnterAllowed && Weighs(box.Focus))
        {
            if (box.FocusLeft > 0) return true;
            playerInput++;
            try { if (box.Focus == GuardFocus.Yes) form.Key("onEnterKey"); else form.ToggleCheck(0); }
            finally { playerInput--; }
            return true;
        }
        if (!steps || Step(key, box.Focus, box.Check0.Length > 0) is not { } to) return false;
        if (!InputGuarded && to != box.Focus)
        {
            SetFocus(to);
            form.ShowFocus(to, box.EscapeButton);
        }
        return key is not ("up" or "down");       // these scroll a long message as well
    }

    /// <summary>Where a key moves to, null for one that does not move. The check stands above the buttons, the yes left of the no.</summary>
    static GuardFocus? Step(string key, GuardFocus from, bool check) => key switch
    {
        "left" => GuardFocus.Yes,
        "right" => GuardFocus.No,
        "up" => check ? GuardFocus.Check : from,
        "down" => from == GuardFocus.Check ? GuardFocus.No : from,
        "tab" => from switch
        {
            GuardFocus.Yes => GuardFocus.No,
            GuardFocus.Check => GuardFocus.Yes,
            _ => check ? GuardFocus.Check : GuardFocus.Yes,
        },
        "backtab" => from switch
        {
            GuardFocus.No => GuardFocus.Yes,
            GuardFocus.Yes when check => GuardFocus.Check,
            _ => GuardFocus.No,
        },
        _ => null,
    };

    // ---- the screen reader

    bool IReaderGuard.Guards => data is { Guarded: true };
    bool IReaderGuard.Starts(ReaderItem item) => PartOf(item) == GuardFocus.No;
    void IReaderGuard.Focused(ReaderItem item) => SetFocus(PartOf(item));
    bool IReaderGuard.Takes(ReaderItem item)
    {
        if (InputGuarded) return false;
        var part = PartOf(item);
        if (!Weighs(part)) return true;
        if (data.Focus == part) return data.FocusLeft <= 0;
        SetFocus(part);
        return false;
    }

    GuardFocus PartOf(ReaderItem item) =>
        IsPart(item, GuardFocus.Yes) ? GuardFocus.Yes : IsPart(item, GuardFocus.Check) ? GuardFocus.Check : GuardFocus.No;
    bool IsPart(ReaderItem item, GuardFocus f) => form is MessageBoxMovieForm movie && ReferenceEquals(movie.PartOf(f, -1), item.Target);
}
