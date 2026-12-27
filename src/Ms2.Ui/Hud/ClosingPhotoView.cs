using System;
using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>What the closing photo shows of a member.</summary>
/// <param name="Rank">The letter at the card's corner, below 0 for none.</param>
/// <param name="CanAsk">Neither this character nor a friend: the card has the add friend button.</param>
/// <param name="Asked">The request went out: the button is there but off.</param>
/// <param name="Avatar">The member's figure stands in the card.</param>
public readonly record struct ClosingPhotoCard(string Name, int Job, int Rank, string Text, bool CanAsk, bool Asked, bool Avatar);

/// <summary>What stands between <see cref="DungeonClosingPhotoDialogController"/> and the photo the engine draws.</summary>
public sealed class ClosingPhotoView : WindowView
{
    public ClosingPhotoCard[] Cards { get; private set; } = [];
    /// <summary>The stage of the dialogs, which the ground covers.</summary>
    public (double Width, double Height) Stage { get; private set; } = (ClosingPhotoLayout.Width, ClosingPhotoLayout.Height);
    /// <summary>The members, a name, or the stage changed.</summary>
    public Action Changed = static () => { };

    public void Show(ClosingPhotoCard[] cards)
    {
        Cards = cards;
        Changed();
    }

    /// <summary>The request to be friends with a member went out.</summary>
    public void Asked(int index)
    {
        if ((uint)index >= (uint)Cards.Length) return;
        Cards[index] = Cards[index] with { Asked = true };
        Changed();
    }

    public void AddFriend(int index) => Tell("onAddFriend", index + 1);

    /// <summary>The photo stands in the middle of the stage, its ground covers all of it.</summary>
    public bool Fit(UiHost host, double stageW, double stageH)
    {
        if (Stage != (stageW, stageH))
        {
            Stage = (stageW, stageH);
            Changed();
        }
        return Align(host, stageW, stageH);
    }
}
