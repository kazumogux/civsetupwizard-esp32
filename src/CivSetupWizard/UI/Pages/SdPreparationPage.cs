using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Downloads;
using CivSetup.Core.ExFat;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.SdCard;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// S5: kaiHEN の自動ダウンロードと SD カードへの配置。
/// ドライブ一覧は既定で SD カード候補（リムーバブル）のみ。
/// 「すべてのドライブを表示」で固定ドライブ等も出せるが、
/// システム/ネットワーク/メディアなしは選択不可（グレーアウト＋理由）。
/// FAT32 フォーマットはリムーバブルのみ、明示確認付き。
/// フォーマット用と配置用のプログレスバー・状況表示は分離し、
/// それぞれのボタンの近くに置く（開始時にその位置へ自動スクロール）。
/// 手動配置した場合は従来どおり自己申告チェックでも進める。
/// </summary>
internal sealed class SdPreparationPage : WizardPage
{
    private readonly HttpDownloader _downloader;
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private readonly IReadOnlyList<HomebrewApp> _catalog;
    private readonly HashSet<string> _selectedAppIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _includeExFatInstaller = true;
    private readonly ExFatCompanionPicker _companions = new();
    private bool _exFatSkippedNote;
    private string? _exFatInstallerPath;
    private string? _localNroPath;
    private readonly bool[] _checks = new bool[2];
    private readonly List<DriveCandidate> _allDrives = new();
    private List<DriveCandidate> _drives = new();
    private int _selectedDrive = -1;
    private bool _showAllDrives;
    private bool _busy;
    private bool _formatting;
    private bool _formatDone;
    private bool _kaihenCached;
    private bool _s2Cached;
    private bool _installed;
    private bool _includeS2 = true;
    private bool _exFatConfirmed;
    private int _installProgressValue;
    private Msg? _formatStatusMessage;
    private Color _formatStatusColor = Theme.Muted;
    private Msg? _installStatusMessage;
    private Color _installStatusColor = Theme.Muted;
    private Msg? _driveNotice;
    private bool _scrollToFormat;
    private bool _scrollToInstall;
    private bool _syncingCombo;
    private CancellationTokenSource? _cts;

    private ComboBox? _driveCombo;
    private Label? _driveInfo;
    private Button? _installButton;
    private Button? _formatButton;
    private ProgressBar? _formatProgressBar;
    private Label? _formatStatus;
    private ProgressBar? _installProgressBar;
    private Label? _installStatus;

    public SdPreparationPage(HttpDownloader downloader)
    {
        _downloader = downloader;
        _catalog = HomebrewResources.LoadCatalog()
            .Where(app => HomebrewStateResolver.AvailabilityOf(app) == HomebrewAvailability.Installable)
            .ToList();
        // キャッシュ済みインストーラーは選択済みにしておく（自動ダウンロード済み）。
        if (ExFatInstallerFetcher.TryGetCached(out var cached))
        {
            _exFatInstallerPath = cached;
        }
    }

    public override string ChipKey => "chip.connect";

    public override string TitleKey => "s5.title";

    public override string DescriptionKey => "s5.desc";

    public override bool CanAdvance => _checks.All(c => c);

    public override bool IsBusy => _busy;

    public override void OnEnter()
    {
        RefreshCacheState();
        if (!_busy)
        {
            RescanDrives();
        }
    }

    private void RefreshCacheState()
    {
        var downloader = new PinnedDownloader();
        _kaihenCached = downloader.TryGetCached(PinnedAssets.Kaihen, out _);
        _s2Cached = downloader.TryGetCached(PinnedAssets.AutoloaderS2, out _);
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

    private static string? SystemRoot => Path.GetPathRoot(Environment.SystemDirectory);

    private DriveCandidate? SelectedDrive =>
        _selectedDrive >= 0 && _selectedDrive < _drives.Count ? _drives[_selectedDrive] : null;

    private DriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? DriveSafety.Evaluate(drive, SystemRoot, allowFixedDrive: _showAllDrives)
        : DriveVerdict.NotReady;

    private bool CanInstall =>
        !_busy && SelectedDrive is not null &&
        (SelectedVerdict == DriveVerdict.Ok ||
         (SelectedVerdict == DriveVerdict.NeedsExFatConfirmation && _exFatConfirmed));

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddBody(L.T("s5.body"), 10);
        stack.AddNotice(L.T("s5.files"), 10);
        stack.AddSmall(L.T("s5.note"), 14);

        // 配置経路の選択（SD カード経由 / FTP 経由）。選択は設定に保存する。
        stack.AddSection(L.T("route.title"), 6);
        AddRouteRadio(stack, PlacementRoute.SdCard, "route.sd", "route.sd.desc");
        AddRouteRadio(stack, PlacementRoute.Ftp, "route.ftp", "route.ftp.desc");
        stack.Space(6);

        // ドライブ選択（既定は SD カード候補のみ）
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
        stack.AddAt(_driveCombo, _driveCombo.Bounds, 0);

        var rescan = Theme.SecondaryButton(L.T("sd.drive.rescan"));
        rescan.Bounds = new Rectangle(462, rowY, 194, 32);
        rescan.Enabled = !_busy;
        rescan.Click += (_, _) => RescanDrives();
        stack.AddAt(rescan, rescan.Bounds, 0);
        stack.Space(rowY + 38 - stack.Y);

        var showAllBox = Theme.CheckBox(L.T("sd.drive.showAll"));
        showAllBox.Checked = _showAllDrives;
        showAllBox.Enabled = !_busy;
        showAllBox.CheckedChanged += (_, _) =>
        {
            _showAllDrives = showAllBox.Checked;
            _driveNotice = null;
            ApplyDriveFilter(SelectedDrive?.RootPath);
            ApplyLanguage();
        };
        stack.Add(showAllBox, 26, 6);

        _driveInfo = Theme.Label(DriveInfoText(), 8.9f, FontStyle.Regular, DriveInfoColor());
        stack.Add(_driveInfo, Math.Max(20, StackLayout.Measure(_driveInfo.Text, stack.Width)), 8);

        if (SelectedVerdict == DriveVerdict.NeedsExFatConfirmation)
        {
            var exFatBox = Theme.CheckBox(L.T("sd.drive.exfatCheck"));
            exFatBox.Checked = _exFatConfirmed;
            exFatBox.Enabled = !_busy;
            exFatBox.CheckedChanged += (_, _) =>
            {
                _exFatConfirmed = exFatBox.Checked;
                UpdateInstallButton();
            };
            stack.Add(exFatBox, 26, 8);
        }

        // FAT32 フォーマット（破壊的: リムーバブルのみ＋ドライブ文字入力の明示確認）
        var formatVerdict = SelectedDrive is { } fd
            ? SdFormat.Evaluate(fd, SystemRoot)
            : SdFormatVerdict.NotReady;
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
            var formatNote = Theme.Label(formatNoteText, 8.9f, FontStyle.Regular,
                formatVerdict == SdFormatVerdict.AlreadyFat32 ? Theme.Accent : Theme.Danger);
            formatNote.Bounds = new Rectangle(232, formatY + 2, stack.Width - 232, 64);
            stack.AddAt(formatNote, formatNote.Bounds, 0);
            stack.Space(formatY + Math.Max(42, StackLayout.Measure(formatNoteText, stack.Width - 232) + 6) - stack.Y);
        }
        else
        {
            stack.Space(formatY + 42 - stack.Y);
        }

        // フォーマット専用プログレスバー＋状況（ボタンの直下）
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
        stack.Space(formatBarY + 38 - stack.Y);

        _formatStatus = Theme.Label(
            _formatStatusMessage is { } fm ? L.Format(fm) : string.Empty,
            9f, FontStyle.Regular, _formatStatusMessage is null ? Theme.Muted : _formatStatusColor);
        stack.Add(_formatStatus, Math.Max(22, StackLayout.Measure(_formatStatus.Text, stack.Width)), 12);

        var s2Box = Theme.CheckBox(L.T("sd.s2.check"));
        s2Box.Checked = _includeS2;
        s2Box.Enabled = !_busy;
        s2Box.CheckedChanged += (_, _) => _includeS2 = s2Box.Checked;
        stack.Add(s2Box, 26, 10);

        var cacheLabel = Theme.Label(CacheStatusText(), 8.9f, FontStyle.Regular,
            _kaihenCached ? Theme.Accent : Theme.Muted);
        stack.Add(cacheLabel, Math.Max(20, StackLayout.Measure(cacheLabel.Text, stack.Width)), 4);
        var cacheLink = Theme.Link(L.T("dl.cache.openFolder"));
        cacheLink.Bounds = new Rectangle(0, stack.Y, 320, 22);
        cacheLink.LinkClicked += (_, _) => new PinnedDownloader().OpenCacheFolder();
        stack.AddAt(cacheLink, cacheLink.Bounds, 8);

        // SD カード経由: 選んだソフトと exFAT インストーラーも一緒に配置する。
        if (PlacementSession.IsSdRoute)
        {
            stack.AddSection(L.T("sd.apps.title"), 4);
            stack.AddSmall(L.T("sd.apps.note"), 6);
            foreach (var app in _catalog)
            {
                var appBox = Theme.CheckBox($"{app.Name}（{app.SourceText}）");
                appBox.Checked = _selectedAppIds.Contains(app.Id);
                appBox.Enabled = !_busy;
                var captured = app;
                appBox.CheckedChanged += (_, _) =>
                {
                    if (appBox.Checked)
                    {
                        _selectedAppIds.Add(captured.Id);
                    }
                    else
                    {
                        _selectedAppIds.Remove(captured.Id);
                    }

                    InvalidatePlacement();
                };
                stack.Add(appBox, 24, 2);
            }

            stack.Space(6);
            var exFatBox = Theme.CheckBox(L.T("sd.exfat.check"));
            exFatBox.Checked = _includeExFatInstaller;
            exFatBox.Enabled = !_busy;
            exFatBox.CheckedChanged += (_, _) =>
            {
                _includeExFatInstaller = exFatBox.Checked;
                InvalidatePlacement();
                ApplyLanguage();
            };
            stack.Add(exFatBox, 26, 4);

            if (_includeExFatInstaller)
            {
                stack.AddLinkedSmall(L.T("sd.exfat.autoNote"), L.T("exfat.source.linkText"), ExFatInstallerSource.ThreadUrl, 4);
                stack.AddSmall(L.T("sd.exfat.layout"), 2);
                stack.AddNotice(ExFatInstallerSource.SdLayout, 6);
                var pickExFat = Theme.SecondaryButton(L.T("sd.exfat.pick"));
                pickExFat.Width = 380;
                pickExFat.Enabled = !_busy;
                pickExFat.Click += OnPickExFatClicked;
                stack.Add(pickExFat, 32, 4);

                // 選択済み表示はボタンの下。手動選択・自動ダウンロード成功で同じ位置・形式。
                if (_exFatInstallerPath is not null && File.Exists(_exFatInstallerPath))
                {
                    var isCached = ExFatInstallerFetcher.TryGetCached(out var cachedPath) &&
                        string.Equals(cachedPath, _exFatInstallerPath, StringComparison.OrdinalIgnoreCase);
                    var exFatStatus = L.F(
                        isCached ? "sd.exfat.cached" : "sd.exfat.selected",
                        Path.GetFileName(_exFatInstallerPath),
                        ReleaseSource.FormatBytes(new FileInfo(_exFatInstallerPath).Length));
                    var statusLabel = Theme.Label(exFatStatus, 8.6f, FontStyle.Bold, Theme.Accent);
                    stack.Add(statusLabel, Math.Max(20, StackLayout.Measure(exFatStatus, stack.Width)), 8);
                }
                else
                {
                    stack.AddSmall(L.T("sd.exfat.none"), 8);
                }

                if (!PlacementSession.ExFatInstallerPlaced)
                {
                    var prompt = Theme.Label(
                        L.T(_exFatInstallerPath is not null && File.Exists(_exFatInstallerPath)
                            ? "sd.exfat.selectedNotPlaced"
                            : "sd.exfat.notPlacedYet"),
                        9f, FontStyle.Bold, Theme.Danger);
                    stack.Add(
                        prompt,
                        Math.Max(20, StackLayout.Measure(prompt.Text, stack.Width)),
                        8);
                }

                // 付随ファイルも SD が PC に挿さっているこの画面で選んで配置する。
                _companions.Build(stack, this, _busy, () =>
                {
                    InvalidatePlacement();
                    ApplyLanguage();
                });
            }

            var pickLocal = Theme.SecondaryButton(L.T("sd.local.pick"));
            pickLocal.Width = 320;
            pickLocal.Enabled = !_busy;
            pickLocal.Click += OnPickLocalClicked;
            stack.Add(pickLocal, 32, 4);
            if (_localNroPath is not null)
            {
                stack.AddSmall(L.F("sd.local.selected", Path.GetFileName(_localNroPath)), 6);
            }
            else
            {
                stack.Space(4);
            }
        }

        // 配置ボタン＋配置専用プログレスバー・状況
        var buttonY = stack.Y;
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
        stack.Space(buttonY + 50 - stack.Y);

        _installProgressBar = Theme.Progress();
        _installProgressBar.Value = Math.Clamp(_installProgressValue, 0, 100);
        stack.Add(_installProgressBar, 16, 6);

        if (_exFatInstallerPath is not null)
        {
            ClearStaleExFatError();
        }

        _installStatus = Theme.Label(
            _installStatusMessage is { } im ? L.Format(im) : string.Empty,
            9f, FontStyle.Regular, _installStatusMessage is null ? Theme.Muted : _installStatusColor);
        stack.Add(_installStatus, Math.Max(22, StackLayout.Measure(_installStatus.Text, stack.Width)), 12);

        stack.AddSmall(L.T("sd.install.manualNote"), 10);
        // SD の本体への挿入確認は「6 導入」ステップ 1 と重複するため、ここでは置かない。
        AddCheck(stack, 0, "s5.check.sd");
        AddCheck(stack, 1, "s5.check.version");
    }

    /// <summary>
    /// 配置対象の選択が変わったら、前回の配置記録を取り消す。
    /// 記録は配置成功時のみ残し、S8 表示と一致させる。
    /// </summary>
    private void InvalidatePlacement()
    {
        var hadRecord = PlacementSession.ExFatInstallerPlaced ||
                        PlacementSession.PlacedFiles.Count > 0 ||
                        PlacementSession.PlacedCompanions.Count > 0;
        PlacementSession.InvalidatePlaced();
        _settings.TrySavePlacementRecord(false, [], [], out _);
        if (_installed)
        {
            _installed = false;
            _checks[0] = false;
        }

        if (hadRecord)
        {
            SetInstallStatus(Msg.Of("sd.placement.changed"), Theme.Danger);
        }
    }

    private void AddRouteRadio(StackLayout stack, PlacementRoute route, string titleKey, string descKey)
    {
        var radio = new RadioButton
        {
            Text = L.T(titleKey),
            Checked = PlacementSession.Route == route,
            AutoSize = true,
            Font = Theme.Bold(),
            ForeColor = Theme.Ink,
            BackColor = Color.Transparent,
            Cursor = Cursors.Hand,
            Enabled = !_busy,
        };
        radio.CheckedChanged += (_, _) =>
        {
            if (!radio.Checked || PlacementSession.Route == route)
            {
                return;
            }

            PlacementSession.SetRoute(route);
            _settings.TrySavePlacementRoute(route, out _);
            ApplyLanguage();
            RaiseStateChanged();
        };
        stack.Add(radio, 24, 2);
        stack.AddSmall(L.T(descKey), 8);
    }

    /// <summary>配置確認ダイアログに足す付随ファイルの要約（不足・平文警告含む）。</summary>
    private static string CompanionConfirmText(ExFatCompanionPlan? companionPlan)
    {
        if (companionPlan is null)
        {
            return string.Empty;
        }

        var text = string.Empty;
        if (companionPlan.IncludedKinds.Count > 0)
        {
            text += L.F(
                "sd.install.confirm.companion",
                string.Join(", ", companionPlan.IncludedKinds.Select(ExFatCompanions.DisplayName)),
                ReleaseSource.FormatBytes(companionPlan.TotalBytes));
            if (companionPlan.IncludedKinds.Contains(ExFatCompanionKind.ProdKeys))
            {
                text += L.T("sd.install.confirm.prodkeys");
            }
        }

        if (!companionPlan.Complete)
        {
            text += L.F(
                "sd.install.confirm.companionMissing",
                string.Join(", ", companionPlan.MissingKinds.Select(ExFatCompanions.DisplayName)));
        }

        return text;
    }

    /// <summary>
    /// インストーラーが選択済みになったら、古い自動ダウンロード失敗の赤字を消す。
    /// </summary>
    private void ClearStaleExFatError()
    {
        if (_installStatusMessage is { Key: "exfat.fetch.failed" })
        {
            _installStatusMessage = null;
            _installStatusColor = Theme.Muted;
            if (_installStatus is not null)
            {
                _installStatus.Text = string.Empty;
                _installStatus.ForeColor = Theme.Muted;
            }
        }
    }

    private void OnPickExFatClicked(object? sender, EventArgs e)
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
            SetInstallStatus(check.Error ?? Msg.Of("exfat.error.noFile"), Theme.Danger);
            return;
        }

        _exFatInstallerPath = dialog.FileName;
        ClearStaleExFatError();
        InvalidatePlacement();
        ApplyLanguage();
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
            InvalidatePlacement();
            ApplyLanguage();
        }
    }

    private void AddCheck(StackLayout stack, int index, string key)
    {
        var box = Theme.CheckBox(L.T(key));
        box.Checked = _checks[index];
        box.CheckedChanged += (_, _) =>
        {
            _checks[index] = box.Checked;
            RaiseStateChanged();
        };
        stack.Add(box, 26, 10);
    }

    /// <summary>ドライブ表示の統一表記: E:（容量 64GB / 空き xxGB、FAT32、ラベル）。</summary>
    private static string DriveText(DriveCandidate drive) => L.F(
        "sd.drive.summary",
        SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
        ReleaseSource.FormatBytes(drive.TotalSize),
        ReleaseSource.FormatBytes(drive.FreeSpace),
        string.IsNullOrWhiteSpace(drive.FileSystem) ? "-" : drive.FileSystem,
        string.IsNullOrWhiteSpace(drive.Label) ? "-" : drive.Label);

    /// <summary>一覧の 1 行。選択不可ドライブには理由を付ける。</summary>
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
            // 選択不可ドライブは理由を出して元の選択へ戻す。
            var drive = _drives[index];
            _driveNotice = Msg.Of(
                "sd.drive.unselectable",
                SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
                L.T(ReasonKey(DriveFilter.Classify(drive, SystemRoot))));
            ApplyLanguage();
            return;
        }

        _selectedDrive = index;
        _exFatConfirmed = false;
        _formatDone = false;
        _driveNotice = null;
        ApplyLanguage();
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

        var info = DriveText(drive);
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

        if (_driveNotice is { } n)
        {
            text += "\r\n" + L.Format(n);
        }

        return text;
    }

    private Color DriveInfoColor() => SelectedVerdict switch
    {
        DriveVerdict.Ok => Theme.Accent,
        DriveVerdict.NeedsExFatConfirmation => Theme.Danger,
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
        ApplyLanguage();
    }

    /// <summary>
    /// 絞り込みを適用する。選択中ドライブは維持し、絞り込みで消えたら
    /// 未選択＋案内にする（固定ドライブ等を勝手に自動選択しない）。
    /// 未選択のときだけ SD カード候補を自動選択する。
    /// </summary>
    private void ApplyDriveFilter(string? preserveRootPath)
    {
        _drives = DriveFilter.Filter(_allDrives, SystemRoot, _showAllDrives).ToList();
        _selectedDrive = DriveFilter.ResolveSelection(_drives, SystemRoot, preserveRootPath);
        if (!string.IsNullOrEmpty(preserveRootPath) && _selectedDrive < 0)
        {
            _driveNotice = Msg.Of("sd.drive.selectionCleared");
            _exFatConfirmed = false;
        }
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

            // フォーマット後は配置済み状態をリセットし、FS を再確認する。
            _installed = false;
            _checks[0] = false;
            _checks[1] = false;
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

    /// <summary>ドライブ文字入力による明示確認ダイアログ。一致するまで OK は押せない。</summary>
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
            L.F("sd.format.confirm.body", DriveText(drive), letter),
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

        _busy = true;
        _exFatSkippedNote = false;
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
                PinnedAssets.Kaihen, downloadProgress,
                message => Post(() => SetInstallStatus(message, Theme.Muted)),
                _cts.Token).ConfigureAwait(true);

            string? s2Path = null;
            if (_includeS2)
            {
                s2Path = await downloader.GetAsync(
                    PinnedAssets.AutoloaderS2, downloadProgress,
                    message => Post(() => SetInstallStatus(message, Theme.Muted)),
                    _cts.Token).ConfigureAwait(true);
            }

            // SD カード経由: 選んだソフトと exFAT インストーラーも一緒に配置する。
            var extraCandidates = new List<(string SourcePath, bool IsExFatInstaller)>();
            if (PlacementSession.IsSdRoute)
            {
                foreach (var app in _catalog.Where(a => _selectedAppIds.Contains(a.Id)))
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

                if (_includeExFatInstaller)
                {
                    var installerPath = _exFatInstallerPath;
                    if (installerPath is null || !ExFatPlan.ValidateInstaller(installerPath).Ok)
                    {
                        // 公式配布元から自動ダウンロードして選択済みにする。
                        var fetched = await ExFatInstallerFetcher.GetAsync(
                            _downloader,
                            downloadProgress,
                            message => Post(() => SetInstallStatus(message, Theme.Muted)),
                            _cts.Token).ConfigureAwait(true);
                        if (!fetched.Ok || fetched.Path is null)
                        {
                            // インストーラー取得失敗で kaiHEN 配置全体を止めない。
                            // 続行するか確認し、続行する場合はインストーラーだけ後から手動配置できる。
                            var reason = L.Format(fetched.Error ?? Msg.Of("exfat.fetch.failed", "-"));
                            var answer = MessageBox.Show(
                                this,
                                L.F("sd.exfat.fetchFailed.continue", reason),
                                L.T("sd.exfat.fetchFailed.title"),
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Warning);
                            if (answer != DialogResult.Yes)
                            {
                                SetInstallStatus(
                                    fetched.Error ?? Msg.Of("exfat.fetch.failed", "-"), Theme.Danger);
                                return;
                            }

                            _exFatSkippedNote = true;
                            installerPath = null;
                        }
                        else
                        {
                            installerPath = fetched.Path;
                            _exFatInstallerPath = installerPath;
                        }
                    }

                    if (installerPath is not null)
                    {
                        extraCandidates.Add((installerPath, true));
                    }
                }
            }

            var extraFiles = SdExtraPlan.TryPlan(extraCandidates, out var extraError);
            if (extraFiles is null)
            {
                SetInstallStatus(extraError, Theme.Danger);
                return;
            }

            // 付随ファイル（インストーラーを配置する場合のみ）。
            ExFatCompanionPlan? companionPlan = null;
            if (PlacementSession.IsSdRoute && _includeExFatInstaller &&
                extraFiles.Any(f => f.IsExFatInstaller))
            {
                companionPlan = _companions.TryPlan(out var companionError);
                if (companionPlan is null)
                {
                    SetInstallStatus(companionError, Theme.Danger);
                    return;
                }
            }

            var plan = KaihenPackage.TryPlan(kaihenZip, drive.RootPath, out var planError);
            if (plan is null)
            {
                SetInstallStatus(planError, Theme.Danger);
                return;
            }

            var totalBytes = plan.TotalBytes + extraFiles.Sum(f => f.Size) +
                             (companionPlan?.TotalBytes ?? 0);
            if (totalBytes > drive.FreeSpace)
            {
                SetInstallStatus(Msg.Of("sd.install.failed", "NoSpace", ReleaseSource.FormatBytes(totalBytes)), Theme.Danger);
                return;
            }

            var confirm = MessageBox.Show(
                this,
                L.F(
                    "sd.install.confirm.body",
                    DriveText(drive),
                    PinnedAssets.Kaihen.Version,
                    plan.FileCount,
                    ReleaseSource.FormatBytes(plan.TotalBytes),
                    plan.OverwritePaths.Count,
                    (plan.KaihenFolderExists ? L.T("sd.install.confirm.backup") : string.Empty) +
                    (extraFiles.Count > 0
                        ? L.F("sd.install.confirm.extra", extraFiles.Count)
                        : string.Empty) +
                    CompanionConfirmText(companionPlan)),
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
                    companionPlan,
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
                _checks[0] = true;
                _checks[1] = true;
                _installProgressValue = 100;
                PlacementSession.MarkPlaced(
                    extraFiles.Select(f => f.RelativePath),
                    extraFiles.Any(f => f.IsExFatInstaller),
                    companionPlan?.IncludedKinds);
                _settings.TrySavePlacementRecord(
                    PlacementSession.ExFatInstallerPlaced,
                    PlacementSession.PlacedCompanions,
                    PlacementSession.PlacedFiles,
                    out _);
            }

            if (result.Ok && companionPlan is { Complete: false })
            {
                SetInstallStatus(
                    Msg.Of(
                        "sd.install.confirm.companionMissing",
                        string.Join(
                            ", ",
                            companionPlan.MissingKinds.Select(ExFatCompanions.DisplayName))),
                    Theme.Danger);
            }
            else if (result.Ok && _exFatSkippedNote)
            {
                SetInstallStatus(
                    Msg.Of("sd.install.doneSkippedExFat", L.Format(result.Message)),
                    Theme.Accent);
            }
            else
            {
                SetInstallStatus(result.Message, result.Ok ? Theme.Accent : Theme.Danger);
            }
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
