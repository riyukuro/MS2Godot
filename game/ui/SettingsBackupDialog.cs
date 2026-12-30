using System.Globalization;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.World;

namespace Ms2Godot.Ui;

/// <summary>
/// Native-file-dialog export and import assistant opened from the options' Settings backup buttons (Interface > Client in game, Graphics in the lobby).
/// Supports both single <c>.zip</c> archives and folders, per-character selection (including importing onto another
/// character), and explicit confirmation with automatic pre-import backup of the current settings set.
/// </summary>
public sealed partial class SettingsBackupDialog : CanvasLayer
{
    public enum Mode { Export, Import }

    const string NodeName = "SettingsBackupDialogLayer";

    readonly Mode mode;
    readonly List<(ulong AccountId, ulong CharacterId)?> charChoices = new();
    OptionButton formatOption;
    OptionButton characterOption;
    LineEdit customCharacterEdit;
    Label statusLabel;
    Button actionButton;
    FileDialog fileDialog;
    ConfirmationDialog confirmDialog;
    string pendingImportPath;
    HBoxContainer mainRow, keepRow;
    Label keepLabel;
    Button keepButton;
    GraphicOptionPage.DisplayState? revertTo;   // the display before the import while the question is up
    double keepLeft;
    int keepShown;

    public SettingsBackupDialog(Mode mode)
    {
        this.mode = mode;
        Name = NodeName;
        Layer = 30;
    }

    public static SettingsBackupDialog OpenExport() => Open(Mode.Export);
    public static SettingsBackupDialog OpenImport() => Open(Mode.Import);

    static SettingsBackupDialog Open(Mode mode)
    {
        if (Engine.GetMainLoop() is not SceneTree tree || tree.Root == null) return null;
        if (tree.Root.GetNodeOrNull<SettingsBackupDialog>(NodeName) is { } existing)
            existing.Leave();
        var dlg = new SettingsBackupDialog(mode);
        tree.Root.AddChild(dlg);
        return dlg;
    }

    public override void _Ready()
    {
        var backdrop = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(520, 0) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.11f, 0.13f, 0.17f, 0.97f),
            BorderColor = new Color(0.32f, 0.45f, 0.64f, 0.9f),
            ContentMarginLeft = 18,
            ContentMarginRight = 18,
            ContentMarginTop = 16,
            ContentMarginBottom = 16,
        };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(6);
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        var title = new Label
        {
            Text = mode == Mode.Export ? OwnWords.Of("Export Settings") : OwnWords.Of("Import Settings"),
        };
        title.AddThemeFontSizeOverride("font_size", 18);
        root.AddChild(title);

        var desc = new Label
        {
            Text = mode == Mode.Export
                ? OwnWords.Of("Includes keybinds (keyboard and pad), UI layout (dialog positions, chat tabs), GameOption.xml and settings.cfg.")
                : OwnWords.Of("Restores settings, keybinds, and per-character UI layout. Current settings are backed up automatically first."),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        desc.AddThemeColorOverride("font_color", new Color(0.82f, 0.86f, 0.92f));
        root.AddChild(desc);

        // Format selector: Zip or Folder
        var fmtRow = new HBoxContainer();
        fmtRow.AddThemeConstantOverride("separation", 10);
        fmtRow.AddChild(new Label { Text = OwnWords.Of("Format:"), CustomMinimumSize = new Vector2(140, 0) });
        formatOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }.Clicks();
        formatOption.AddItem(OwnWords.Of("Single .zip archive (recommended)"), 0);
        formatOption.AddItem(OwnWords.Of("Folder"), 1);
        fmtRow.AddChild(formatOption);
        root.AddChild(fmtRow);

        // Character selector
        var charRow = new HBoxContainer();
        charRow.AddThemeConstantOverride("separation", 10);
        charRow.AddChild(new Label
        {
            Text = mode == Mode.Export ? OwnWords.Of("Character files:") : OwnWords.Of("Restore character to:"),
            CustomMinimumSize = new Vector2(140, 0),
        });
        characterOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }.Clicks();
        PopulateCharacters();
        characterOption.ItemSelected += OnCharacterSelectionChanged;
        charRow.AddChild(characterOption);
        root.AddChild(charRow);

        if (mode == Mode.Import)
        {
            customCharacterEdit = new LineEdit
            {
                PlaceholderText = OwnWords.Of("Target accountId/characterId (e.g. 1001/2002)"),
                Visible = false,
            };
            root.AddChild(customCharacterEdit);
        }

        statusLabel = new Label
        {
            Text = "",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        statusLabel.AddThemeColorOverride("font_color", new Color(0.75f, 0.90f, 1.0f));
        root.AddChild(statusLabel);

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 8);
        actionButton = new Button
        {
            Text = mode == Mode.Export ? OwnWords.Of("Choose destination...") : OwnWords.Of("Choose archive..."),
        }.Clicks();
        actionButton.Pressed += OpenNativePicker;
        buttons.AddChild(actionButton);

        var closeBtn = new Button { Text = OwnWords.Of("Close") }.Clicks();
        closeBtn.Pressed += Leave;
        buttons.AddChild(closeBtn);
        root.AddChild(buttons);
        mainRow = buttons;

        // the display question after an import, in place of the buttons
        keepRow = new HBoxContainer { Visible = false };
        keepRow.AddThemeConstantOverride("separation", 8);
        keepLabel = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        keepRow.AddChild(keepLabel);
        keepButton = new Button { Text = OwnWords.Of("Keep") }.Clicks();
        keepButton.Pressed += KeepDisplay;
        keepRow.AddChild(keepButton);
        var revertButton = new Button { Text = OwnWords.Of("Revert") }.Clicks();
        revertButton.Pressed += RevertDisplay;
        keepRow.AddChild(revertButton);
        root.AddChild(keepRow);
        SetProcess(false);

        fileDialog = new FileDialog
        {
            Access = FileDialog.AccessEnum.Filesystem,
            UseNativeDialog = true,
        };
        fileDialog.FileSelected += OnPathChosen;
        fileDialog.DirSelected += OnPathChosen;
        AddChild(fileDialog);

        confirmDialog = new ConfirmationDialog
        {
            Title = OwnWords.Of("Confirm Settings Import"),
            OkButtonText = OwnWords.Of("Backup & Import"),
        }.Clicks();
        confirmDialog.Confirmed += RunConfirmedImport;
        AddChild(confirmDialog);
    }

    void PopulateCharacters()
    {
        charChoices.Clear();
        characterOption.Clear();
        var active = SettingsBackupHost.ActiveCharacter();
        var discovered = SettingsBackupHost.DiscoverCharacters();

        if (active is { } a)
        {
            charChoices.Add(a);
            characterOption.AddItem(OwnWords.Of("Current character ({0})", $"{a.AccountId}/{a.CharacterId}"));
        }

        foreach (var slot in discovered)
        {
            if (active is { } act && act.AccountId == slot.AccountId && act.CharacterId == slot.CharacterId) continue;
            charChoices.Add((slot.AccountId, slot.CharacterId));
            characterOption.AddItem(OwnWords.Of("Character {0} ({1} files)", $"{slot.AccountId}/{slot.CharacterId}", slot.FileCount));
        }

        if (mode == Mode.Import)
        {
            charChoices.Add(null);
            characterOption.AddItem(OwnWords.Of("Keep archive's original character"));
            charChoices.Add(null);
            characterOption.AddItem(OwnWords.Of("Other character (enter accountId/characterId)..."));
        }
        else
        {
            charChoices.Add(null);
            characterOption.AddItem(OwnWords.Of("None (global settings and keybinds only)"));
        }

        characterOption.Selected = 0;
    }

    void OnCharacterSelectionChanged(long index)
    {
        if (customCharacterEdit != null)
            customCharacterEdit.Visible = mode == Mode.Import && index == characterOption.ItemCount - 1;
    }

    bool TryGetSelectedCharacter(out ulong? accountId, out ulong? characterId, out string error)
    {
        accountId = null;
        characterId = null;
        error = null;
        int idx = characterOption.Selected;
        if (idx < 0 || idx >= charChoices.Count) return true;

        if (mode == Mode.Import && idx == characterOption.ItemCount - 1)
        {
            string raw = customCharacterEdit?.Text?.Trim() ?? "";
            var parts = raw.Split('/', StringSplitOptions.TrimEntries);
            if (parts.Length != 2
                || !ulong.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ulong a)
                || !ulong.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out ulong c))
            {
                error = OwnWords.Of("Enter target character as accountId/characterId (numbers only).");
                return false;
            }
            accountId = a;
            characterId = c;
            return true;
        }

        if (charChoices[idx] is { } picked)
        {
            accountId = picked.AccountId;
            characterId = picked.CharacterId;
        }
        return true;
    }

    void OpenNativePicker()
    {
        if (!TryGetSelectedCharacter(out _, out _, out string err))
        {
            SetStatus(err, isError: true);
            return;
        }

        bool isZip = formatOption.Selected == 0;
        fileDialog.ClearFilters();
        if (mode == Mode.Export)
        {
            if (isZip)
            {
                fileDialog.Title = OwnWords.Of("Export Settings Archive");
                fileDialog.FileMode = FileDialog.FileModeEnum.SaveFile;
                fileDialog.AddFilter("*.zip ; " + OwnWords.Of("MS2Godot Settings Archive"));
                fileDialog.CurrentFile = "ms2godot-settings.zip";
            }
            else
            {
                fileDialog.Title = OwnWords.Of("Export Settings to Folder");
                fileDialog.FileMode = FileDialog.FileModeEnum.OpenDir;
            }
        }
        else
        {
            if (isZip)
            {
                fileDialog.Title = OwnWords.Of("Choose Settings Archive (.zip)");
                fileDialog.FileMode = FileDialog.FileModeEnum.OpenFile;
                fileDialog.AddFilter("*.zip ; " + OwnWords.Of("MS2Godot Settings Archive"));
            }
            else
            {
                fileDialog.Title = OwnWords.Of("Choose Settings Backup Folder");
                fileDialog.FileMode = FileDialog.FileModeEnum.OpenDir;
            }
        }
        fileDialog.PopupCentered(new Vector2I(720, 480));
    }

    void OnPathChosen(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!TryGetSelectedCharacter(out var acct, out var chr, out string err))
        {
            SetStatus(err, isError: true);
            return;
        }

        if (mode == Mode.Export)
        {
            try
            {
                string dest = formatOption.Selected == 0 && !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    ? path + ".zip" : path;
                var res = SettingsBackupHost.ExportNow(dest, acct, chr);
                SetStatus(OwnWords.Of("Exported {0} items ({1} keybinds, {2} character files) to:", res.FileCount, res.KeybindCount, res.CharacterFileCount) + "\n" + res.DestinationPath
                    + (res.Skipped.Count > 0 ? "\n" + OwnWords.Of("Left out, damaged: {0}", string.Join(", ", res.Skipped)) : ""), res.Skipped.Count > 0);
            }
            catch (Exception ex)
            {
                SetStatus(OwnWords.Of("Export failed: {0}", ex.Message), isError: true);
            }
            return;
        }

        // Import mode: inspect first and ask explicit confirmation before touching user://.
        var summary = SettingsArchive.Inspect(path);
        if (!summary.Valid)
        {
            SetStatus(summary.ErrorKey is { } key ? new UiAssets(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir)).Str(key)
                : OwnWords.Of("Cannot import: {0}", summary.Error), isError: true);
            return;
        }

        pendingImportPath = path;
        ulong? targetAcct = acct ?? summary.SourceAccountId;
        ulong? targetChr = chr ?? summary.SourceCharacterId;
        string targetText = targetAcct.HasValue && targetChr.HasValue
            ? $"{targetAcct.Value}/{targetChr.Value}"
            : OwnWords.Of("none (global only)");
        string sourceText = summary.SourceAccountId.HasValue && summary.SourceCharacterId.HasValue
            ? $"{summary.SourceAccountId.Value}/{summary.SourceCharacterId.Value}"
            : OwnWords.Of("global only");

        confirmDialog.DialogText =
            OwnWords.Of("Import settings from:") + $"\n{path}\n\n"
            + $"• settings.cfg: {(summary.HasSettingsCfg ? OwnWords.Of("yes") : OwnWords.Of("no"))}\n"
            + $"• GameOption.xml: {(summary.HasGameOptionXml ? OwnWords.Of("yes") : OwnWords.Of("no"))}\n"
            + "• " + OwnWords.Of("Keybinds (keyboard + pad): {0}", summary.KeybindCount) + "\n"
            + "• " + OwnWords.Of("Character UI / chat files: {0} (source: {1} -> target: {2})", summary.CharacterFiles.Count, sourceText, targetText) + "\n\n"
            + OwnWords.Of("Your current settings will be backed up to user://backups/ before restoring.");
        confirmDialog.PopupCentered();
    }

    void RunConfirmedImport()
    {
        if (string.IsNullOrWhiteSpace(pendingImportPath)) return;
        if (!TryGetSelectedCharacter(out var acct, out var chr, out string err))
        {
            SetStatus(err, isError: true);
            return;
        }
        try
        {
            var res = SettingsBackupHost.ImportNow(pendingImportPath, acct, chr);
            string waits = Ms2.Formats.Options.SettingsWaits.Text(res.Waits);
            SetStatus(
                OwnWords.Of("Imported settings ({0} keybinds, {1} character files).", res.ImportedKeybinds.Count, res.RestoredCharacterFiles.Count) + "\n"
                + OwnWords.Of("Backup saved to:") + $"\n{res.BackupPath}"
                + (waits.Length > 0 ? "\n" + waits : ""),
                isError: false);
            if (res.DisplayBefore is { } before) AskKeepDisplay(before);
        }
        catch (Exception ex)
        {
            SetStatus(OwnWords.Of("Import failed: {0}", ex.Message), isError: true);
        }
    }

    /// <summary>The imported display waits for the player's answer, as one picked in the options does
    /// (<see cref="GraphicOptionPage.KeepDisplayQuestion"/>): this screen may not show it.</summary>
    public bool AskingDisplay => revertTo != null;

    void AskKeepDisplay(GraphicOptionPage.DisplayState before)
    {
        revertTo = before;
        keepLeft = GraphicOptionPage.KeepDisplaySeconds;
        keepShown = -1;
        mainRow.Visible = false;
        keepRow.Visible = true;
        UpdateKeepLabel();
        keepButton.GrabFocus();
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        if (revertTo == null) { SetProcess(false); return; }
        keepLeft -= delta;
        if (keepLeft <= 0) { RevertDisplay(); return; }
        UpdateKeepLabel();
    }

    void UpdateKeepLabel()
    {
        int s = (int)Math.Ceiling(keepLeft);
        if (s == keepShown) return;   // the text only when the second changes
        keepShown = s;
        keepLabel.Text = GraphicOptionPage.KeepDisplayQuestion + " " + OwnWords.Of("Back in {0} s.", s);
    }

    /// <summary>The question's yes.</summary>
    public void KeepDisplay()
    {
        revertTo = null;
        EndKeep();
    }

    /// <summary>The question's no, Esc, the end of its countdown, or the dialog or the game closing under it.</summary>
    public void RevertDisplay()
    {
        if (revertTo is not { } before) return;
        revertTo = null;
        EndKeep();
        SettingsBackupHost.RevertDisplay(before);
        SetStatus(OwnWords.Of("Settings imported. The display was put back."), isError: false);
    }

    void EndKeep()
    {
        SetProcess(false);
        keepRow.Visible = false;
        mainRow.Visible = true;
    }

    void Leave()
    {
        RevertDisplay();
        QueueFree();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) RevertDisplay();
    }

    void SetStatus(string text, bool isError)
    {
        statusLabel.Text = text;
        statusLabel.AddThemeColorOverride("font_color", isError
            ? new Color(1.0f, 0.55f, 0.55f)
            : new Color(0.68f, 0.94f, 0.72f));
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport()?.SetInputAsHandled();
            if (AskingDisplay) RevertDisplay();
            else Leave();
        }
    }
}
