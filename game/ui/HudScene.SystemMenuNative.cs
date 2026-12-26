using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the Esc menu (<see cref="Native.SystemMenuCanvas"/>, on a touch screen
/// <see cref="Native.PhoneSystemMenuCanvas"/>), and when the movie's window opens instead, as the guild window's.</summary>
public partial class HudScene
{
    readonly MailPictures systemMenuArt = new(Native.SystemMenuCanvas.Movie, Native.SystemMenuCanvas.Ask);
    bool systemMenuPhoneBroken;
    // the screen reader reads the movie, so with it on the menu stays the movie's (as the message box)
    bool SystemMenuPhoneChosen => !Settings.ScreenReader && !systemMenuPhoneBroken && PhoneUi.Chosen(GetWindow());
    Native.NativeWindowArt SystemMenuArt => Settings.ScreenReader ? null : systemMenuArt.Finish(assets);

    void PrepareSystemMenuArt()
    {
        if (!SystemMenuPhoneChosen && !Settings.ScreenReader) systemMenuArt.Prepare(assets);
    }

    MovieDialog NewSystemMenuView(SystemMenuController c)
    {
        c.Native = null;
        if (NewPhoneSystemMenuView(c) is { } phone) return phone;
        var art = SystemMenuArt;
        var native = art == null ? null : new SystemMenuWindowHost(c);
        if (native == null && !UiCode.Load(Settings.DataDir)) GD.PushWarning("UI code is not built for this data: the system menu runs interpreted");
        var m = new MovieDialog(assets, c, menuModel, ScreenMode.PixelSize(GetWindow()), native: native);
        if (m.View != null && native != null)
            m.View.ShowNative(new Native.SystemMenuCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                systemMenuArt.Refuse(what);
                if (systemMenuMovie == m && IsInsideTree()) ReplaceSystemMenu();
            }));
        return m;
    }

    MovieDialog NewPhoneSystemMenuView(SystemMenuController c)
    {
        if (!SystemMenuPhoneChosen || PhoneUi.For(assets, GetWindow(), PhoneSystemMenuWindow.LayoutWidth) is not { } set) return null;
        var host = new PhoneSystemMenuHost(c, new PhoneSystemMenuWindow(set.Kit()));
        var m = new MovieDialog(assets, c, menuModel, ScreenMode.PixelSize(GetWindow()), native: host);
        m.View?.ShowNative(new Native.PhoneSystemMenuCanvas(host, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"system menu: the desktop's window opens, the phone's lacks a picture ({what})");
            systemMenuPhoneBroken = true;
            if (systemMenuMovie == m && IsInsideTree()) ReplaceSystemMenu();
        }));
        return m;
    }

    /// <summary>The Esc menu for fingers while it is open.</summary>
    PhoneSystemMenuWindow PhoneSystemMenu =>
        SystemMenuOpen && IsInstanceValid(systemMenuMovie) && systemMenuMovie.View?.Native is Native.PhoneSystemMenuCanvas c ? c.Window : null;

    /// <summary>Another screen: laid out for it.</summary>
    void RelayoutPhoneSystemMenu()
    {
        if (PhoneSystemMenu != null) ReplaceSystemMenu();
    }

    /// <summary>The open menu in the form that is chosen now.</summary>
    void ShowSystemMenuWindow()
    {
        if (SystemMenuOpen && systemMenuMovie != null && (SystemMenuPhoneChosen || SystemMenuArt != null) != (systemMenu.Native != null))
            ReplaceSystemMenu();
    }

    System.Action<MovieDialog> keepSystemMenuView;
    void ReplaceSystemMenu() => keepSystemMenuView(systemMenuMovie.ReplacedBy(() => NewSystemMenuView(systemMenu)));

    /// <summary>The line the movie calls <paramref name="name"/>, or the box of the channels.</summary>
    static SystemMenuEntry? SystemMenuLine(string name) => name switch
    {
        "m_exitRoom" => SystemMenuEntry.Leave,
        "m_selectChannel" => SystemMenuEntry.Channel,
        "m_graphic" => SystemMenuEntry.Graphic,
        "m_systemOption" => SystemMenuEntry.Option,
        "m_selectCharacter" => SystemMenuEntry.Character,
        "m_exitGame" => SystemMenuEntry.Exit,
        "m_returnToGame" => SystemMenuEntry.Resume,
        _ => null,
    };

    /// <summary>The middle of what the movie calls <paramref name="name"/> on the stage of the open menu, the channel
    /// <paramref name="row"/> of the open list when one is given; null when it does not stand there.</summary>
    (double X, double Y)? SystemMenuPlace(string name, int row = -1)
    {
        if (PhoneSystemMenu is { } phone) return PhoneSystemMenuPlace(phone, name, row);
        if (systemMenu?.Native is not SystemMenuWindow w || systemMenuMovie.Host.Entity is not Ms2.Avm2.Flash.AsDisplayObject entity) return null;
        (double X, double Y, double Width, double Height) box;
        if (SystemMenuLine(name) is { } line)
        {
            int at = 0;
            while (at < w.Entries.Count && w.Entries[at] != line) at++;
            if (at == w.Entries.Count) return null;
            box = w.EntryBox(at);
        }
        else if (name != "m_channel" || !w.BoxOpen) return null;
        else if (row < 0) box = w.ChannelBox;
        else
        {
            int shown = row - w.Scroll.First;
            if (!w.ListOpen || shown < 0 || shown >= w.RowsShown) return null;
            box = (w.List.X, w.List.Y + 1 + shown * SystemMenuWindow.RowHeight, w.RowWidth, SystemMenuWindow.RowHeight);
        }
        return entity.LocalToGlobal(box.X + box.Width / 2, box.Y + box.Height / 2);
    }

    static (double X, double Y)? PhoneSystemMenuPlace(PhoneSystemMenuWindow w, string name, int row)
    {
        if (SystemMenuLine(name) is { } line)
            return w.Lines.Find(line.ToString())?.Box is { } box ? (box.X + box.W / 2.0, box.Y + box.H / 2.0) : null;
        if (row < 0 || row >= w.Menu.Channels.Count) return null;
        var list = w.Channels.List;
        return list.Find("channel " + w.Menu.Channels[row].Id)?.Box is { } cell
            ? (list.View.X + cell.X + cell.W / 2.0, list.View.Y + cell.Y + cell.H / 2.0 - list.Scroll.Offset) : null;
    }
}
