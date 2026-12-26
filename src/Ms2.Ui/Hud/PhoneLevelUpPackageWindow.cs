using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The level up package laid out for fingers: the rewards of the levels left, what the chosen level's box holds right. What it shows and
/// what a tap does is <see cref="LevelUpPackageView"/>'s, as for the window with a mouse.
/// </summary>
public sealed class PhoneLevelUpPackageWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double PathWidth = 1100;
    public const string TitlePicture = "component_v1#export_common_mainmanu@420";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea path, box;
    public PhoneArea List => path;
    public LevelUpPackageView View { get; } = new();
    public override WindowView Shown => View;

    public PhoneLevelUpPackageWindow(PhoneKit kit) : base(kit)
    {
        int left = M.S(PathWidth);
        path = AddArea("rewards", Inside.X, left, true);
        box = AddArea("box", Inside.X + left + M.Gap, Inside.W - left - M.Gap, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_levelup_package_title"), TitlePicture); MarkAll(); }

    bool placed;
    int shown;
    void Changes(PackageChange what)
    {
        if ((what & PackageChange.Path) != 0) Mark(path);
        if ((what & PackageChange.Box) == 0) return;
        if (shown != View.Chosen) { shown = View.Chosen; box.List.Scroll.Jump(0); if (PopupName != null) ClosePopup(); }
        Mark(box);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == box) { BuildBox(); return; }
        if (area != path) return;
        BuildPath(path, path.Box.Less(M.Gap), View.Path, View.CanTake, View.PickReward, T("$s_levelup_guide_receive_reward"), View.PickLevel, View.IsChosen, T("$s_levelup_guide_1lv"));
        if (placed || View.Path.Count == 0) return;
        placed = true;
        ShowNext(path, View.Path, 1);
    }

    void BuildBox()
    {
        var content = ContentOf(box);
        int g = M.Gap, head = View.BoxTitle.Length > 0 ? M.S(90) : 0, slot = Math.Max(M.S(150), M.Tap);
        if (head > 0) box.Parts.Add(Kit.Text("title", PhoneMarkup.Text(View.BoxTitle), M.S(44), PhoneKit.Gold, content.X + g, content.Y + head / 2, width: content.W - 2 * g));
        if (View.Items.Count == 0 && ChosenItem() is { } item && View.TipOf(item) is IReadOnlyDictionary<string, object> tip)
        {
            // a box that does not say what is in it tells what it is itself
            Sheet.Clear();
            box.List.Clear();
            ItemSheet.Fill(Sheet, tip, "", "");
            int at = box.Parts.Count, top = content.Y + head;
            SheetHead(box, Sheet, new PhoneRect(content.X, top, content.W, M.Foot));
            box.Parts[at].Shows = item;
            box.Parts[at].Slot = 0;
            SheetLines(box, Sheet, new PhoneRect(content.X, top + M.Foot + g, content.W, FootTop - top - g));
            return;
        }
        BuildItems(box, new PhoneRect(content.X, content.Y + head, content.W, FootTop + M.Foot - content.Y - head), View.Items, slot);
    }

    ItemInfoSlot ChosenItem()
    {
        for (int i = 0; i < View.Path.Count; i++) if (View.Path[i].Goal == View.Chosen) return View.Path[i].Reward;
        return null;
    }
}
