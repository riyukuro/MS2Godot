namespace Ms2.Ui.Hud;

/// <summary>What is written on an invitation.</summary>
public readonly record struct WeddingCardText(string Words, string Groom, string Bride, string Hall, string Date);

/// <summary>What the wedding invitation shows, on the desktop and on the phone: the card, and who gets one.</summary>
public sealed class WeddingInvitationView : WindowView
{
    public const string Title = "$s_wedding_invitation_title", HallLabel = "$s_wedding_invitation_hall", DateLabel = "$s_wedding_invitation_date",
        AddLabel = "$s_wedding_invitation_add", NamesLabel = "$s_ms2godot_wedding_by_name", SendLabel = "$s_wedding_invitation_send";

    public Action Moved = static () => { };
    /// <summary>The list of people who may be picked opens, or closes again.</summary>
    public Action PopupAsked = static () => { };
    public Action SendAsked = static () => { };
    /// <summary>The invitations are sent and not answered yet.</summary>
    public Func<bool> Waits = static () => false;

    public WeddingCardText Card { get; private set; } = new("", "", "", "", "");
    /// <summary>The names of those who get one, in one line.</summary>
    public string Receivers { get; private set; } = "";
    public int Count { get; private set; }

    public void Show(WeddingCardText card)
    {
        Card = card;
        Moved();
    }

    public void Receive(string names, int count)
    {
        Receivers = names;
        Count = count;
        Moved();
    }

    public void Send()
    {
        if (!Waits()) SendAsked();
    }
}
