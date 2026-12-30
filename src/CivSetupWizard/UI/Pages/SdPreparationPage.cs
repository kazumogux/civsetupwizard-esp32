using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Downloads;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.SdCard;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「SD準備」: kaiHEN の自動ダウンロードと SD カードへの配置。
/// ドライブ選択は共通の DrivePickerSection を使用し、選んだドライブを
/// 次の「exFATファイル」ページへ自動引き継ぎする。
/// ソフト選択はモーダルダイアログ（HomebrewPickerDialog）へ分離し、
/// 既FAT32時のフォーマットUIや手動チェック・詳細オプションを折りたたんで
/// ページ全体の縦長スクロールを大幅に圧縮した。
/// </summary>
internal sealed class SdPreparationPage : WizardPage
{
    private readonly HttpDownloader _downloader;
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private readonly DrivePickerSection _drivePicker = new();

    private IReadOnlyList<HomebrewApp> Catalog => HomebrewResources.Catalog
        .Where(app => HomebrewStateResolver.AvailabilityOf(app) ==
                      HomebrewAvailability.Installable)
        .ToList();

    private Msg? _catalogStatusMessage;
    private Color _catalogStatusColor = Theme.Muted;
    private readonly HashSet<string> _selectedAppIds = new(StringComparer.OrdinalIgnoreCase);
    private string? _localNroPath;
    private readonly bool[] _manualChecks = new bool[2];
    private KaihenCardStatus? _cardStatus;
    private string? _installedRoot;
    private bool _busy;
    private bool _formatting;
    private bool _formatDone;
    private bool _kaihenCached;
    private bool _s2Cached;
    private bool _installed;
    private bool _includeS2 = true;
    private bool _exFatConfirmed;
    private bool _showOptions;
    private bool _showManual;
    private int _installProgressValue;
    private Msg? _formatStatusMessage;
    private Color _formatStatusColor = Theme.Muted;
    private Msg? _installStatusMessage;
    private Color _installStatusColor = Theme.Muted;
    private bool _scrollToFormat;
    private bool _scrollToInstall;
    private CancellationTokenSource? _cts;

    private Button? _installButton;
    private Button? _formatButton;
    private ProgressBar? _formatProgressBar;
    private Label? _formatStatus;
    private ProgressBar? _installProgressBar;
    private Label? _installStatus;
    private int _installButtonY;
    private int _manualSectionY;

    public SdPreparationPage(HttpDownloader downloader)
    {
        _downloader = downloader;
    }

    public override string ChipKey => "chip.connect";

    public override WizardStepId StepId => WizardStepId.SdPreparation;

    public override string TitleKey => "s5.title";

    public override string DescriptionKey => "s5.desc";

    public override bool CanAdvance => PlacementRoutes.CanAdvanceSdPreparation(
        _cardStatus is { Complete: true },
        _manualChecks[0],
        _installed && _installedRoot is not null &&
            string.Equals(_installedRoot, SelectedDrive?.RootPath, StringComparison.OrdinalIgnoreCase),
        _manualChecks[1]);

    protected override bool HasAdvanceRequirement => true;

    private bool InstalledThisSession =>
        _installed && _installedRoot is not null &&
        string.Equals(_installedRoot, SelectedDrive?.RootPath, StringComparison.OrdinalIgnoreCase);

    protected override string? GetAdvanceRequirementText()
    {
        if (CanAdvance)
        {
            return null;
        }

        var cardOk = _cardStatus is { Complete: true } || _manualChecks[0];
        var versionOk = InstalledThisSession || _manualChecks[1];
        return (cardOk, versionOk) switch
        {
            (true, false) => L.T("req.s5.needVersion"),
            (false, true) => L.T("req.s5.needCard"),
            _ => L.T("req.s5.needBoth"),
        };
    }

    protected override Action? GetAdvanceJumpAction()
    {
        if (CanAdvance)
        {
            return null;
        }

        var cardOk = _cardStatus is { Complete: true } || _manualChecks[0];
        var versionOk = InstalledThisSession || _manualChecks[1];
        if (cardOk && !versionOk)
        {
            return () =>
            {
                if (!_showManual)
                {
                    _showManual = true;
                    RequestScrollToBottom();
                    ApplyLanguage();
                }
                else
                {
                    ScrollBodyToLogicalY(_manualSectionY);
                }
            };
        }

        return () => ScrollBodyToLogicalY(_installButtonY);
    }

    public string AdvanceHintKey =>
        CanAdvance && _cardStatus is { Complete: true } && !_manualChecks[0]
            ? "s5.hint.readyOnCard"
            : CanAdvance ? "s5.hint.ready" : "s5.hint.wait";

    public override bool IsBusy => _busy;

    private static string? SystemRoot => DrivePickerSection.SystemRoot;

    private DriveCandidate? SelectedDrive => _drivePicker.SelectedDrive;

    private DriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? DriveSafety.Evaluate(drive, SystemRoot, allowFixedDrive: _drivePicker.ShowAllDrives)
        : DriveVerdict.NotReady;

    private bool CanInstall =>
        !_busy && SelectedDrive is not null &&
        (SelectedVerdict == DriveVerdict.Ok ||
         (SelectedVerdict == DriveVerdict.NeedsExFatConfirmation && _exFatConfirmed));

    public override void OnEnter()
    {
        _selectedAppIds.Clear();
        _selectedAppIds.UnionWith(PlacementSession.SelectedAppIds);
        RefreshCacheState();
        if (!_busy)
        {
            RescanDrives(PlacementSession.SelectedSdDriveRoot);
        }

        if (!_busy && HomebrewCatalogSession.TryBeginAutoRefresh())
        {
            _ = RefreshCatalogAsync();
        }
    }

    private async Task RefreshCatalogAsync()
    {
        _catalogStatusMessage = Msg.Of("apps.list.refreshing");
        _catalogStatusColor = Theme.Muted;
        Post(ApplyLanguage);
        HomebrewResources.CatalogRefreshResult result;
        try
        {
            result = await HomebrewResources.RefreshCatalogAsync(CancellationToken.None)
                .ConfigureAwait(true);
        }
        finally
        {
            HomebrewCatalogSession.EndRefresh();
        }

        _catalogStatusMessage = result.Ok
            ? Msg.Of("apps.list.updated", result.Count, result.Added)
            : Msg.Of("apps.list.failed", result.Error ?? "HTTP");
        _catalogStatusColor = result.Ok ? Theme.Accent : Theme.Danger;
        if (!_busy)
        {
            Post(ApplyLanguage);
        }
    }

    private void RefreshCacheState()
    {
        var downloader = new PinnedDownloader();
        _kaihenCached = downloader.TryGetCached(PlacementSession.CurrentSelection.Kaihen, out _);
        _s2Cached = downloader.TryGetCached(PlacementSession.CurrentSelection.AutoloaderS2, out _);
    }

    private string CacheStatusText() => L.F(
        "sd.cache.status",
        L.T(_kaihenCached ? "sd.cache.yes" : "sd.cache.no"),
        L.T(_s2Cached ? "sd.cache.yes" : "sd.cache.no"),
        new PinnedDownloader().CacheDirectory);

    public override void OnLeave()
    {
        if (_busy)
        {
            _cts?.Cancel();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddBody(L.T("s5.body"), 6);
        var pinLabel = Theme.Label(
            L.F("sd.pin.line", PlacementSession.CurrentSelection.Kaihen.Version, PlacementSession.CurrentSelection.Esp32Package.Version),
            9f, FontStyle.Bold, Theme.Accent);
        stack.Add(pinLabel, Math.Max(20, StackLayout.Measure(pinLabel.Text, stack.Width, pinLabel.Font)), 8);

        if (!PlacementSession.IsSdRoute)
        {
            var ftpBadge = Theme.Label(L.T("sd.route.ftpBadge"), 8.8f, FontStyle.Bold, Theme.AccentDark);
            stack.Add(ftpBadge, Math.Max(20, StackLayout.Measure(ftpBadge.Text, stack.Width, ftpBadge.Font)), 8);
        }

        // 1. ドライブ選択（共通コンポーネント）
        _drivePicker.Build(
            stack,
            disabled: _busy,
            compactWhenSelected: false,
            infoText: DriveInfoText(),
            infoColor: DriveInfoColor(),
            onDriveChanged: () =>
            {
                _exFatConfirmed = false;
                _formatDone = false;
                PlacementSession.SetSelectedSdDriveRoot(SelectedDrive?.RootPath);
                RefreshCardStatus();
                ApplyLanguage();
                RaiseStateChanged();
            },
            onRescanRequested: () => RescanDrives(),
            onRebuildRequested: ApplyLanguage);

        if (SelectedVerdict == DriveVerdict.NeedsExFatConfirmation)
        {
            stack.AddCheckNotice(
                L.T("sd.drive.exfatCheck"), L.T("sd.drive.exfatNote"), out var exFatBox, 8);
            exFatBox.Checked = _exFatConfirmed;
            exFatBox.Enabled = !_busy;
            exFatBox.CheckedChanged += (_, _) =>
            {
                _exFatConfirmed = exFatBox.Checked;
                UpdateInstallButton();
            };
        }

        // 2. FAT32 フォーマット（既FAT32 かつ待機中のときは非表示にして画面をすっきりさせる）
        var formatVerdict = SelectedDrive is { } fd
            ? SdFormat.Evaluate(fd, SystemRoot)
            : SdFormatVerdict.NotReady;
        var showFormatBlock = _formatting || _formatDone ||
            formatVerdict == SdFormatVerdict.Allowed ||
            (SelectedDrive is not null && formatVerdict == SdFormatVerdict.Blocked && !DriveSafety.IsFat32(SelectedDrive));

        if (showFormatBlock)
        {
            var formatY = stack.Y;
            _formatButton = Theme.SecondaryButton(L.T("sd.format.button"));
            _formatButton.Bounds = new Rectangle(0, formatY, 220, 34);
            _formatButton.Enabled = !_busy && formatVerdict == SdFormatVerdict.Allowed;
            _formatButton.Click += OnFormatClicked;
            stack.AddAt(_formatButton, _formatButton.Bounds, 0);

            var formatNoteText = formatVerdict switch
            {
                SdFormatVerdict.AlreadyFat32 => L.T("sd.format.already"),
                SdFormatVerdict.Blocked => L.T("sd.format.blocked"),
                SdFormatVerdict.Allowed when SelectedDrive is { } ld && SdFormat.IsLargeCard(ld) =>
                    L.T("sd.format.largeWarn"),
                _ => string.Empty,
            };
            if (formatNoteText.Length > 0)
            {
                var formatNote = Theme.Label(formatNoteText, 8.8f, FontStyle.Regular,
                    formatVerdict == SdFormatVerdict.AlreadyFat32 ? Theme.Accent : Theme.Danger);
                var noteH = Math.Max(34, StackLayout.Measure(formatNoteText, stack.Width - 232, formatNote.Font) + 4);
                formatNote.Bounds = new Rectangle(232, formatY + 2, stack.Width - 232, noteH);
                stack.AddAt(formatNote, formatNote.Bounds, 0);
                stack.Space(formatY + Math.Max(40, noteH + 6) - stack.Y);
            }
            else
            {
                stack.Space(formatY + 40 - stack.Y);
            }

            if (_formatting || _formatStatusMessage is not null)
            {
                if (_scrollToFormat)
                {
                    _scrollToFormat = false;
                    RequestScrollTo(Math.Max(0, formatY - 8));
                }

                var formatBarY = stack.Y;
                _formatProgressBar = Theme.Progress();
                _formatProgressBar.Bounds = new Rectangle(0, formatBarY + 4, stack.Width - 132, 16);
                if (_formatting)
                {
                    _formatProgressBar.Style = ProgressBarStyle.Marquee;
                }
                else
                {
                    _formatProgressBar.Value = _formatDone ? 100 : 0;
                }

                stack.AddAt(_formatProgressBar, _formatProgressBar.Bounds, 0);

                var formatCancel = Theme.SecondaryButton(L.T("s3.cancel"));
                formatCancel.Bounds = new Rectangle(stack.Width - 120, formatBarY, 120, 32);
                formatCancel.Enabled = _formatting;
                formatCancel.Visible = _formatting;
                formatCancel.Click += (_, _) => _cts?.Cancel();
                stack.AddAt(formatCancel, formatCancel.Bounds, 0);
                stack.Space(formatBarY + 36 - stack.Y);

                _formatStatus = Theme.Label(
                    _formatStatusMessage is { } fm ? L.Format(fm) : string.Empty,
                    9f, FontStyle.Regular, _formatStatusMessage is null ? Theme.Muted : _formatStatusColor);
                stack.Add(_formatStatus, Math.Max(20, StackLayout.Measure(_formatStatus.Text, stack.Width, _formatStatus.Font)), 10);
            }
            else
            {
                _formatProgressBar = null;
                _formatStatus = null;
            }
        }
        else
        {
            _formatButton = null;
            _formatProgressBar = null;
            _formatStatus = null;
        }

        // 3. SD カード経由: 一緒に配置するソフト（1行サマリー＋モーダル選択ダイアログ）
        if (PlacementSession.IsSdRoute)
        {
            stack.AddSeparator(8);
            stack.AddSection(L.T("sd.apps.title"), 4);

            var selectedNames = Catalog
                .Where(app => _selectedAppIds.Contains(app.Id))
                .Select(app => app.Name)
                .ToList();
            var summaryText = selectedNames.Count == 0
                ? L.T("sd.apps.summary.none")
                : L.F("sd.apps.summary.some", selectedNames.Count,
                    string.Join(", ", selectedNames.Take(5)) + (selectedNames.Count > 5 ? " …" : string.Empty));
            var summaryLabel = Theme.Label(
                summaryText, 9f,
                selectedNames.Count > 0 ? FontStyle.Bold : FontStyle.Regular,
                selectedNames.Count > 0 ? Theme.Accent : Theme.Muted);
            stack.Add(summaryLabel, Math.Max(20, StackLayout.Measure(summaryLabel.Text, stack.Width, summaryLabel.Font)), 6);

            var appsBtnY = stack.Y;
            var openPicker = Theme.SecondaryButton(L.T("sd.apps.openPicker"));
            openPicker.Bounds = new Rectangle(0, appsBtnY, 210, 32);
            openPicker.Enabled = !_busy;
            openPicker.Click += OnOpenAppPickerClicked;
            stack.AddAt(openPicker, openPicker.Bounds, 0);

            var pickLocal = Theme.SecondaryButton(L.T("sd.local.pick"));
            pickLocal.Bounds = new Rectangle(220, appsBtnY, 240, 32);
            pickLocal.Enabled = !_busy;
            pickLocal.Click += OnPickLocalClicked;
            stack.AddAt(pickLocal, pickLocal.Bounds, 0);
            stack.Space(appsBtnY + 38 - stack.Y);

            if (_localNroPath is not null)
            {
                stack.AddSmall(L.F("sd.local.selected", Path.GetFileName(_localNroPath)), 4);
            }

            if (_catalogStatusMessage is { } catalogStatus)
            {
                var statusLabel = Theme.Label(
                    L.Format(catalogStatus), 8.4f, FontStyle.Regular, _catalogStatusColor);
                stack.Add(statusLabel,
                    Math.Max(18, StackLayout.Measure(statusLabel.Text, stack.Width, statusLabel.Font)), 6);
            }
        }

        // 4. 詳細オプション（S2.nro / キャッシュ — 既定折りたたみ）
        stack.AddToggleLink(
            L.T(_showOptions ? "sd.options.hide" : "sd.options.show"),
            () =>
            {
                _showOptions = !_showOptions;
                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: _showOptions ? 4 : 8);

        if (_showOptions)
        {
            var s2Box = Theme.CheckBox(L.T("sd.s2.check"));
            s2Box.Checked = _includeS2;
            s2Box.Enabled = !_busy;
            s2Box.CheckedChanged += (_, _) => { _includeS2 = s2Box.Checked; RecordSelections(); };
            stack.AddAt(s2Box, new Rectangle(14, stack.Y, stack.Width - 14, 24), 4);

            var cacheLabel = Theme.Label(CacheStatusText(), 8.6f, FontStyle.Regular,
                _kaihenCached ? Theme.Accent : Theme.Muted);
            var cacheH = Math.Max(18, StackLayout.Measure(cacheLabel.Text, stack.Width - 14, cacheLabel.Font));
            stack.AddAt(cacheLabel, new Rectangle(14, stack.Y, stack.Width - 14, cacheH), 4);

            var cacheLink = Theme.Link(L.T("dl.cache.openFolder"));
            cacheLink.Bounds = new Rectangle(14, stack.Y, 320, 22);
            cacheLink.LinkClicked += (_, _) => new PinnedDownloader().OpenCacheFolder();
            stack.AddAt(cacheLink, cacheLink.Bounds, 8);
        }

        // 5. 配置ボタン＋進捗・状況
        stack.AddSeparator(8);
        var buttonY = stack.Y;
        _installButtonY = buttonY;
        if (_scrollToInstall)
        {
            _scrollToInstall = false;
            RequestScrollTo(Math.Max(0, buttonY - 8));
        }

        _installButton = Theme.PrimaryButton(L.T("sd.install.button"));
        _installButton.Bounds = new Rectangle(0, buttonY, 300, 42);
        _installButton.Enabled = CanInstall;
        _installButton.Click += OnInstallClicked;
        stack.AddAt(_installButton, _installButton.Bounds, 0);

        var installCancel = Theme.SecondaryButton(L.T("s3.cancel"));
        installCancel.Bounds = new Rectangle(308, buttonY + 5, 120, 32);
        installCancel.Enabled = _busy && !_formatting;
        installCancel.Visible = _busy && !_formatting;
        installCancel.Click += (_, _) => _cts?.Cancel();
        stack.AddAt(installCancel, installCancel.Bounds, 0);
        stack.Space(buttonY + 48 - stack.Y);

        _installProgressBar = Theme.Progress();
        _installProgressBar.Value = Math.Clamp(_installProgressValue, 0, 100);
        stack.Add(_installProgressBar, 16, 6);

        _installStatus = Theme.Label(
            _installStatusMessage is { } im ? L.Format(im) : string.Empty,
            9f, FontStyle.Regular, _installStatusMessage is null ? Theme.Muted : _installStatusColor);
        stack.Add(_installStatus, Math.Max(20, StackLayout.Measure(_installStatus.Text, stack.Width, _installStatus.Font)), 10);

        // 6. カード上の実地確認
        stack.AddSection(L.T("s5.card.heading"), 4);
        if (SelectedDrive is null || _cardStatus is null)
        {
            stack.AddSmall(L.T("s5.card.noDrive"), 8);
        }
        else if (_cardStatus.Complete)
        {
            var complete = Theme.Label(
                L.T("s5.card.complete"), 9.2f, FontStyle.Bold, Theme.Accent);
            stack.Add(complete, Math.Max(20, StackLayout.Measure(complete.Text, stack.Width, complete.Font)), 8);
        }
        else
        {
            var missing = Theme.Label(
                L.F("s5.card.missing", string.Join(", ", _cardStatus.MissingFiles)),
                9.2f, FontStyle.Bold, Theme.Danger);
            stack.Add(missing, Math.Max(20, StackLayout.Measure(missing.Text, stack.Width, missing.Font)), 8);
        }

        // 7. 手動配置チェック（自動配置済みなら不要なので非表示、未完時のみ折りたたみ）
        if (!CanAdvance || _manualChecks[0] || _manualChecks[1])
        {
            _manualSectionY = stack.Y;
            var manualOpen = _showManual || _manualChecks[0] || _manualChecks[1] ||
                             (_cardStatus is { Complete: true } && !_installed);
            stack.AddToggleLink(
                L.T(manualOpen ? "sd.manual.hide" : "sd.manual.show"),
                () =>
                {
                    _showManual = !_showManual;
                    if (_showManual)
                    {
                        RequestScrollToBottom();
                    }

                    BeginInvoke(new Action(ApplyLanguage));
                },
                gapAfter: 4);

            if (manualOpen)
            {
                stack.AddSmall(L.T("sd.install.manualNote"), 6, indent: 14);
                AddCheck(stack, 0, "s5.check.sd");
                AddCheck(stack, 1, "s5.check.version");
            }
        }
    }

    private void OnOpenAppPickerClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        using var dialog = new HomebrewPickerDialog(Catalog, _selectedAppIds);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var changed = !_selectedAppIds.SetEquals(dialog.SelectedIds);
        _selectedAppIds.Clear();
        _selectedAppIds.UnionWith(dialog.SelectedIds);
        RecordSelections();
        if (changed)
        {
            InvalidatePlacement();
        }

        ApplyLanguage();
    }

    private void RecordSelections() =>
        PlacementSession.SetSdSelections(_selectedAppIds, _localNroPath, _includeS2);

    private void InvalidatePlacement()
    {
        var hadRecord = PlacementSession.PlacedFiles.Count > 0;
        PlacementSession.InvalidateSdFilesPlaced();
        _settings.TrySavePlacementRecord(
            PlacementSession.ExFatInstallerPlaced,
            PlacementSession.PlacedCompanions,
            PlacementSession.PlacedFiles,
            out _);
        if (_installed)
        {
            _installed = false;
            _installedRoot = null;
        }

        if (hadRecord)
        {
            SetInstallStatus(Msg.Of("sd.placement.changed"), Theme.Danger);
        }
    }

    private void OnPickLocalClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = L.T("apps.pick.title"),
            Filter = L.T("apps.pick.filter"),
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _localNroPath = dialog.FileName;
            RecordSelections();
            InvalidatePlacement();
            ApplyLanguage();
        }
    }

    private void AddCheck(StackLayout stack, int index, string key)
    {
        var autoSatisfied = index == 0
            ? _cardStatus is { Complete: true }
            : InstalledThisSession;
        stack.AddRequiredCheck(
            L.T(key),
            isChecked: autoSatisfied || _manualChecks[index],
            enabled: !autoSatisfied && !_busy,
            onChanged: isChecked =>
            {
                _manualChecks[index] = isChecked;
                RaiseStateChanged();
            },
            out _,
            gapAfter: 6,
            indent: 14);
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

        var info = DrivePickerSection.DriveText(drive);
        var note = SelectedVerdict switch
        {
            DriveVerdict.Blocked => L.T("sd.drive.blocked"),
            DriveVerdict.NotReady => L.T("sd.drive.notReady"),
            DriveVerdict.NeedsExFatConfirmation => L.T("sd.drive.exfatWarn"),
            _ when DriveSafety.IsFat32(drive) => L.T("sd.drive.fat32ok"),
            _ => L.F("sd.drive.otherFs", drive.FileSystem),
        };
        var text = info + "\r\n" + note;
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

        PlacementSession.SetSelectedSdDriveRoot(SelectedDrive?.RootPath);
        ApplyLanguage();
        RaiseStateChanged();
    }

    private void RefreshCardStatus()
    {
        _cardStatus = SelectedDrive is { } drive
            ? KaihenCardCheck.CheckCard(drive.RootPath)
            : null;
    }

    private void UpdateInstallButton()
    {
        if (_installButton is not null)
        {
            _installButton.Enabled = CanInstall;
        }
    }

    private void SetFormatStatus(Msg message, Color color)
    {
        _formatStatusMessage = message;
        _formatStatusColor = color;
        if (_formatStatus is not null)
        {
            _formatStatus.Text = L.Format(message);
            _formatStatus.ForeColor = color;
        }
    }

    private void SetInstallStatus(Msg message, Color color)
    {
        _installStatusMessage = message;
        _installStatusColor = color;
        if (_installStatus is not null)
        {
            _installStatus.Text = L.Format(message);
            _installStatus.ForeColor = color;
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

    private async void OnFormatClicked(object? sender, EventArgs e)
    {
        if (_busy || SelectedDrive is not { } drive)
        {
            return;
        }

        var verdict = SdFormat.Evaluate(drive, SystemRoot);
        if (verdict != SdFormatVerdict.Allowed)
        {
            SetFormatStatus(
                Msg.Of(verdict == SdFormatVerdict.AlreadyFat32 ? "sd.format.already" : "sd.format.blocked"),
                verdict == SdFormatVerdict.AlreadyFat32 ? Theme.Accent : Theme.Danger);
            return;
        }

        if (!ShowFormatConfirmDialog(drive))
        {
            return;
        }

        _busy = true;
        _formatting = true;
        _formatDone = false;
        _cts = new CancellationTokenSource();
        SetFormatStatus(Msg.Of("sd.format.running"), Theme.Muted);
        _scrollToFormat = true;
        RaiseStateChanged();
        ApplyLanguage();

        try
        {
            var result = await SdFormatter.FormatFat32Async(drive.RootPath, _cts.Token)
                .ConfigureAwait(true);
            if (!result.Ok)
            {
                SetFormatStatus(result.Message, Theme.Danger);
                return;
            }

            _installed = false;
            _installedRoot = null;
            _manualChecks[0] = false;
            _manualChecks[1] = false;
            _cardStatus = null;
            PlacementSession.InvalidatePlaced();
            _settings.TrySavePlacementRecord(false, [], [], out _);
            _exFatConfirmed = false;
            _busy = false;
            _formatting = false;
            RescanDrives(drive.RootPath);
            if (SelectedDrive is { } after && DriveSafety.IsFat32(after))
            {
                _formatDone = true;
                SetFormatStatus(Msg.Of("sd.format.done", SdFormat.DriveLetter(after.RootPath) ?? after.RootPath), Theme.Accent);
            }
            else
            {
                SetFormatStatus(
                    Msg.Of("sd.format.verifyFailed", SelectedDrive?.FileSystem ?? "-"),
                    Theme.Danger);
            }
        }
        catch (OperationCanceledException)
        {
            SetFormatStatus(Msg.Of("sd.format.canceled"), Theme.Danger);
        }
        finally
        {
            _busy = false;
            _formatting = false;
            _cts?.Dispose();
            _cts = null;
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    private bool ShowFormatConfirmDialog(DriveCandidate drive)
    {
        var letter = SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath;
        using var dialog = new Form
        {
            Text = L.T("sd.format.confirm.title"),
            ClientSize = new Size(560, 300),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Theme.Card,
        };
        var body = Theme.Label(
            L.F("sd.format.confirm.body", DrivePickerSection.DriveText(drive), letter),
            9.8f, FontStyle.Regular, Theme.Ink);
        body.Bounds = new Rectangle(20, 16, 520, 170);
        body.AutoSize = false;
        dialog.Controls.Add(body);

        var caption = Theme.Label(L.T("sd.format.confirm.input"), 9.8f);
        caption.Bounds = new Rectangle(20, 196, 220, 24);
        dialog.Controls.Add(caption);

        var input = new TextBox { Bounds = new Rectangle(20, 224, 140, 28), Font = Theme.Body(11f) };
        dialog.Controls.Add(input);

        var ok = Theme.PrimaryButton("OK");
        ok.Bounds = new Rectangle(340, 248, 100, 36);
        ok.Enabled = false;
        ok.DialogResult = DialogResult.OK;
        dialog.Controls.Add(ok);

        var cancel = Theme.SecondaryButton(L.T("s3.cancel"));
        cancel.Bounds = new Rectangle(448, 248, 92, 36);
        cancel.DialogResult = DialogResult.Cancel;
        dialog.Controls.Add(cancel);

        dialog.ClientSize = new Size(Theme.S(560), Theme.S(300));
        foreach (Control control in dialog.Controls.Cast<Control>().ToArray())
        {
            Theme.ScaleBodyControl(control);
        }

        input.TextChanged += (_, _) =>
            ok.Enabled = SdFormat.ConfirmationMatches(input.Text, drive.RootPath);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog(this) == DialogResult.OK &&
               SdFormat.ConfirmationMatches(input.Text, drive.RootPath);
    }

    private async void OnInstallClicked(object? sender, EventArgs e)
    {
        if (_busy || SelectedDrive is not { } drive || !CanInstall)
        {
            return;
        }

        RecordSelections();
        _busy = true;
        _cts = new CancellationTokenSource();
        _installProgressValue = 0;
        _scrollToInstall = true;
        RaiseStateChanged();
        ApplyLanguage();

        try
        {
            var downloader = new PinnedDownloader();
            Action<long, long> downloadProgress = (received, total) => Post(() =>
            {
                var percent = total > 0 ? (int)Math.Clamp(received * 100 / total, 0, 100) : 0;
                _installProgressValue = percent;
                if (_installProgressBar is not null)
                {
                    _installProgressBar.Value = percent;
                }

                SetInstallStatus(Msg.Of("sd.install.downloading", percent), Theme.Muted);
            });

            var kaihenZip = await downloader.GetAsync(
                PlacementSession.CurrentSelection.Kaihen, downloadProgress,
                message => Post(() => SetInstallStatus(message, Theme.Muted)),
                _cts.Token).ConfigureAwait(true);

            string? s2Path = null;
            if (_includeS2)
            {
                s2Path = await downloader.GetAsync(
                    PlacementSession.CurrentSelection.AutoloaderS2, downloadProgress,
                    message => Post(() => SetInstallStatus(message, Theme.Muted)),
                    _cts.Token).ConfigureAwait(true);
            }

            var extraCandidates = new List<(string SourcePath, bool IsExFatInstaller)>();
            if (PlacementSession.IsSdRoute)
            {
                foreach (var app in Catalog.Where(a => _selectedAppIds.Contains(a.Id)))
                {
                    SetInstallStatus(Msg.Of("sd.apps.downloading", app.Name), Theme.Muted);
                    var fetched = await HomebrewInstaller.FetchNroAsync(
                        app,
                        _downloader,
                        line => Post(() => SetInstallStatus(Msg.Of("sd.apps.downloading", line), Theme.Muted)),
                        value => Post(() =>
                        {
                            _installProgressValue = value.Percent;
                            if (_installProgressBar is not null)
                            {
                                _installProgressBar.Value = value.Percent;
                            }
                        }),
                        _cts.Token).ConfigureAwait(true);
                    if (!fetched.Ok || fetched.Path is null)
                    {
                        SetInstallStatus(
                            fetched.Error ?? Msg.Of("apps.error.download", app.Name), Theme.Danger);
                        return;
                    }

                    extraCandidates.Add((fetched.Path, false));
                }

                if (_localNroPath is not null)
                {
                    extraCandidates.Add((_localNroPath, false));
                }
            }

            var extraFiles = SdExtraPlan.TryPlan(extraCandidates, out var extraError);
            if (extraFiles is null)
            {
                SetInstallStatus(extraError, Theme.Danger);
                return;
            }

            var plan = KaihenPackage.TryPlan(kaihenZip, drive.RootPath, out var planError);
            if (plan is null)
            {
                SetInstallStatus(planError, Theme.Danger);
                return;
            }

            var totalBytes = plan.TotalBytes + extraFiles.Sum(f => f.Size);
            if (totalBytes > drive.FreeSpace)
            {
                SetInstallStatus(Msg.Of("sd.install.failed", "NoSpace", ReleaseSource.FormatBytes(totalBytes)), Theme.Danger);
                return;
            }

            var confirm = MessageBox.Show(
                this,
                L.F(
                    "sd.install.confirm.body",
                    DrivePickerSection.DriveText(drive),
                    PlacementSession.CurrentSelection.Kaihen.Version,
                    plan.FileCount,
                    ReleaseSource.FormatBytes(plan.TotalBytes),
                    plan.OverwritePaths.Count,
                    (plan.KaihenFolderExists ? L.T("sd.install.confirm.backup") : string.Empty) +
                    (extraFiles.Count > 0
                        ? L.F("sd.install.confirm.extra", extraFiles.Count)
                        : string.Empty)),
                L.T("sd.install.confirm.title"),
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning);
            if (confirm != DialogResult.OK)
            {
                SetInstallStatus(Msg.Of("sd.install.canceled"), Theme.Muted);
                return;
            }

            var result = await Task.Run(
                () => SdCardInstaller.Install(
                    kaihenZip,
                    plan,
                    drive.RootPath,
                    s2Path,
                    extraFiles,
                    null,
                    DateTime.Now,
                    percent => Post(() =>
                    {
                        _installProgressValue = percent;
                        if (_installProgressBar is not null)
                        {
                            _installProgressBar.Value = percent;
                        }

                        SetInstallStatus(Msg.Of("sd.install.progress", percent), Theme.Muted);
                    }),
                    message => Post(() => SetInstallStatus(message, Theme.Muted)),
                    _cts.Token),
                _cts.Token).ConfigureAwait(true);

            _installed = result.Ok;
            if (result.Ok)
            {
                _installedRoot = drive.RootPath;
                PlacementSession.SetSelectedSdDriveRoot(drive.RootPath);
                RefreshCardStatus();
                _installProgressValue = 100;
                PlacementSession.MarkSdFilesPlaced(
                    extraFiles.Select(f => f.RelativePath));
                _settings.TrySavePlacementRecord(
                    PlacementSession.ExFatInstallerPlaced,
                    PlacementSession.PlacedCompanions,
                    PlacementSession.PlacedFiles,
                    out _);
            }

            SetInstallStatus(result.Message, result.Ok ? Theme.Accent : Theme.Danger);
        }
        catch (OperationCanceledException)
        {
            SetInstallStatus(Msg.Of("sd.install.canceled"), Theme.Danger);
        }
        catch (PinnedDownloadException ex)
        {
            SetInstallStatus(ex.UserMessage, Theme.Danger);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or UnauthorizedAccessException)
        {
            SetInstallStatus(Msg.Of("sd.install.failed", ex.GetType().Name, ex.Message), Theme.Danger);
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            RefreshCacheState();
            RaiseStateChanged();
            ApplyLanguage();
        }
    }
}
