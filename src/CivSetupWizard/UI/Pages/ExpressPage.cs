using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Downloads;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.SdCard;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「10 Express」: exFAT 有効化後に microSD Express（exFAT）へ切り替えるための
/// 任意の再配置ステップ。kaiHEN 一式＋選んだソフトだけを
/// Express カードへまとめて配置し、カードを読み直して ○/× で確認する。
/// exFAT ファイルは有効化済みなら不要なのでここでは扱わない。
/// Express カードが空のままだと kaiHEN が起動しない事故を防ぐための画面。
/// フォーマットはしない（Express は exFAT のまま使う）。
/// セッションに exFAT 有効化の記録が無くても配置 UI は隠さない
/// （途中から開いた場合でも、有効化済み確認チェックで再配置できる）。
/// </summary>
internal sealed class ExpressPage : WizardPage
{
    private readonly HttpDownloader _downloader;
    // 共有カタログから選んだソフトを引く（この画面を開くたびに自動更新する）。
    private IReadOnlyList<HomebrewApp> Catalog => HomebrewResources.Catalog
        .Where(app => HomebrewStateResolver.AvailabilityOf(app) ==
                      HomebrewAvailability.Installable)
        .ToList();
    private bool _busy;
    private bool _fat32Confirmed;
    private bool _exFatConfirmed;
    private bool _showAllDrives;
    private int _progressValue;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private Msg? _catalogStatusMessage;
    private Color _catalogStatusColor = Theme.Muted;
    private Msg? _driveNotice;
    private KaihenCardStatus? _kaihenStatus;
    private List<string> _placedAppFiles = new();
    private CancellationTokenSource? _cts;

    private readonly List<DriveCandidate> _allDrives = new();
    private List<DriveCandidate> _drives = new();
    private int _selectedDrive = -1;
    private bool _syncingCombo;

    private ComboBox? _driveCombo;
    private Button? _installButton;
    private ProgressBar? _progressBar;
    private Label? _statusLabel;

    public ExpressPage(HttpDownloader downloader)
    {
        _downloader = downloader;
    }

    public override string ChipKey => "chip.express";

    public override string TitleKey => "express.title";

    public override string DescriptionKey => "express.desc";

    // 任意ステップ: 配置しなくても進める（配置中だけ止める）。
    public override bool CanAdvance => ExpressPlacement.CanAdvance(_busy);

    public override bool IsBusy => _busy;

    // 「6 exFATファイル」でどちらか選んでいれば確認不要
    // （「有効化しない／有効化済み」は有効化済みとして記録済み）。
    private bool ExFatRecorded =>
        !ExpressPlacement.NeedsExFatConfirmation(PlacementSession.ExFatChoice);

    public override void OnEnter()
    {
        if (!_busy)
        {
            RescanDrives();
        }
        else
        {
            ApplyLanguage();
        }

        // ソフトリストはこの画面を開くたびに自動更新する（非ブロッキング。
        // 1 ページ目のショートカットで「5 SD準備」を飛ばしても最新になる。
        // 配置中・更新中は始めない。失敗したら今の一覧のまま）。
        if (!_busy && HomebrewCatalogSession.TryBeginRefresh())
        {
            _ = RefreshCatalogAsync();
        }
    }

    /// <summary>hblist からソフトリストを自動更新する。選択中のチェックは保持する
    /// （選択は PlacementSession に ID で持つので組み直しても残る）。</summary>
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
        // 配置中は組み直さない（状況表示は次の組み直しで出る）。
        if (!_busy)
        {
            Post(ApplyLanguage);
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

    private ExpressDriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? ExpressPlacement.Evaluate(drive, SystemRoot, allowFixedDrive: _showAllDrives)
        : ExpressDriveVerdict.NotReady;

    private bool CanInstall => ExpressPlacement.CanPlace(
        ExFatRecorded || _exFatConfirmed, _busy, SelectedDrive is not null,
        SelectedVerdict, _fat32Confirmed);

    private IReadOnlyList<HomebrewApp> SelectedApps => Catalog
        .Where(app => PlacementSession.SelectedAppIds.Contains(
            app.Id, StringComparer.OrdinalIgnoreCase))
        .ToList();

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddBody(L.T("express.body"), 10);
        var pinLabel = Theme.Label(
            L.F("sd.pin.line", PinnedAssets.Kaihen.Version, PinnedAssets.Esp32Package.Version),
            9.2f, FontStyle.Bold, Theme.Accent);
        stack.Add(pinLabel, Math.Max(22, StackLayout.Measure(pinLabel.Text, stack.Width, pinLabel.Font)), 10);

        if (!ExFatRecorded)
        {
            // セッション未記録でも UI は隠さない。有効化済みの明示確認で進める。
            stack.AddNotice(L.T("express.notRecorded"), 8);
            // 必須の確認が埋もれて見逃されないよう、目立つボックスで出す。
            stack.AddCheckNotice(
                L.T("express.exfatCheck"), L.T("express.exfatNote"), out var exFatBox, 12);
            exFatBox.Checked = _exFatConfirmed;
            exFatBox.Enabled = !_busy;
            exFatBox.CheckedChanged += (_, _) =>
            {
                _exFatConfirmed = exFatBox.Checked;
                UpdateInstallButton();
            };
        }

        stack.AddNotice(L.T("express.noFormat"), 12);

        // --- ドライブ選択（リムーバブルのみ既定。固定は明示表示時のみ） ---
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
        _driveCombo.Enabled = !_busy;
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
            RefreshCardStatus();
            ApplyLanguage();
            RaiseStateChanged();
        };
        stack.Add(showAllBox, 26, 6);

        var driveInfo = Theme.Label(DriveInfoText(), 8.9f, FontStyle.Regular, DriveInfoColor());
        stack.Add(driveInfo, Math.Max(20, StackLayout.Measure(driveInfo.Text, stack.Width, driveInfo.Font)), 8);

        if (SelectedVerdict == ExpressDriveVerdict.WarnFat32)
        {
            var fat32Box = Theme.CheckBox(L.T("express.drive.fat32Check"));
            fat32Box.Checked = _fat32Confirmed;
            fat32Box.Enabled = !_busy;
            fat32Box.CheckedChanged += (_, _) =>
            {
                _fat32Confirmed = fat32Box.Checked;
                UpdateInstallButton();
            };
            stack.Add(fat32Box, 26, 8);
        }

        // --- 配置する内容 ---
        stack.AddSection(L.T("express.contents.heading"), 4);
        stack.AddSmall(L.T("express.contents.kaihen"), 2);
        if (PlacementSession.LocalNroPath is { } local)
        {
            stack.AddSmall(L.F("express.contents.apps", Path.GetFileName(local)), 2);
        }
        // --- 一緒に配置するソフト（「5 SD準備」と同じ共有カタログ・同じ選択） ---
        // チェックしたソフトは下の「Expressカードへ再配置」1 回で
        // kaiHEN 一式とまとめて配置される。
        stack.AddSection(L.T("sd.apps.title"), 4);
        stack.AddSmall(L.T("express.apps.note"), 4);
        stack.AddSmall(L.T("express.apps.autoNote"), 4);
        if (_catalogStatusMessage is { } catalogStatus)
        {
            var catalogLabel = Theme.Label(
                L.Format(catalogStatus), 8.9f, FontStyle.Regular, _catalogStatusColor);
            stack.Add(catalogLabel,
                Math.Max(20, StackLayout.Measure(catalogLabel.Text, stack.Width, catalogLabel.Font)), 6);
        }
        else
        {
            stack.Space(2);
        }
        foreach (var app in Catalog)
        {
            var appBox = Theme.CheckBox($"{app.Name}（{app.SourceText}）");
            appBox.Checked = PlacementSession.SelectedAppIds.Contains(
                app.Id, StringComparer.OrdinalIgnoreCase);
            appBox.Enabled = !_busy;
            var captured = app;
            appBox.CheckedChanged += (_, _) =>
            {
                var ids = new HashSet<string>(
                    PlacementSession.SelectedAppIds, StringComparer.OrdinalIgnoreCase);
                if (appBox.Checked)
                {
                    ids.Add(captured.Id);
                }
                else
                {
                    ids.Remove(captured.Id);
                }

                // 「5 SD準備」と選択を共有する（戻ったときも同じチェック状態）。
                PlacementSession.SetSdSelections(
                    ids, PlacementSession.LocalNroPath, PlacementSession.IncludeS2);
            };
            stack.Add(appBox, 24, 2);
        }

        stack.Space(8);

        // --- 配置ボタン＋進捗・状況 ---
        var buttonY = stack.Y;
        _installButton = Theme.PrimaryButton(L.T("express.install.button"));
        _installButton.Bounds = new Rectangle(0, buttonY, 340, 42);
        _installButton.Enabled = CanInstall;
        _installButton.Click += OnInstallClicked;
        stack.AddAt(_installButton, _installButton.Bounds, 0);

        var cancel = Theme.SecondaryButton(L.T("s3.cancel"));
        cancel.Bounds = new Rectangle(348, buttonY + 5, 120, 32);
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

        // --- カード上の実地確認 ○/× ---
        stack.AddSection(L.T("express.card.heading"), 4);
        AddCardStatus(stack);
        stack.AddSmall(L.T("express.skipNote"), 0);
    }

    private void AddCardStatus(StackLayout stack)
    {
        if (SelectedDrive is not { } drive || _kaihenStatus is null)
        {
            stack.AddSmall(L.T("express.card.noDrive"), 8);
            return;
        }

        AddStatusLine(stack, "kaihen/ + hbmenu.nro", _kaihenStatus.Complete);
        if (PlacementSession.IncludeS2)
        {
            AddStatusLine(
                stack, "switch/Civ-Autoloader-S2.nro",
                IsNonEmptyOnCard(drive.RootPath, "switch/Civ-Autoloader-S2.nro"));
        }

        foreach (var relative in ExpectedAppFiles())
        {
            AddStatusLine(stack, relative, IsNonEmptyOnCard(drive.RootPath, relative));
        }

        var complete = ExpressPlacement.IsComplete(
            _kaihenStatus.Complete,
            ExpectedAppFiles().All(f => IsNonEmptyOnCard(drive.RootPath, f)));
        var summary = Theme.Label(
            L.T(complete ? "express.card.complete" : "express.card.incomplete"),
            9.2f, FontStyle.Bold, complete ? Theme.Accent : Theme.Danger);
        stack.Add(summary, Math.Max(20, StackLayout.Measure(summary.Text, stack.Width, summary.Font)), 8);
    }

    private IReadOnlyList<string> ExpectedAppFiles() =>
        PlacementSession.PlacedFiles
            .Concat(_placedAppFiles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static bool IsNonEmptyOnCard(string root, string relative)
    {
        try
        {
            var info = new FileInfo(Path.Combine(
                root, relative.Replace('/', Path.DirectorySeparatorChar)));
            return info.Exists && info.Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void AddStatusLine(StackLayout stack, string name, bool present)
    {
        var text = L.F(present ? "express.card.present" : "express.card.missing", name);
        var label = Theme.Label(
            text, 9f, FontStyle.Bold, present ? Theme.Accent : Theme.Danger);
        stack.Add(label, Math.Max(20, StackLayout.Measure(text, stack.Width, label.Font)), 2);
    }

    private void RefreshCardStatus()
    {
        if (SelectedDrive is { } drive)
        {
            _kaihenStatus = KaihenCardCheck.CheckCard(drive.RootPath);
        }
        else
        {
            _kaihenStatus = null;
        }
    }

    private async void OnInstallClicked(object? sender, EventArgs e)
    {
        if (_busy || SelectedDrive is not { } drive || !CanInstall)
        {
            return;
        }

        _busy = true;
        _progressValue = 0;
        _cts = new CancellationTokenSource();
        RaiseStateChanged();
        ApplyLanguage();

        try
        {
            var downloader = new PinnedDownloader();
            Action<long, long> downloadProgress = (received, total) => Post(() =>
            {
                var percent = total > 0 ? (int)Math.Clamp(received * 100 / total, 0, 100) : 0;
                _progressValue = percent;
                if (_progressBar is not null)
                {
                    _progressBar.Value = percent;
                }

                SetStatus(Msg.Of("sd.install.downloading", percent), Theme.Muted);
            });

            var kaihenZip = await downloader.GetAsync(
                PinnedAssets.Kaihen, downloadProgress,
                message => Post(() => SetStatus(message, Theme.Muted)),
                _cts.Token).ConfigureAwait(true);

            string? s2Path = null;
            if (PlacementSession.IncludeS2)
            {
                s2Path = await downloader.GetAsync(
                    PinnedAssets.AutoloaderS2, downloadProgress,
                    message => Post(() => SetStatus(message, Theme.Muted)),
                    _cts.Token).ConfigureAwait(true);
            }

            var extraCandidates = new List<(string SourcePath, bool IsExFatInstaller)>();
            foreach (var app in SelectedApps)
            {
                SetStatus(Msg.Of("sd.apps.downloading", app.Name), Theme.Muted);
                var fetched = await HomebrewInstaller.FetchNroAsync(
                    app,
                    _downloader,
                    line => Post(() => SetStatus(Msg.Of("sd.apps.downloading", line), Theme.Muted)),
                    value => Post(() =>
                    {
                        _progressValue = value.Percent;
                        if (_progressBar is not null)
                        {
                            _progressBar.Value = value.Percent;
                        }
                    }),
                    _cts.Token).ConfigureAwait(true);
                if (!fetched.Ok || fetched.Path is null)
                {
                    SetStatus(
                        fetched.Error ?? Msg.Of("apps.error.download", app.Name), Theme.Danger);
                    return;
                }

                extraCandidates.Add((fetched.Path, false));
            }

            if (PlacementSession.LocalNroPath is { } localNro)
            {
                extraCandidates.Add((localNro, false));
            }

            var extraFiles = SdExtraPlan.TryPlan(extraCandidates, out var extraError);
            if (extraFiles is null)
            {
                SetStatus(extraError, Theme.Danger);
                return;
            }

            var plan = KaihenPackage.TryPlan(kaihenZip, drive.RootPath, out var planError);
            if (plan is null)
            {
                SetStatus(planError, Theme.Danger);
                return;
            }

            var totalBytes = plan.TotalBytes + extraFiles.Sum(f => f.Size);
            if (totalBytes > drive.FreeSpace)
            {
                SetStatus(
                    Msg.Of("sd.install.failed", "NoSpace", ReleaseSource.FormatBytes(totalBytes)),
                    Theme.Danger);
                return;
            }

            var confirmText = L.F(
                "express.confirm.body",
                DriveText(drive),
                plan.FileCount + extraFiles.Count,
                ReleaseSource.FormatBytes(totalBytes));
            var confirm = MessageBox.Show(
                this,
                confirmText,
                L.T("express.confirm.title"),
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning);
            if (confirm != DialogResult.OK)
            {
                SetStatus(Msg.Of("sd.install.canceled"), Theme.Muted);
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
                        _progressValue = percent;
                        if (_progressBar is not null)
                        {
                            _progressBar.Value = percent;
                        }

                        SetStatus(Msg.Of("express.install.progress", percent), Theme.Muted);
                    }),
                    message => Post(() => SetStatus(message, Theme.Muted)),
                    _cts.Token),
                _cts.Token).ConfigureAwait(true);

            if (result.Ok)
            {
                _progressValue = 100;
                _placedAppFiles = extraFiles
                    .Select(f => f.RelativePath)
                    .ToList();
            }

            RefreshCardStatus();
            SetStatus(
                result.Ok ? Msg.Of("express.install.done") : result.Message,
                result.Ok ? Theme.Accent : Theme.Danger);
        }
        catch (OperationCanceledException)
        {
            SetStatus(Msg.Of("sd.install.canceled"), Theme.Danger);
            RefreshCardStatus();
        }
        catch (PinnedDownloadException ex)
        {
            SetStatus(ex.UserMessage, Theme.Danger);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or UnauthorizedAccessException)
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

    // ---- ドライブ選択（「5 SD card」「6 exFATファイル」と同じ安全判定・表示） ----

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
        _fat32Confirmed = false;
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
            ExpressDriveVerdict.OkExFat => L.T("express.drive.exfatOk"),
            ExpressDriveVerdict.WarnFat32 => L.T("express.drive.fat32Warn"),
            ExpressDriveVerdict.BlockedOtherFs => L.F("express.drive.otherFs", drive.FileSystem),
            ExpressDriveVerdict.Blocked => L.T("sd.drive.blocked"),
            _ => L.T("sd.drive.notReady"),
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

    private Color DriveInfoColor() =>
        SelectedVerdict == ExpressDriveVerdict.OkExFat ? Theme.Accent : Theme.Danger;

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
            _fat32Confirmed = false;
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
