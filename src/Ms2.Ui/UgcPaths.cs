namespace Ms2.Ui;

/// <summary>
/// The local files whose names come from outside: the server's profile and guild mark keys (other players' uploads,
/// <see cref="ProfileImages.FileName"/>) and the movies' urls under ".\Custom" (As3View's images, the UGC dialogs). The client
/// joins them into its Custom folders as they come (FUN_141027490, CUgcManager's paths); on Windows a key part such as
/// "..\..\x" or "C:x" would leave the folder. Here a name is one plain file name and a Custom path stays under
/// <see cref="Root"/>; anything else is refused ("" back), and the callers treat "" as no file.
/// </summary>
public static class UgcPaths
{
    /// <summary>The client's ".\Custom" folder (CUgcManager's Custom\Image, Custom\Thumbnail, ...).</summary>
    public const string Root = "user://ugc/";

    /// <summary>
    /// The user:// path of a client path under ".\Custom" (folders lower-cased as the client names them, any case; the file
    /// name kept), else the path as it is (a file the user picked). A <paramref name="folder"/> path is all folder names.
    /// A Custom path with a "." or ".." part, an empty part inside it, a ':' or a control character is refused: "".
    /// </summary>
    public static string Local(string path, bool folder = false)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var p = path.Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal)) p = p[2..];
        if (!p.StartsWith("custom/", StringComparison.OrdinalIgnoreCase)) return path;
        p = p["custom/".Length..];
        if (!SafeRelative(p)) return "";
        int slash = folder ? p.Length : p.LastIndexOf('/');
        return Root + (slash >= 0 ? p[..slash].ToLowerInvariant() + p[slash..] : p);
    }

    /// <summary>True for a path made of plain names under its folder: no "." or ".." part, no empty part but a trailing
    /// one (a folder's "/"), no ':' (a drive or a stream) and no control character.</summary>
    public static bool SafeRelative(string p)
    {
        if (p == null || p.StartsWith('/')) return false;
        var parts = p.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) { if (i == parts.Length - 1) continue; return false; }
            if (!SafeName(parts[i])) return false;
        }
        return true;
    }

    /// <summary>True for one plain file name: not empty, at most 200 characters, not "." or "..", no '/', '\', ':' or control
    /// character, and not a Windows device name (CON, NUL, COM1, ...: a write there is not a file).</summary>
    public static bool SafeFileName(string name) => !string.IsNullOrEmpty(name) && SafeName(name);

    static bool SafeName(string name)
    {
        if (name.Length > 200 || name == "." || name == "..") return false;
        foreach (char c in name)
            if (c < 0x20 || c == 0x7f || c == '/' || c == '\\' || c == ':') return false;
        int dot = name.IndexOf('.');
        string stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ').ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL") && !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3]));
    }

    /// <summary>The file name a download writes to <paramref name="dir"/>: <paramref name="name"/> when it is a plain name, else
    /// null (nothing is written).</summary>
    public static string FileUnder(string dir, string name) => SafeFileName(name) ? dir + name : null;
}
