namespace Ms2.Ui.Hud;

/// <summary>
/// The job page of the character creation: the jobs in the table's order, the one that is looked at, and what a press reports
/// (uicharactercreateselectdialog.cpp: onChangeTab, onClickCreate, onClickPrev). The way on and the way back are taken once.
/// </summary>
public sealed class JobChoiceView : WindowView
{
    public const string ChangeCall = "onChangeTab", CreateCall = "onClickCreate", BackCall = "onClickPrev";
    public Action Moved = static () => { };
    /// <summary>The page takes presses.</summary>
    public Func<bool> Takes = static () => true;

    public IReadOnlyList<CharacterCreateSelectController.Job> Jobs { get; private set; } = [];
    /// <summary>The job that is looked at, -1 for none.</summary>
    public int Chosen { get; private set; } = -1;
    public CharacterCreateSelectController.Job Job => Chosen >= 0 ? Jobs[Chosen] : null;
    /// <summary>The film of the shown job, "" for none.</summary>
    public string Film => Job?.Movie ?? "";
    /// <summary>The page is on its way out: nothing is taken any more.</summary>
    public bool Leaving;

    /// <summary>The stage at the window's own scale.</summary>
    public (double Width, double Height) Stage { get; private set; } = (JobChoiceWindow.StageWidth, JobChoiceWindow.StageHeight);

    public void Fill(IReadOnlyList<CharacterCreateSelectController.Job> jobs, int chosen)
    {
        (Jobs, Chosen, Leaving) = (jobs, chosen, false);
        Moved();
    }

    public void Change(int index)
    {
        if (Chosen == index) return;
        Chosen = index;
        Moved();
    }

    public void SetStage(double width, double height)
    {
        if (Stage == (width, height)) return;
        Stage = (width, height);
        Moved();
    }

    bool Free => !Leaving && Takes();

    /// <summary>A press on a job's tab. The shown one plays neither its music nor its line again.</summary>
    public void Pick(int index)
    {
        if (!Free || index == Chosen || index < 0 || index >= Jobs.Count || !Jobs[index].Enabled) return;
        Tell(ChangeCall, index, Jobs[index].JobCode);
    }

    /// <summary>The next job before or after the shown one that can be chosen (keys and gamepad).</summary>
    public bool Step(int by)
    {
        int n = Jobs.Count, from = Chosen < 0 && by < 0 ? 0 : Chosen;
        for (int k = 1; k <= n; k++)
        {
            int i = ((from + by * k) % n + n) % n;
            if (!Jobs[i].Enabled) continue;
            Pick(i);
            return true;
        }
        return false;
    }

    public bool CanCreate => Job is { Enabled: true };
    public void Create()
    {
        if (Free && CanCreate) Tell(CreateCall, Job.JobCode);
    }

    public void Leave()
    {
        if (Free) Tell(BackCall);
    }
}
