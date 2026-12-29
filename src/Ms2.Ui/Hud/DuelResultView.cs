namespace Ms2.Ui.Hud;

/// <summary>One of the two who fought: whether it won, whether it is the player, the rounds it won, its name, its points and its picture.</summary>
public sealed record DuelSideView(bool Won, bool Own, int Score, string Name, string Rating, string Picture);

/// <summary>What the window of a ranked fight's end shows.</summary>
public sealed class DuelResultView : WindowView
{
    public const string TitleKey = "$s_rank_pvp_result_title", RatingKey = "$s_rank_pvp_result_rating", CloseKey = "$s_common_close";
    public Action Moved = static () => { };
    public Action Leave = static () => { };

    /// <summary>The left and the right one; null before a result came.</summary>
    public DuelSideView Left { get; private set; }
    public DuelSideView Right { get; private set; }
    public DuelSideView Side(int side) => side == 0 ? Left : Right;
    public string Reward { get; private set; } = "";
    public string RewardIcon { get; private set; } = "";

    public void ShowSides(DuelSideView left, DuelSideView right) { if (left == Left && right == Right) return; (Left, Right) = (left, right); Moved(); }
    public void ShowReward(string text, string icon) { (Reward, RewardIcon) = (text, icon); Moved(); }
}
