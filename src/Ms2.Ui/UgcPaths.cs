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
    /// The user:// path of a client path under ".\Custom" or of one under <see cref="Root"/> already (folders lower-cased as
    /// the client names them, any case; the file name kept), else the path as it is (a file the user picked). A
    /// <paramref name="folder"/> path is all folder names, the Custom folder itself included; a file path ends in a file
    /// name. A Custom path with a "." or ".." part, an empty part inside it, a ':' or a control character is refused: "", and
    /// so is a user:// or res:// path elsewhere with a ".." part or a '\'.
    /// </summary>
    public static string Local(string path, bool folder = false)
    {
        if (string.IsNullOrEmpty(path)) return "";
        var p = path.Replace('\\', '/');
        while (p.StartsWith("./", StringComparison.Ordinal)) p = p[2..];
        if (p.StartsWith("custom/", StringComparison.OrdinalIgnoreCase)) p = p["custom/".Length..];
        else if (p.StartsWith(Root, StringComparison.OrdinalIgnoreCase)) p = p[Root.Length..];
        else if (p.StartsWith("user://", StringComparison.OrdinalIgnoreCase) || p.StartsWith("res://", StringComparison.OrdinalIgnoreCase))
            return path.Contains('\\') || Array.IndexOf(p.Split('/'), "..") >= 0 ? "" : path;
        else return path;
        if (!SafeRelative(p, allowEmpty: folder) || (!folder && p.EndsWith('/'))) return "";
        int slash = folder ? p.Length : p.LastIndexOf('/');
        return Root + (slash >= 0 ? p[..slash].ToLowerInvariant() + p[slash..] : p);
    }

    /// <summary>True for a path made of plain names under its folder: no "." or ".." part, no empty part but a trailing
    /// one (a folder's "/"), no ':' (a drive or a stream) and no control character. The empty path (the folder itself) only
    /// when <paramref name="allowEmpty"/>.</summary>
    public static bool SafeRelative(string p, bool allowEmpty = false)
    {
        if (p == null || p.StartsWith('/')) return false;
        if (p.Length == 0) return allowEmpty;
        var parts = p.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) { if (i == parts.Length - 1) continue; return false; }
            if (!SafeName(parts[i])) return false;
        }
        return true;
    }

    /// <summary>
    /// The full path of <paramref name="candidate"/> when it is <paramref name="rootDir"/> or under it and no part of it under
    /// the root is a link (a symbolic link or junction, a dangling one included, could point anywhere); else null. A
    /// part that does not exist yet (a file to be written) is no link. The root itself may be a link (the user's choice of
    /// where the data folder lives).
    /// </summary>
    public static string ResolveUnder(string rootDir, string candidate)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(candidate)) return null;
        try
        {
            char[] seps = { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
            string root = Path.GetFullPath(rootDir).TrimEnd(seps);
            string full = Path.GetFullPath(candidate);
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            string trimmed = full.TrimEnd(seps);
            if (string.Equals(trimmed, root, cmp)) return full;
            if (!trimmed.StartsWith(root + Path.DirectorySeparatorChar, cmp)) return null;
            string cur = root;
            foreach (var part in trimmed[(root.Length + 1)..].Split(seps, StringSplitOptions.RemoveEmptyEntries))
            {
                cur = Path.Combine(cur, part);
                if (new FileInfo(cur).LinkTarget != null) return null;
                if ((File.Exists(cur) || Directory.Exists(cur)) && (File.GetAttributes(cur) & FileAttributes.ReparsePoint) != 0) return null;
            }
            return full;
        }
        catch (Exception) { return null; }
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

    /// <summary>The temporary download file under <paramref name="dir"/> for <paramref name="name"/>, unique per process and
    /// download sequence so concurrent fetches sharing user://ugc/ do not clobber each other's .part file; null when either
    /// <paramref name="name"/> or the resulting part name is not a plain safe file name.</summary>
    public static string PartFileUnder(string dir, string name, int processId, long sequence)
    {
        if (!SafeFileName(name)) return null;
        string part = $"{name}.{processId}.{sequence}.part";
        return SafeFileName(part) ? dir + part : null;
    }

    /// <summary>
    /// True when <paramref name="globalPath"/> is an existing regular (non-directory, non-link) file with a non-zero
    /// byte length at most <paramref name="maxBytes"/>; metadata-only so the main thread can validate a pre-existing
    /// download target on a racing rename failure without reading file bytes (CUgcDownloadCtrl::OnFailure / Downloading,
    /// src/ms2/client/ms2/ugcmanager_2.cpp:389-430).
    /// </summary>
    public static bool IsValidCachedFile(string globalPath, int maxBytes)
    {
        if (string.IsNullOrEmpty(globalPath) || maxBytes <= 0) return false;
        try
        {
            var f = new FileInfo(globalPath);
            if (!f.Exists || f.LinkTarget != null) return false;
            if ((f.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return false;
            long len = f.Length;
            return len > 0 && len <= maxBytes;
        }
        catch (Exception) { return false; }
    }
}
