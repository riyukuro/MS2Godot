namespace Ms2.Ui.Hud;

/// <summary>The notice at the character list: one picture with its words on it, a way to the creation, and a way out. Either is taken once.</summary>
public sealed class LoginNoticeView : WindowView
{
    /// <summary>What the two buttons say to the controller.</summary>
    public const string CreateCall = "onClickCreate", CloseCall = "onCloseDialog";
    bool gone;

    public void Create() => Once(CreateCall);
    public void Leave() => Once(CloseCall);
    void Once(string call)
    {
        if (gone) return;
        gone = true;
        Tell(call);
    }
}
