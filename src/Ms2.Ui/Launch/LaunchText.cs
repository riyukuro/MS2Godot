using Ms2.Formats.World;

namespace Ms2.Ui.Launch;

/// <summary>
/// The texts of the page before the login, by their keys. Where the client's own tables have the word (<see cref="Client"/>) its key is
/// used; the rest, and the words that the tables of a language lack or keep in English, are ours (<see cref="GameStrings.OwnFlashText"/>). Without a data
/// folder there are no tables, and the page shows the English of here.
/// </summary>
public static class LaunchText
{
    public const string Title = "$s_serverlist_selectserver", Options = "$s_serverlist_option", Quit = "$s_serverlist_exit",
        Edit = "$s_maid_btn_edit", Remove = "$s_mail_delete", Refresh = "$s_blackmarket_btn_refresh", Cancel = "$s_common_cancel",
        Ok = "$s_common_confirm", Save = "$s_common_save", Yes = "$s_common_yes", No = "$s_common_no", Name = "$s_blueprint_create_dialog_name",
        Close = "$s_common_close";

    /// <summary>The English of the client's keys, for a page without the client's tables.</summary>
    static readonly Dictionary<string, string> Client = new()
    {
        [Title] = "Select Server", [Options] = "Options", [Quit] = "Quit", [Edit] = "Edit", [Remove] = "Delete", [Refresh] = "Refresh",
        [Cancel] = "Cancel", [Ok] = "OK", [Save] = "Save", [Yes] = "Yes", [No] = "No", [Name] = "Name", [Close] = "Close",
    };

    const string P = "$s_ms2godot_server_";
    public const string Connect = P + "connect", Single = P + "single", Add = P + "add", AddTitle = P + "add_title", EditTitle = P + "edit_title",
        Address = P + "address", AddressHint = P + "address_hint", Game = P + "game", Signal = P + "signal", Korean = P + "korean", Global = P + "global", Chinese = P + "chinese",
        Checking = P + "checking", Up = P + "up", Down = P + "down", Ms = P + "ms", LastPlayed = P + "last", Empty = P + "empty", EmptyHint = P + "empty_hint",
        AskRemove = P + "ask_remove", AskQuit = P + "ask_quit", AskDown = P + "ask_down", Streamer = P + "streamer", NoName = P + "no_name", NoAddress = P + "no_address",
        OneColon = P + "one_colon", NoHost = P + "no_host", HostSpaces = P + "host_spaces", BadPort = P + "bad_port", Gone = P + "gone",
        NotSaved = P + "not_saved", NotRead = P + "not_read", Choose = P + "choose",
        Files = P + "files", FilesDefault = P + "files_default", FilesPick = P + "files_pick", FilesOwn = P + "files_own", FilesHint = P + "files_hint",
        FilesChecking = P + "files_checking", FilesOf = P + "files_of", FilesNone = P + "files_none", FilesBeside = P + "files_beside", FilesInstead = P + "files_instead", FilesGone = P + "files_gone", FilesNoXml = P + "files_no_xml",
        FilesNoModel = P + "files_no_model", FilesPart = P + "files_part", FilesUnread = P + "files_unread", FilesChinese = P + "files_chinese", AskGlobal = P + "ask_global", AskKorean = P + "ask_korean", AskChinese = P + "ask_chinese",
        Web = P + "web", WebKnown = P + "web_known", WebForget = P + "web_forget", WebGoes = P + "web_goes",
        Pack = P + "pack", PackGoes = P + "pack_goes", PackRefused = P + "pack_refused", PackAsks = P + "pack_asks", PackAskAgain = P + "pack_ask_again",
        PackNeeded = P + "pack_needed", PackOffered = P + "pack_offered", PackChanged = P + "pack_changed", PackSize = P + "pack_size", PackWhat = P + "pack_what",
        PackMobile = P + "pack_mobile", PackLoad = P + "pack_load", PackWithout = P + "pack_without", PackTry = P + "pack_try",
        PackLooking = P + "pack_looking", PackLoading = P + "pack_loading", PackTesting = P + "pack_testing", PackStays = P + "pack_stays",
        PackBadAddress = P + "pack_bad_address", PackUnreachable = P + "pack_unreachable", PackMoved = P + "pack_moved", PackBroken = P + "pack_broken",
        PackNewer = P + "pack_newer", PackLarger = P + "pack_larger", PackNoSpace = P + "pack_no_space", PackDisk = P + "pack_disk",
        Restarting = P + "restarting", AskClose = P + "ask_close", NotStarted = P + "not_started",
        Players = P + "players", PlayersOnline = P + "players_online", Discord = P + "discord", Website = P + "website", OpenLink = P + "open_link",
        InfoFrom = P + "info_from", InfoNone = P + "info_none", InfoHidden = P + "info_hidden", AskWeb = P + "ask_web";

    // an announced restart of the server (RestartCount, RestartWait)
    const string R = "$s_ms2godot_restart_";
    public const string Restart = R + "title", RestartWaits = R + "waits", RestartLate = R + "late", RestartTurn = R + "turn", RestartEnters = R + "enters",
        RestartReturns = R + "returns", RestartTells = R + "tells", RestartLeave = R + "leave", RestartIsBack = R + "is_back", RestartUnknown = R + "unknown",
        RestartOther = R + "other", RestartGone = R + "gone", RestartSaid = R + "said", RestartMoved = R + "moved", RestartOff = R + "off", RestartSoon = R + "soon",
        RestartIn = R + "in", RestartNow = R + "now";

    // the live rates of the server (RatesWords, RatesWindow)
    const string X = "$s_ms2godot_rates_";
    public const string RatesTitle = X + "title", RatesExp = X + "exp", RatesKill = X + "kill", RatesQuest = X + "quest", RatesMeso = X + "meso",
        RatesDrop = X + "drop", RatesStand = X + "stand", RatesStandUntil = X + "stand_until", RatesChanged = X + "changed",
        RatesChangedUntil = X + "changed_until", RatesEnded = X + "ended", RatesUntil = X + "until", RatesWhat = X + "what", RatesNow = X + "now",
        RatesAlways = X + "always", RatesEvent = X + "event", RatesFromTo = X + "from_to", RatesEndsIn = X + "ends_in",
        RatesStartsIn = X + "starts_in", RatesEnding = X + "ending", RatesStarting = X + "starting", RatesLocal = X + "local",
        RatesPercent = X + "percent", RatesApply = X + "apply", RatesAllOne = X + "all_one", RatesAskAllOne = X + "ask_all_one",
        RatesAtOnce = X + "at_once", RatesAsSet = X + "as_set", RatesStartDay = X + "start_day", RatesStartHour = X + "start_hour",
        RatesEndDay = X + "end_day", RatesEndHour = X + "end_hour", RatesHours = X + "hours", RatesStartEvent = X + "start_event",
        RatesChangeEvent = X + "change_event", RatesEndEvent = X + "end_event", RatesAskEnd = X + "ask_end", RatesDays = X + "days";

    // the page that brings the game files onto a phone (PhoneFiles)
    const string F = "$s_ms2godot_files_";
    public const string PhoneTitle = F + "title", PhoneTitleSecond = F + "title_second", PhoneIntro = F + "intro", PhoneCable = F + "cable",
        PhoneCableSteps = F + "cable_steps", PhoneCableStepsSecond = F + "cable_steps_second",
        PhoneCableOther = F + "cable_other", PhoneFolder = F + "folder", PhoneFolderText = F + "folder_text",
        PhoneFolderNote = F + "folder_note", PhoneChoose = F + "choose", PhoneStart = F + "start",
        PhoneStartWithout = F + "start_without", PhoneChecking = F + "checking", PhoneClosed = F + "closed",
        PhoneComplete = F + "complete", PhonePart = F + "part", PhoneMissing = F + "missing", PhoneMore = F + "more", PhoneCanLeave = F + "can_leave",
        PhoneFilms = F + "films", PhoneVoicesEnglish = F + "voices_english", PhoneVoicesKorean = F + "voices_korean",
        PhoneVoicesChinese = F + "voices_chinese", PhoneUninstall = F + "uninstall", PhoneNotRead = F + "not_read", PhoneInside = F + "inside",
        PhoneNothing = F + "nothing", PhoneIncomplete = F + "incomplete", PhoneNeeded = F + "needed", PhoneMove = F + "move",
        PhoneCard = F + "card", PhoneRoom = F + "room", PhoneNoRoom = F + "no_room", PhoneCopy = F + "copy", PhoneBack = F + "back",
        PhoneProgress = F + "progress", PhoneLeft = F + "left", PhoneLeftLittle = F + "left_little", PhoneFileNow = F + "file_now",
        PhoneComparing = F + "comparing", PhoneAwake = F + "awake", PhoneStop = F + "stop", PhoneGoOn = F + "go_on", PhoneStopped = F + "stopped",
        PhoneFull = F + "full", PhoneGone = F + "gone", PhoneFailed = F + "failed", PhoneNotDeleted = F + "not_deleted", PhoneUse = F + "use",
        PhoneReplaces = F + "replaces";

    /// <summary>The text of a key as the tables of the page have it; the English when they do not.</summary>
    public static string Of(string key, Func<string, string> tables = null)
    {
        if (string.IsNullOrEmpty(key)) return "";
        string text = tables?.Invoke(key);
        // the client's word is missing or stands in English in this language: ours, which is there in every one
        if (Client.TryGetValue(key, out string english) && (string.IsNullOrEmpty(text) || text == key || text == english)
            && tables?.Invoke(OwnWords.Key(english)) is { Length: > 0 } ours && ours != OwnWords.Key(english)) return ours;
        if (!string.IsNullOrEmpty(text) && text != key) return text;
        return english ?? (GameStrings.OwnFlashText.TryGetValue(key, out text) ? text : key);
    }

    public static IEnumerable<string> ClientKeys => Client.Keys;
}
