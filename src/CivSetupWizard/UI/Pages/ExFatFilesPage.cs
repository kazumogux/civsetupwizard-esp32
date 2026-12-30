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
/// 「exFATファイル」: exFAT 有効化に必要なファイル一式
/// （インストーラー .nro ＋ prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/）の
/// 選択と SD カードへの配置を行う専用ページ。
/// 「SD準備」で選択済みのドライブを自動引き継ぎし、1 行コンパクトバーで表示する。
/// </summary>
internal sealed class ExFatFilesPage : WizardPage
{
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private readonly ExFatCompanionPicker _companions = new();
    private readonly DrivePickerSection _drivePicker = new();
    private string? _installerPath;
    private ExFatChoice _choice =
        PlacementSession.ExFatChoice == ExFatChoice.SkipOrAlreadyActivated
            ? ExFatChoice.SkipOrAlreadyActivated
            : ExFatChoice.Activate;
    private bool _busy;
    private int _progressValue;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private ExFatCardStatus? _cardStatus;
    private CancellationTokenSource? _cts;

    private Button? _installButton;
    private ProgressBar? _progressBar;
    private Label? _statusLabel;
    private int _installButtonY;

    public override string ChipKey => "chip.exfatFiles";

    public override WizardStepId StepId => WizardStepId.ExFatFiles;

    public override string TitleKey => "exfatfiles.title";

    public override string DescriptionKey => "exfatfiles.desc";

    private bool _enabled => _choice == ExFatChoice.Activate;

    public override bool CanAdvance =>
        !PlacementSession.IsSdRoute ||
        PlacementRoutes.CanAdvanceExFatFilesPage(_choice, _cardStatus is { Complete: true });

    protected override bool HasAdvanceRequirement => PlacementSession.IsSdRoute;

    protected override string? GetAdvanceRequirementText()
    {
        if (CanAdvance)
        {
            return null;
        }

        if (SelectedDrive is null || _cardStatus is null)
        {
            return L.T("req.exfatFiles.noDrive");
        }

        var missing = new List<string>();
        if (!_cardStatus.InstallerPresent)
        {
            missing.Add(ExFatPlan.ExpectedInstallerName);
        }

        foreach (var kind in ExFatCompanions.All)
        {
            if (!_cardStatus.PresentCompanions.Contains(kind))
            {
                missing.Add(ExFatCompanions.DisplayName(kind));
            }
        }

        return L.F("req.exfatFiles.missing", string.Join(", ", missing));
    }

    protected override int? GetAdvanceTargetY() => SelectedDrive is null ? 0 : _installButtonY;

    public string AdvanceHintKey =>
        !_enabled ? "exfatfiles.hint.readySkipped"
        : PlacementSession.IsSdRoute && _cardStatus is { Complete: true }
            ? "exfatfiles.hint.readyOnCard"
        : CanAdvance ? "exfatfiles.hint.ready"
        : "exfatfiles.hint.wait";

    public override bool IsBusy => _busy;

    private static string? SystemRoot => DrivePickerSection.SystemRoot;

    private DriveCandidate? SelectedDrive => _drivePicker.SelectedDrive;

    private DriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? DriveSafety.Evaluate(drive, SystemRoot, allowFixedDrive: _drivePicker.ShowAllDrives)
        : DriveVerdict.NotReady;

    private bool CanInstall =>
        _enabled && !_busy && SelectedDrive is not null &&
        SelectedVerdict == DriveVerdict.Ok;

    private bool ControlsDisabled => _busy || !_enabled;

    public override void OnEnter()
    {
        if (PlacementSession.ExFatChoice is ExFatChoice.Activate or ExFatChoice.SkipOrAlreadyActivated)
        {
            _choice = PlacementSession.ExFatChoice;
        }
        else
        {
            PlacementSession.SetExFatChoice(_choice);
        }

        if (!_busy && PlacementSession.IsSdRoute)
        {
            RescanDrives(PlacementSession.SelectedSdDriveRoot);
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

    protected override void BuildUi(StackLayout stack)
    {
        AddChoiceRadios(stack);

        if (!PlacementSession.IsSdRoute)
        {
            stack.AddBody(
                L.T(_enabled ? "exfatfiles.ftp.body" : "exfatfiles.ftp.skippedBody"), 12);
            if (_enabled)
            {
                stack.AddNotice(ExFatInstallerSource.SdLayout, 12);
            }

            return;
        }

        stack.AddBody(L.T("exfatfiles.body"), 10);

        // --- ドライブ選択（SD準備から引き継ぎ済みなら 1 行コンパクトバー） ---
        _drivePicker.Build(
            stack,
            disabled: ControlsDisabled,
            compactWhenSelected: true,
            infoText: DriveInfoText(),
            infoColor: DriveInfoColor(),
            onDriveChanged: () =>
            {
                PlacementSession.SetSelectedSdDriveRoot(SelectedDrive?.RootPath);
                RefreshCardStatus();
                ApplyLanguage();
                RaiseStateChanged();
            },
            onRescanRequested: () => RescanDrives(),
            onRebuildRequested: ApplyLanguage);

        // --- カード上の実地確認 ---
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
        _installButtonY = buttonY;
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
        radio.Font = Theme.Bold(10.5f);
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
        stack.Add(radio, 24, 2);
        stack.AddSmall(L.T(descKey), 6, indent: 24);
    }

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
            "exfatfiles.confirm.body", DrivePickerSection.DriveText(drive), summary,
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

    private string DriveInfoText()
    {
        if (SelectedDrive is not { } drive)
        {
            var guidance = L.T(_drivePicker.HasCandidate ? "sd.drive.pickOne" : "sd.drive.none");
            return _drivePicker.DriveNotice is { } notice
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
        var text = note;
        if (DriveFilter.Classify(drive, SystemRoot) == DriveCategory.Fixed)
        {
            text += "\r\n" + L.T("sd.drive.fixedWarn");
        }

        if (_drivePicker.DriveNotice is { } n)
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

    private bool _scanning;

    private async void RescanDrives(string? preserveRootPath = null)
    {
        if (_busy || _scanning)
        {
            return;
        }

        // ドライブ列挙とカード確認は、応答の遅い SD リーダーで
        // UI スレッドを固めないようバックグラウンドで実行する。
        _scanning = true;
        try
        {
            await Task.Run(() =>
            {
                _drivePicker.Rescan(preserveRootPath);
                RefreshCardStatus();
            });
        }
        finally
        {
            _scanning = false;
        }

        if (IsDisposed)
        {
            return;
        }

        ApplyLanguage();
        RaiseStateChanged();
    }

    private void SetStatus(Msg message, Color color)
    {
        _statusMessage = message;
        _statusColor = color;
        if (_statusLabel is not null && !_statusLabel.IsDisposed)
        {
            _statusLabel.Text = L.Format(message);
            _statusLabel.ForeColor = color;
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
