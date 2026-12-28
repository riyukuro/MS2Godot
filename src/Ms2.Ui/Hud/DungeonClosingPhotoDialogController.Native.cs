using System;
using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>The same dialog with the engine's drawing (<see cref="ClosingPhotoBoard"/>) in place of the movie.</summary>
public sealed partial class DungeonClosingPhotoDialogController
{
    /// <summary>What the engine draws, null while the movie does.</summary>
    public ClosingPhotoView Native { get; set; }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Fit(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    /// <summary>The photo has nothing to drag it by: on a stage lower than itself it stays in the middle, as the movie does, and is not
    /// moved down to show a title bar.</summary>
    protected override bool HasDragBar => Native == null && base.HasDragBar;

    /// <summary>The cards of the members shown. A member's <see cref="ClosingEntry.Clip"/> says only that they are: the request to be friends asks for it.</summary>
    void ShowNative()
    {
        var cards = new ClosingPhotoCard[Shown];
        for (int i = 0; i < Shown; i++)
        {
            var e = Window.Entries[i];
            e.Clip = Native;
            bool filled = e.Avatar != null && e.Actor != null;
            cards[i] = new(filled ? ShownName(e.Actor.Name) : "", filled ? e.Actor.SubJob : -1, filled ? e.Rank : -1, filled ? e.Text : "",
                Window.CanAddFriend(e), e.Asked, e.Avatar != null);
        }
        Native.Show(cards);
    }
}
