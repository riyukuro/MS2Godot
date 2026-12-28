using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the windows of the emotes. On a phone they are panels at the side away from the stick, beside the open chat.</summary>
public partial class HudScene
{
    ProgressLook emoteLook, coupleEmoteLook, emoticonLook;

    ProgressLook EmoteLook() => emoteLook ??= new(Native.EmoteCanvas.Movie, Native.EmoteCanvas.AskAlone)
    {
        Shown = () => DynamicActionOpen ? dynamicActionMovie : null,
        IsNative = () => dynamicAction?.Native != null,
        Again = () => { dynamicActionMovie = dynamicActionMovie.ReplacedBy(NewEmoteView); OnePhonePanel(emoteLook, dynamicActionMovie); },
    };

    ProgressLook CoupleEmoteLook() => coupleEmoteLook ??= new(Native.EmoteCanvas.CoupleMovie, Native.EmoteCanvas.AskTwo)
    {
        Shown = () => CoupleActionOpen ? coupleActionMovie : null,
        IsNative = () => coupleAction?.Native != null,
        Again = () => { coupleActionMovie = coupleActionMovie.ReplacedBy(NewCoupleEmoteView); OnePhonePanel(coupleEmoteLook, coupleActionMovie); },
    };

    MovieDialog NewEmoteView()
    {
        var c = dynamicAction;
        c.Native = null;
        return NewEmoteView(EmoteLook(), c, new EmoteView(false, c.IsGms2), v => c.Native = v, () => c.Native, page =>
        {
            if (playerInfo is not { } keys) return;
            page.QuickSlots = MainPlayerInfoController.SlotCount;
            page.QuickIcon = keys.SlotIconName;
            page.QuickFree = i => !keys.IsFixedOrBound(i);
            page.PutQuick = (id, to) => keys.SlotDroppedOn(QuickSlotName(to), EmoteWindowHost.SlotName(id), c);
        });
    }

    MovieDialog NewCoupleEmoteView()
    {
        var c = coupleAction;
        c.Native = null;
        return NewEmoteView(CoupleEmoteLook(), c, new EmoteView(true, c.IsGms2), v => c.Native = v, () => c.Native, null);
    }

    MovieDialog NewEmoteView(ProgressLook look, UiController c, EmoteView view, Action<EmoteView> take, Func<EmoteView> taken, Action<PhoneEmoteWindow> quick)
    {
        _ = ProgressLooks;
        void Released() { if (taken() == view) take(null); }
        return NewProgressView(look, c, PhonePickPanel.LayoutWidth,
            () =>
            {
                var h = new EmoteWindowHost(c, view, Released);
                take(view);
                return (h, (art, image, missing) => new Native.EmoteCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneEmoteWindow(kit, view, touchLayout.Mirrored, PhoneChatEdge());
                quick?.Invoke(page);
                take(view);
                return (new PhoneEmoteHost(c, page, Released), page);
            });
    }

    // ---- the emoticons for the chat

    ProgressLook EmoticonLook() => emoticonLook ??= new(Native.EmoticonCanvas.Movie, Native.EmoticonCanvas.Ask)
    {
        Shown = () => ChatEmoticonOpen ? chatEmoticonMovie : null,
        IsNative = () => chatEmoticon?.Native != null,
        Again = () => { chatEmoticon.ShowAgain(); chatEmoticonMovie = chatEmoticonMovie.ReplacedBy(NewEmoticonView); OnePhonePanel(emoticonLook, chatEmoticonMovie); },
    };

    MovieDialog NewEmoticonView()
    {
        var c = chatEmoticon;
        c.Native = null;
        _ = ProgressLooks;
        var view = new EmoticonView();
        void Released() { if (c.Native == view) c.Native = null; }
        return NewProgressView(EmoticonLook(), c, PhonePickPanel.LayoutWidth,
            () =>
            {
                var h = new EmoticonWindowHost(c, view, Released);
                c.Native = view;
                return (h, (art, image, missing) => new Native.EmoticonCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneEmoticonWindow(kit, view, touchLayout.Mirrored, PhoneChatEdge());
                c.Native = view;
                return (new PhoneProgressHost(c, page, Released), page);
            });
    }

    // ---- the symbols for the name

    ProgressLook symbolLook;
    ProgressLook SymbolLook() => symbolLook ??= new(Native.NametagSymbolCanvas.Movie, Native.NametagSymbolCanvas.Ask)
    {
        Shown = () => NametagSymbolOpen ? nametagSymbolMovie : null,
        IsNative = () => nametagSymbol?.Native != null,
        Again = () => { nametagSymbol.ShowAgain(); nametagSymbolMovie = nametagSymbolMovie.ReplacedBy(NewSymbolView); },
    };

    MovieDialog NewSymbolView()
    {
        var c = nametagSymbol;
        c.Native = null;
        _ = ProgressLooks;
        var view = new NametagSymbolView();
        void Released() { if (c.Native == view) c.Native = null; }
        return NewProgressView(SymbolLook(), c, PhoneNametagSymbolWindow.LayoutWidth,
            () =>
            {
                var h = new NametagSymbolWindowHost(c, view, Released);
                c.Native = view;
                return (h, (art, image, missing) => new Native.NametagSymbolCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneNametagSymbolWindow(kit, view);
                c.Native = view;
                return (new PhoneProgressHost(c, page, Released), page);
            });
    }

    // ---- the items for the world chat

    ProgressLook superChatLook;
    ProgressLook SuperChatLook() => superChatLook ??= new(Native.SuperChatCanvas.Movie, Native.SuperChatCanvas.Ask)
    {
        Shown = () => SelectSuperChatOpen ? selectSuperChatMovie : null,
        IsNative = () => selectSuperChat?.Native != null,
        Again = () => { selectSuperChat.ShowAgain(); selectSuperChatMovie = selectSuperChatMovie.ReplacedBy(NewSuperChatView); },
    };

    MovieDialog NewSuperChatView()
    {
        var c = selectSuperChat;
        c.Native = null;
        _ = ProgressLooks;
        var view = new SuperChatView();
        void Released() { if (c.Native == view) c.Native = null; }
        return NewProgressView(SuperChatLook(), c, PhoneSuperChatWindow.LayoutWidth,
            () =>
            {
                var h = new SuperChatWindowHost(c, view, Released);
                c.Native = view;
                return (h, (art, image, missing) => new Native.SuperChatCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneSuperChatWindow(kit, view);
                c.Native = view;
                return (new PhoneProgressHost(c, page, Released), page);
            });
    }

    // ---- the settings of a chat tab

    ProgressLook chatTabLook;
    ProgressLook ChatTabLook() => chatTabLook ??= new(Native.ChatTabCanvas.Movie, Native.ChatTabCanvas.Ask)
    {
        Shown = () => TalkPanelSettingOpen ? talkPanelSettingMovie : null,
        IsNative = () => talkPanelSetting?.Native != null,
        Again = () => { talkPanelSetting.ShowAgain(); talkPanelSettingMovie = talkPanelSettingMovie.ReplacedBy(NewChatTabView); },
    };

    MovieDialog NewChatTabView()
    {
        var c = talkPanelSetting;
        c.Native = null;
        _ = ProgressLooks;
        var view = new ChatTabView();
        void Released() { if (c.Native == view) c.Native = null; }
        return NewProgressView(ChatTabLook(), c, PhoneChatTabWindow.LayoutWidth,
            () =>
            {
                var h = new ChatTabWindowHost(c, view, Released);
                c.Native = view;
                return (h, (art, image, missing) => new Native.ChatTabCanvas(h, assets, art, image, missing));
            },
            kit =>
            {
                var page = new PhoneChatTabWindow(kit, view);
                c.Native = view;
                return (new PhoneChatTabHost(c, page, Released), page);
            });
    }

    // ---- the panels beside the chat

    /// <summary>Where the phone's open chat window ends on the side away from the stick, in pixels; null while it is shut.</summary>
    int? PhoneChatEdge()
    {
        if (phoneChat is not { IsOpen: true } || !IsInstanceValid(groupMessenger) || groupMessenger.View is not { } view) return null;
        var place = view.GetGlobalTransformWithCanvas();
        var r = phoneChat.WindowRect;
        return (int)Mathf.Round(place.Origin.X + (float)(touchLayout.Mirrored ? r.X : r.Right) * Mathf.Abs(place.Scale.X));
    }

    /// <summary>The chat was opened: a panel that it would cover makes room for it.</summary>
    void ClearPhonePanels()
    {
        if (PhoneChatEdge() is not { } edge) return;
        foreach (var look in progressLooks)
            if (look.Page is PhonePickPanel { Window: var w } && (touchLayout.Mirrored ? w.Right > edge : w.X < edge)) look.Again();
    }

    /// <summary>The panels lie in one place on a phone: the one that opens closes the one that was there.</summary>
    /// <param name="made">Its dialog: the window itself counts as open only when that is ready.</param>
    void OnePhonePanel(ProgressLook opened, MovieDialog made)
    {
        if (made?.View?.Native is not Native.PhonePageCanvas { Page: PhonePickPanel }) return;
        if (opened != EmoteLook() && emoteLook.Page is PhonePickPanel) dynamicAction.Close();
        if (opened != CoupleEmoteLook() && coupleEmoteLook.Page is PhonePickPanel) coupleAction.Close();
        if (opened != EmoticonLook() && emoticonLook.Page is PhonePickPanel) chatEmoticon.Close();
    }

    /// <summary>A panel of emotes or emoticons is open: a tap in it does not fold the chat.</summary>
    bool PhonePickOpen { get { foreach (var look in progressLooks) if (look.Page is PhonePickPanel) return true; return false; } }
}
