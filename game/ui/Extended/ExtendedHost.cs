using Ms2.Formats.Pack;
using Ms2.Ui.Extended;
using Ms2Godot.Net;

namespace Ms2Godot.Ui;

/// <summary>The game's one <see cref="ExtendedFeatures"/>, over the session's connection and the data folder in use.</summary>
public static class ExtendedHost
{
    public static readonly ExtendedFeatures Features = new()
    {
        Connected = static () => LiveSession.Instance?.ExtendedServer,
        LoggedIn = static () => Ms2.Net.ServerDialects.Current == Ms2.Net.ServerDialect.Extended,
        Data = static f => ExtendedData.Has(PackSet.Shared(Settings.DataDir), f),
    };

    /// <summary>The bag has that server's own tabs (<see cref="ExtendedBag"/>).</summary>
    public static bool MoreTabs => Features.On(ExtendedFeature.BagTabs);

    /// <summary>That server counts the fights and sends them (<see cref="SnapshotMeterBook"/>).</summary>
    public static bool CountsFights => Features.On(ExtendedFeature.SnapshotMeter);

    /// <summary>The data is that server's, connected or not: the pictures are made ahead.</summary>
    public static bool DataCountsFights => ExtendedData.Has(PackSet.Shared(Settings.DataDir), ExtendedFeature.SnapshotMeter);

    static SnapshotMeterChoices meterChoices;
    /// <summary>What the player has chosen for the damage meters, one for the whole computer.</summary>
    public static SnapshotMeterChoices MeterChoices => meterChoices ??= new(CharacterFolder.ForInstall());
    public static void ReloadChoices() => meterChoices?.Reload();

    /// <summary>Whether a menu shows the entry now; true for an entry every client has.</summary>
    public static bool MenuShows(int id) => ExtendedMenu.Shown(ExtendedMenu.Find(id), Features);
    /// <summary>The same by the name in the data's menu table.</summary>
    public static bool MenuShows(string xmlName) => ExtendedMenu.Shown(ExtendedMenu.Find(xmlName), Features);

    /// <summary>The player talks to an npc: true when it is one of that server's own, which is asked for its window instead of a talk.</summary>
    public static bool Talks(int npc, int objectId)
    {
        if (LiveSession.Instance is not { } session || !Features.On(ExtendedFeature.WantedBoard) || WantedBoardTable.Of(PackSet.Shared(Settings.DataDir), GameOptions.StringLanguage).Npc != npc) return false;
        session.Extended.WantedBoard.TalkTo(objectId);
        return true;
    }

    /// <summary>The guild dialog is made: its member list may offer that server's extra order.</summary>
    public static void AttachGuildOrder(Ms2.Ui.Hud.GuildDialogController guild) => GuildLastSeenOrder.Attach(guild, Features);

    /// <summary>The salon is opened: its list gets a search and its figure's face a fighting rest, or neither when the connection has no such feature.</summary>
    public static void AttachSalon(Ms2.Ui.Hud.BeautyShopDialogController salon, Action<bool> face) => SalonExtras.Attach(salon, Features, face);

    /// <summary>The trophy window's controller is made: it gets that server's extra button, there while the connection has the feature.</summary>
    public static void AttachTrophyButtons(Ms2.Ui.Hud.AchieveController achieve) => ClaimAllTrophies.Attach(achieve, Features);

    static TranslatedChat chatText;

    /// <summary>The server translates chat lines for the players, so the option that puts the originals back has a use.</summary>
    public static bool TranslationsOffered => Features.On(ExtendedFeature.TranslatedChat);

    /// <summary>The chat takes the lines of a server that sends them translated, with the original in a link; the player's choice
    /// (<see cref="Settings.ReceiveTranslations"/>) puts the original back, at once for the lines kept.</summary>
    public static void AttachChatText(Ms2.Ui.Hud.MessengerBrowser chat)
    {
        if (chat.SecondText != null) return;
        chatText = TranslatedChat.Attach(chat, Features, static () => !Settings.ReceiveTranslations, static s => global::Godot.GD.Print("chat: " + s));
        Settings.ChatOptionsChanged -= SyncChatText;
        Settings.ChatOptionsChanged += SyncChatText;
    }

    static void SyncChatText() => chatText.Sync();

    /// <summary>The client's pictures that the phone pages of that server's features show, none where the data has no such feature: a
    /// picture that is asked for and missing would take every page back to the desktop's window.</summary>
    public static IEnumerable<string> PhonePictures(UiAssets assets) => Native.WantedBoardCanvas.In(assets) ? PhoneWantedBoardWindow.Pictures : [];
}
