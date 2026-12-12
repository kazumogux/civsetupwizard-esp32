using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.ExFat;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.SdCard;
using CivSetup.Core.Settings;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「6 exFATファイル」: exFAT 有効化に必要なファイル一式
/// （インストーラー .nro ＋ prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/）の
/// 選択と SD カードへの配置だけを行う専用ページ。
/// 「5 SD card」（kaiHEN 配置）と混ざると「配置したつもりで付随ファイルが
/// 入っていない」事故が起きるため分離した。配置後はカードを読み直して
/// 実地確認し、カード上にあるもの／無いものをそのまま表示する。
/// FTP 経由の場合はここでは何もせず、「9 exFAT」で送信する案内だけ出す。
/// </summary>
internal sealed class ExFatFilesPage : WizardPage
{
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private readonly ExFatCompanionPicker _companions = new();
    private string? _installerPath;
    // 上部の二択ラジオ。既定は「exFATを有効化する」。
    // 「有効化しない／本体はexFAT有効化済み」を選ぶと選択欄が
    // グレーアウトして、そのまま次へ進める。
    private ExFatChoice _choice =
        PlacementSession.ExFatChoice == ExFatChoice.SkipOrAlreadyActivated
            ? ExFatChoice.SkipOrAlreadyActivated
            : ExFatChoice.Activate;
    private bool _busy;
    private bool _showAllDrives;
    private int _progressValue;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private Msg? _driveNotice;
    private ExFatCardStatus? _cardStatus;
    private CancellationTokenSource? _cts;

    private readonly List<DriveCandidate> _allDrives = new();
    private List<DriveCandidate> _drives = new();
    private int _selectedDrive = -1;
    private bool _syncingCombo;

    private ComboBox? _driveCombo;
    private Button? _installButton;
    private ProgressBar? _progressBar;
    private Label? _statusLabel;

    public override string ChipKey => "chip.exfatFiles";

    public override string TitleKey => "exfatfiles.title";

    public override string DescriptionKey => "exfatfiles.desc";

    private bool _enabled => _choice == ExFatChoice.Activate;

    // SD経由で進めるのは「有効化しない／有効化済み」か、選択中カードの
    // 実地確認で一式が揃っているときだけ。前回の配置記録（settings）
    // だけでは進めない（別カードの可能性があるため）。
    // FTP経由はどちらでも進める（有効化する場合は「9 exFAT」で送信）。
    public override bool CanAdvance =>
        !PlacementSession.IsSdRoute ||
        PlacementRoutes.CanAdvanceExFatFilesPage(_choice, _cardStatus is { Complete: true });

    /// <summary>フッタヒント用: 進める理由（カード確認済み / 有効化しない）を出し分ける。</summary>
    public string AdvanceHintKey =>
        !_enabled ? "exfatfiles.hint.readySkipped"
        : PlacementSession.IsSdRoute && _cardStatus is { Complete: true }
            ? "exfatfiles.hint.readyOnCard"
        : CanAdvance ? "exfatfiles.hint.ready"
        : "exfatfiles.hint.wait";

    public override bool IsBusy => _busy;

    public override void OnEnter()
    {
        // 既定の「exFATを有効化する」も含め、表示中の選択を記録する
        // （「10 Express」の確認チェック要否に使う）。
        PlacementSession.SetExFatChoice(_choice);
        if (!_busy && PlacementSession.IsSdRoute)
        {
            RescanDrives();
        }
        else
        {
            ApplyLanguage();
        }
    }

    public override void OnLeave()
    {
        if (_busy)
        {
            _cts?.Cancel();
        }
    }

    private static string? SystemRoot => Path.GetPathRoot(Environment.SystemDirectory);

    private DriveCandidate? SelectedDrive =>
        _selectedDrive >= 0 && _selectedDrive < _drives.Count ? _drives[_selectedDrive] : null;

    private DriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? DriveSafety.Evaluate(drive, SystemRoot, allowFixedDrive: _showAllDrives)
        : DriveVerdict.NotReady;

    // 配置先は FAT32 カードが前提（有効化前は exFAT カードを本体が読めない）。
    // 有効化済み本体向けの配置は「10 Express」で行うため、ここでは
    // exFAT ドライブへの配置は許可しない（旧・下部の確認チェックは廃止）。
    private bool CanInstall =>
        _enabled && !_busy && SelectedDrive is not null &&
        SelectedVerdict == DriveVerdict.Ok;

    /// <summary>選択欄をグレーアウトするか（配置中、または「有効化しない／有効化済み」選択中）。</summary>
    private bool ControlsDisabled => _busy || !_enabled;

    protected override void BuildUi(StackLayout stack)
    {
        AddChoiceRadios(stack);

        if (!PlacementSession.IsSdRoute)
        {
            // FTP 経由: ファイル選択・送信は「9 exFAT」で行う。ここは案内のみ。
            stack.AddBody(
                L.T(_enabled ? "exfatfiles.ftp.body" : "exfatfiles.ftp.skippedBody"), 12);
            if (_enabled)
            {
                stack.AddNotice(ExFatInstallerSource.SdLayout, 12);
            }

            return;
        }

        stack.AddBody(L.T("exfatfiles.body"), 10);

        // --- ドライブ選択（「5 SD card」と同じ安全判定） ---
        var rowY = stack.Y;
        var caption = Theme.Label(L.T("sd.drive.label"), 9.2f);
        caption.Bounds = new Rectangle(0, rowY + 7, 90, 22);
        stack.AddAt(caption, caption.Bounds, 0);

        _driveCombo = Theme.Combo();
        _driveCombo.DrawMode = DrawMode.OwnerDrawFixed;
        _driveCombo.ItemHeight = 24;
        foreach (var drive in _drives)
        {
            _driveCombo.Items.Add(DriveItemText(drive));
        }

        _syncingCombo = true;
        _driveCombo.SelectedIndex = SelectedDrive is null ? -1 : _selectedDrive;
        _syncingCombo = false;
        _driveCombo.Bounds = new Rectangle(94, rowY, 360, 28);
        _driveCombo.DrawItem += OnDriveDrawItem;
        _driveCombo.SelectedIndexChanged += OnDriveSelectionChanged;
        _driveCombo.Enabled = !ControlsDisabled;
        stack.AddAt(_driveCombo, _driveCombo.Bounds, 0);

        var rescan = Theme.SecondaryButton(L.T("sd.drive.rescan"));
        rescan.Bounds = new Rectangle(462, rowY, 194, 32);
        rescan.Enabled = !ControlsDisabled;
        rescan.Click += (_, _) => RescanDrives();
        stack.AddAt(rescan, rescan.Bounds, 0);
        stack.Space(rowY + 38 - stack.Y);

        var showAllBox = Theme.CheckBox(L.T("sd.drive.showAll"));
        showAllBox.Checked = _showAllDrives;
        showAllBox.Enabled = !ControlsDisabled;
        showAllBox.CheckedChanged += (_, _) =>
        {
            _showAllDrives = showAllBox.Checked;
            _driveNotice = null;
            ApplyDriveFilter(SelectedDrive?.RootPath);
            RefreshCardStatus();
            ApplyLanguage();
        };
        stack.Add(showAllBox, 26, 6);

        var driveInfo = Theme.Label(DriveInfoText(), 8.9f, FontStyle.Regular, DriveInfoColor());
        stack.Add(driveInfo, Math.Max(20, StackLayout.Measure(driveInfo.Text, stack.Width, driveInfo.Font)), 8);

        // --- カード上の実地確認（記録ではなくカードの中身） ---
        stack.AddSection(L.T("exfatfiles.card.heading"), 4);
        AddCardStatus(stack);

        // --- インストーラー選択 ---
        stack.AddSeparator(6);
        stack.AddSection(L.T("exfat.file.heading"), 4);
        stack.AddLinkedSmall(
            L.T("sd.exfat.manualNote"), L.T("exfat.source.linkText"),
            ExFatInstallerSource.ThreadUrl, 4);
        PathPickerRow.Add(
            stack,
            L.T("sd.exfat.installer.label"),
            _installerPath,
            ControlsDisabled,
            () => OnPickInstallerClicked(null, EventArgs.Empty),
            path =>
            {
                if (string.Equals(path, _installerPath, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _installerPath = path;
                PlacementSession.SetExFatInstallerPath(path);
                InvalidateExFatPlacement();
                ApplyLanguage();
            });

        var installerCheck = _installerPath is null
            ? null
            : ExFatPlan.ValidateInstaller(_installerPath);
        if (installerCheck is { Ok: true } && _installerPath is not null)
        {
            var selected = L.F(
                "sd.exfat.selected",
                Path.GetFileName(_installerPath),
                ReleaseSource.FormatBytes(new FileInfo(_installerPath).Length));
            var selectedLabel = Theme.Label(selected, 8.6f, FontStyle.Bold, Theme.Accent);
            stack.Add(selectedLabel, Math.Max(20, StackLayout.Measure(selected, stack.Width, selectedLabel.Font)), 8);
        }
        else if (installerCheck is not null)
        {
            var error = L.Format(installerCheck.Error ?? Msg.Of("exfat.error.noFile"));
            var errorLabel = Theme.Label(error, 8.6f, FontStyle.Bold, Theme.Danger);
            stack.Add(errorLabel, Math.Max(20, StackLayout.Measure(error, stack.Width, errorLabel.Font)), 8);
        }
        else
        {
            stack.AddSmall(L.T("sd.exfat.none"), 8);
        }

        if (_cardStatus is not { Complete: true })
        {
            var prompt = Theme.Label(
                L.T(installerCheck is { Ok: true }
                    ? "sd.exfat.selectedNotPlaced"
                    : "sd.exfat.notPlacedYet"),
                9f, FontStyle.Bold, Theme.Danger);
            stack.Add(prompt, Math.Max(20, StackLayout.Measure(prompt.Text, stack.Width, prompt.Font)), 8);
        }

        stack.AddSmall(L.T("sd.exfat.layout"), 2);
        stack.AddNotice(ExFatInstallerSource.SdLayout, 6);

        // --- 付随ファイル選択 ---
        _companions.Build(stack, this, ControlsDisabled, () =>
        {
            InvalidateExFatPlacement();
            ApplyLanguage();
        });

        // --- 配置ボタン＋進捗・状況 ---
        var buttonY = stack.Y;
        _installButton = Theme.PrimaryButton(L.T("exfatfiles.install.button"));
        _installButton.Bounds = new Rectangle(0, buttonY, 300, 42);
        _installButton.Enabled = CanInstall;
        _installButton.Click += OnInstallClicked;
        stack.AddAt(_installButton, _installButton.Bounds, 0);

        var cancel = Theme.SecondaryButton(L.T("s3.cancel"));
        cancel.Bounds = new Rectangle(308, buttonY + 5, 120, 32);
        cancel.Enabled = _busy;
        cancel.Visible = _busy;
        cancel.Click += (_, _) => _cts?.Cancel();
        stack.AddAt(cancel, cancel.Bounds, 0);
        stack.Space(buttonY + 50 - stack.Y);

        _progressBar = Theme.Progress();
        _progressBar.Value = Math.Clamp(_progressValue, 0, 100);
        stack.Add(_progressBar, 16, 6);

        _statusLabel = Theme.Label(
            _statusMessage is { } message ? L.Format(message) : string.Empty,
            9f, FontStyle.Regular, _statusMessage is null ? Theme.Muted : _statusColor);
        stack.Add(_statusLabel, Math.Max(22, StackLayout.Measure(_statusLabel.Text, stack.Width, _statusLabel.Font)), 12);
    }

    /// <summary>
    /// 上部の二択ラジオ（どちらか一方だけ選択できる）。
    /// 「有効化しない／本体はexFAT有効化済み」は配置不要でそのまま進め、
    /// 有効化済みとして記録されるため「10 Express」で確認は要らない。
    /// </summary>
    private void AddChoiceRadios(StackLayout stack)
    {
        AddChoiceRadio(
            stack, ExFatChoice.SkipOrAlreadyActivated,
            "exfatfiles.choice.skipOrAlready", "exfatfiles.choice.skipDesc");
        AddChoiceRadio(
            stack, ExFatChoice.Activate,
            "exfatfiles.enable", "exfatfiles.choice.activateDesc");
        stack.Space(4);
    }

    private void AddChoiceRadio(
        StackLayout stack, ExFatChoice choice, string titleKey, string descKey)
    {
        var radio = Theme.RadioButton(L.T(titleKey));
        radio.Font = Theme.Bold(11f);
        radio.Checked = _choice == choice;
        radio.Enabled = !_busy;
        radio.CheckedChanged += (_, _) =>
        {
            if (!radio.Checked || _choice == choice)
            {
                return;
            }

            _choice = choice;
            PlacementSession.SetExFatChoice(choice);
            RaiseStateChanged();
            ApplyLanguage();
        };
        stack.Add(radio, 26, 2);
        stack.AddSmall(L.T(descKey), 8, indent: 24);
    }

    /// <summary>カード実地確認の結果を 1 行ずつ出す（ある＝緑、無い＝赤）。</summary>
    private void AddCardStatus(StackLayout stack)
    {
        if (SelectedDrive is null || _cardStatus is null)
        {
            stack.AddSmall(L.T("exfatfiles.card.noDrive"), 8);
            return;
        }

        AddStatusLine(
            stack,
            L.T(_cardStatus.InstallerPresent
                ? "exfatfiles.card.installer.present"
                : "exfatfiles.card.installer.missing"),
            _cardStatus.InstallerPresent);
        foreach (var kind in ExFatCompanions.All)
        {
            var present = _cardStatus.PresentCompanions.Contains(kind);
            AddStatusLine(
                stack,
                L.F(
                    present
                        ? "exfatfiles.card.companion.present"
                        : "exfatfiles.card.companion.missing",
                    ExFatCompanions.DisplayName(kind)),
                present);
        }

        if (_cardStatus.Complete)
        {
            var complete = Theme.Label(
                L.T("exfatfiles.card.complete"), 9.2f, FontStyle.Bold, Theme.Accent);
            stack.Add(complete, Math.Max(20, StackLayout.Measure(complete.Text, stack.Width, complete.Font)), 8);
        }
    }

    private static void AddStatusLine(StackLayout stack, string text, bool present)
    {
        var label = Theme.Label(
            text, 9f, FontStyle.Bold, present ? Theme.Accent : Theme.Danger);
        stack.Add(label, Math.Max(20, StackLayout.Measure(text, stack.Width, label.Font)), 2);
    }

    /// <summary>
    /// 選択中ドライブのカードを読み直し、実地確認結果を配置記録へ反映する。
    /// 手動コピー済みの場合もここで「配置済み」として拾える。
    /// 逆にカード上に無い場合は記録も消す。前回の記録が残っていると
    /// 別カード・空カードでも「配置済み」に見えてしまうため、
    /// 記録は常に今挿さっているカードの中身に合わせる。
    /// </summary>
    private void RefreshCardStatus()
    {
        _cardStatus = SelectedDrive is { } drive
            ? ExFatFilesInstaller.CheckCard(drive.RootPath)
            : null;
        if (_cardStatus is not null)
        {
            PlacementSession.MarkExFatPlaced(
                _cardStatus.InstallerPresent, _cardStatus.PresentCompanions);
            SavePlacementRecord();
        }
    }

    private void SavePlacementRecord() =>
        _settings.TrySavePlacementRecord(
            PlacementSession.ExFatInstallerPlaced,
            PlacementSession.PlacedCompanions,
            PlacementSession.PlacedFiles,
            out _);

    /// <summary>
    /// 選択が変わってもカード上の中身は変わらないので、配置記録は消さない。
    /// 進めるかどうかはカード実地確認（_cardStatus）だけで決まる。
    /// 配置し直したい場合は配置ボタンを押せば上書き（退避付き）される。
    /// </summary>
    private void InvalidateExFatPlacement()
    {
        RaiseStateChanged();
    }

    private void OnPickInstallerClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = L.T("exfat.pick.title"),
            Filter = L.T("exfat.pick.filter"),
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var check = ExFatPlan.ValidateInstaller(dialog.FileName);
        if (!check.Ok)
        {
            SetStatus(check.Error ?? Msg.Of("exfat.error.noFile"), Theme.Danger);
            return;
        }

        _installerPath = dialog.FileName;
        PlacementSession.SetExFatInstallerPath(dialog.FileName);
        InvalidateExFatPlacement();
        ApplyLanguage();
    }

    private async void OnInstallClicked(object? sender, EventArgs e)
    {
        if (!_enabled || _busy || SelectedDrive is not { } drive || !CanInstall)
        {
            return;
        }

        var installerPath = _installerPath;
        if (installerPath is not null && !ExFatPlan.ValidateInstaller(installerPath).Ok)
        {
            installerPath = null;
        }

        var companionPlan = _companions.TryPlan(out var companionError);
        if (companionPlan is null)
        {
            SetStatus(companionError, Theme.Danger);
            return;
        }

        if (installerPath is null && companionPlan.IncludedKinds.Count == 0)
        {
            SetStatus(Msg.Of("exfatfiles.nothingSelected"), Theme.Danger);
            return;
        }

        if (installerPath is null)
        {
            var answer = MessageBox.Show(
                this,
                L.T("exfatfiles.confirm.missingInstaller"),
                L.T("exfatfiles.confirm.title"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        if (!companionPlan.Complete)
        {
            var answer = MessageBox.Show(
                this,
                L.F(
                    "exfatfiles.confirm.missingCompanions",
                    string.Join(
                        ", ",
                        companionPlan.MissingKinds.Select(ExFatCompanions.DisplayName))),
                L.T("exfatfiles.confirm.title"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        var totalBytes = (installerPath is null ? 0 : new FileInfo(installerPath).Length) +
                         companionPlan.TotalBytes;
        if (totalBytes > drive.FreeSpace)
        {
            SetStatus(
                Msg.Of("sd.install.failed", "NoSpace", ReleaseSource.FormatBytes(totalBytes)),
                Theme.Danger);
            return;
        }

        var summary = string.Join(
            ", ",
            new[] { installerPath is null ? null : ExFatPlan.ExpectedInstallerName }
                .Concat(companionPlan.IncludedKinds.Select(ExFatCompanions.DisplayName))
                .Where(name => name is not null));
        var confirmText = L.F(
            "exfatfiles.confirm.body", DriveText(drive), summary,
            ReleaseSource.FormatBytes(totalBytes));
        if (companionPlan.IncludedKinds.Contains(ExFatCompanionKind.ProdKeys))
        {
            confirmText += L.T("sd.install.confirm.prodkeys");
        }

        var confirm = MessageBox.Show(
            this,
            confirmText,
            L.T("exfatfiles.confirm.title"),
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.OK)
        {
            SetStatus(Msg.Of("sd.install.canceled"), Theme.Muted);
            return;
        }

        _busy = true;
        _progressValue = 0;
        _cts = new CancellationTokenSource();
        RaiseStateChanged();
        ApplyLanguage();

        try
        {
            var result = await Task.Run(
                () => ExFatFilesInstaller.Install(
                    drive.RootPath,
                    installerPath,
                    companionPlan,
                    DateTime.Now,
                    percent => Post(() =>
                    {
                        _progressValue = percent;
                        if (_progressBar is not null)
                        {
                            _progressBar.Value = percent;
                        }

                        SetStatus(Msg.Of("exfatfiles.install.progress", percent), Theme.Muted);
                    }),
                    message => Post(() => SetStatus(message, Theme.Muted)),
                    _cts.Token),
                _cts.Token).ConfigureAwait(true);

            _cardStatus = result.StatusAfter;
            if (result.Ok)
            {
                _progressValue = 100;
                PlacementSession.MarkExFatPlaced(
                    result.StatusAfter.InstallerPresent,
                    result.StatusAfter.PresentCompanions);
                SavePlacementRecord();
            }

            SetStatus(result.Message, result.Ok ? Theme.Accent : Theme.Danger);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Msg.Of("sd.install.canceled"), Theme.Danger);
            RefreshCardStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus(Msg.Of("sd.install.failed", ex.GetType().Name, ex.Message), Theme.Danger);
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    // ---- ドライブ選択（「5 SD card」と同じ安全判定・表示） ----

    private static string DriveText(DriveCandidate drive) => L.F(
        "sd.drive.summary",
        SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
        ReleaseSource.FormatBytes(drive.TotalSize),
        ReleaseSource.FormatBytes(drive.FreeSpace),
        string.IsNullOrWhiteSpace(drive.FileSystem) ? "-" : drive.FileSystem,
        string.IsNullOrWhiteSpace(drive.Label) ? "-" : drive.Label);

    private static string DriveItemText(DriveCandidate drive)
    {
        var category = DriveFilter.Classify(drive, SystemRoot);
        return category is DriveCategory.Candidate or DriveCategory.Fixed
            ? DriveText(drive)
            : DriveText(drive) + " — " + L.F("sd.drive.cannotSelect", L.T(ReasonKey(category)));
    }

    private static string ReasonKey(DriveCategory category) => category switch
    {
        DriveCategory.System => "sd.drive.reason.system",
        DriveCategory.Network => "sd.drive.reason.network",
        DriveCategory.NoMedia => "sd.drive.reason.noMedia",
        _ => "sd.drive.reason.other",
    };

    private void OnDriveDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _drives.Count)
        {
            return;
        }

        var drive = _drives[e.Index];
        var selectable = DriveFilter.IsSelectable(drive, SystemRoot);
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(
            selected ? SystemColors.Highlight : SystemColors.Window);
        e.Graphics.FillRectangle(background, e.Bounds);
        var fore = !selectable
            ? SystemColors.GrayText
            : selected ? SystemColors.HighlightText : Theme.Ink;
        TextRenderer.DrawText(
            e.Graphics,
            DriveItemText(drive),
            _driveCombo?.Font ?? Theme.Body(9.5f),
            new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
            fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    private void OnDriveSelectionChanged(object? sender, EventArgs e)
    {
        if (_syncingCombo || _driveCombo is null)
        {
            return;
        }

        var index = _driveCombo.SelectedIndex;
        if (index >= 0 && index < _drives.Count &&
            !DriveFilter.IsSelectable(_drives[index], SystemRoot))
        {
            var drive = _drives[index];
            _driveNotice = Msg.Of(
                "sd.drive.unselectable",
                SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
                L.T(ReasonKey(DriveFilter.Classify(drive, SystemRoot))));
            ApplyLanguage();
            return;
        }

        _selectedDrive = index;
        _driveNotice = null;
        RefreshCardStatus();
        ApplyLanguage();
        RaiseStateChanged();
    }

    private string DriveInfoText()
    {
        if (SelectedDrive is not { } drive)
        {
            var hasCandidate = _drives.Any(d =>
                DriveFilter.Classify(d, SystemRoot) == DriveCategory.Candidate);
            var guidance = L.T(hasCandidate ? "sd.drive.pickOne" : "sd.drive.none");
            return _driveNotice is { } notice
                ? L.Format(notice) + "\r\n" + guidance
                : guidance;
        }

        var note = SelectedVerdict switch
        {
            DriveVerdict.Blocked => L.T("sd.drive.blocked"),
            DriveVerdict.NotReady => L.T("sd.drive.notReady"),
            DriveVerdict.NeedsExFatConfirmation => L.T("sd.drive.exfatWarn"),
            _ when DriveSafety.IsFat32(drive) => L.T("sd.drive.fat32ok"),
            _ => L.F("sd.drive.otherFs", drive.FileSystem),
        };
        var text = DriveText(drive) + "\r\n" + note;
        if (DriveFilter.Classify(drive, SystemRoot) == DriveCategory.Fixed)
        {
            text += "\r\n" + L.T("sd.drive.fixedWarn");
        }

        if (_driveNotice is { } n)
        {
            text += "\r\n" + L.Format(n);
        }

        return text;
    }

    private Color DriveInfoColor() => SelectedVerdict switch
    {
        DriveVerdict.Ok => Theme.Accent,
        _ => Theme.Danger,
    };

    private void RescanDrives(string? preserveRootPath = null)
    {
        if (_busy)
        {
            return;
        }

        var previousRoot = preserveRootPath ?? SelectedDrive?.RootPath;
        _allDrives.Clear();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                _allDrives.Add(new DriveCandidate(
                    drive.RootDirectory.FullName,
                    drive.IsReady ? drive.VolumeLabel : string.Empty,
                    drive.DriveType.ToString(),
                    drive.IsReady ? drive.DriveFormat : string.Empty,
                    drive.IsReady ? drive.TotalSize : 0,
                    drive.IsReady ? drive.AvailableFreeSpace : 0,
                    drive.IsReady));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 読めないドライブは候補から外す。
            }
        }

        _driveNotice = null;
        ApplyDriveFilter(previousRoot);
        RefreshCardStatus();
        ApplyLanguage();
        RaiseStateChanged();
    }

    private void ApplyDriveFilter(string? preserveRootPath)
    {
        _drives = DriveFilter.Filter(_allDrives, SystemRoot, _showAllDrives).ToList();
        _selectedDrive = DriveFilter.ResolveSelection(_drives, SystemRoot, preserveRootPath);
        if (!string.IsNullOrEmpty(preserveRootPath) && _selectedDrive < 0)
        {
            _driveNotice = Msg.Of("sd.drive.selectionCleared");
        }
    }

    private void UpdateInstallButton()
    {
        if (_installButton is not null)
        {
            _installButton.Enabled = CanInstall;
        }
    }

    private void SetStatus(Msg message, Color color)
    {
        _statusMessage = message;
        _statusColor = color;
        if (_statusLabel is not null && !_statusLabel.IsDisposed)
        {
            _statusLabel.Text = L.Format(message);
            _statusLabel.ForeColor = color;
            // 配置済みラベルは実寸（幅・フォントとも拡大済み）で測る。
            _statusLabel.Height = Math.Max(
                Theme.S(20), StackLayout.Measure(_statusLabel.Text, _statusLabel.Width, _statusLabel.Font));
        }
    }

    private void Post(Action action)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(action);
        }
        else
        {
            action();
        }
    }
}
