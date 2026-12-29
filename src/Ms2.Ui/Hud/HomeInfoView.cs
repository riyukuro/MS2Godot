namespace Ms2.Ui.Hud;

/// <summary>What the home's info panel shows (<see cref="HomeInfoDialogController"/>): the house's words and services, the money for
/// building and who may build. The panel stays on the screen, so everything it shows is told anew only when it is another one.</summary>
public sealed class HomeInfoView : WindowView
{
    public enum Call { Bank, Doctor }

    public Action Moved = static () => { };

    /// <summary>All the panel has to say at once.</summary>
    public sealed record Words
    {
        public HomeInfoDialogController.Form Form { get; init; }
        /// <summary>The house is the player's own.</summary>
        public bool Own { get; init; }
        public string Channel { get; init; } = "";
        public string Address { get; init; } = "";
        public string Score { get; init; } = "";
        public string Notice { get; init; } = "";
        public bool Book { get; init; }
        public bool Vote { get; init; }
        /// <summary>The part with the money and the helpers shows.</summary>
        public bool Build { get; init; }
        public bool RedMerat { get; init; }
        public string Meso { get; init; } = "";
        public string Merat { get; init; } = "";
        /// <summary>The previewed blueprint.</summary>
        public (string Name, string Creator, string Area, string Height) Preview { get; init; } = ("", "", "", "");
    }

    public Words Now { get; private set; } = new();
    public IReadOnlyList<string> Helpers { get; private set; } = [];
    /// <summary>Only the title strip shows.</summary>
    public bool Folded { get; private set; }

    public void Show(Words now, IReadOnlyList<string> helpers)
    {
        bool same = helpers.SequenceEqual(Helpers);
        if (same && now == Now) return;
        Now = now;
        if (!same) Helpers = helpers;
        Moved();
    }

    public void Fold(bool on)
    {
        if (on == Folded) return;
        Folded = on;
        Moved();
    }

    // ---- the time until the bank and the doctor can be called again, in seconds

    readonly (float Remain, float Total)[] waits = new (float, float)[2];
    public Action WaitsAgain = static () => { };
    public (float Remain, float Total) WaitOf(Call which) => waits[(int)which];
    public void SetWait(Call which, float remain, float total)
    {
        waits[(int)which] = remain > 0 ? (remain, Math.Max(remain, total)) : default;
        WaitsAgain();
    }
    public bool Waits => waits[0].Remain > 0 || waits[1].Remain > 0;

    /// <summary>Whether a clock or its text went on by a step.</summary>
    public bool Pass(float dt)
    {
        bool step = false;
        for (int i = 0; i < waits.Length; i++)
        {
            var (before, total) = waits[i];
            if (before <= 0) continue;
            float now = Math.Max(0, before - dt);
            waits[i] = now > 0 ? (now, total) : default;
            step |= now <= 0 || BagWindow.CooldownStep(now, total) != BagWindow.CooldownStep(before, total) || BagWindow.TextStep(now) != BagWindow.TextStep(before);
        }
        return step;
    }

    // ---- what is pressed

    public void Toggle() => Tell("OnTogglePanel");
    public void Edit() => Tell("OnNoticeModify");
    public void TellAuthority() => Tell("OnReport");
    public void Vote() => Tell("OnRecommend");
    public void CallFor(Call which) => Tell(which == Call.Bank ? "OnBank" : "OnDoctor");
    public void OpenBook() => Tell("OnVisitorsBook");
    public void Leave() => Tell("OnHomeLeave");
    public void SetBudget() => Tell("OnBalance");
    public void Remove(int helper) { if (helper >= 0 && helper < Helpers.Count) Tell("OnRemoveUser", Helpers[helper]); }
}
