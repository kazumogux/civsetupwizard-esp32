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
/// 「Express」: exFAT 有効化後に microSD Express（exFAT）へ切り替えるための
/// 任意の再配置ステップ。kaiHEN 一式＋選んだソフトだけを Express カードへ配置する。
/// ドライブ選択は共通 DrivePickerSection、ソフト選択は HomebrewPickerDialog を利用。
/// </summary>
internal sealed class ExpressPage : WizardPage
{
    private readonly HttpDownloader _downloader;
    private readonly DrivePickerSection _drivePicker = new();

    private IReadOnlyList<HomebrewApp> Catalog => HomebrewResources.Catalog
        .Where(app => HomebrewStateResolver.AvailabilityOf(app) ==
                      HomebrewAvailability.Installable)
        .ToList();

    private bool _busy;
    private bool _fat32Confirmed;
    private bool _exFatConfirmed;
    private int _progressValue;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private Msg? _catalogStatusMessage;
    private Color _catalogStatusColor = Theme.Muted;
    private KaihenCardStatus? _kaihenStatus;
    private List<string> _placedAppFiles = new();
    private CancellationTokenSource? _cts;

    private Button? _installButton;
    private ProgressBar? _progressBar;
    private Label? _statusLabel;

    public ExpressPage(HttpDownloader downloader)
    {
        _downloader = downloader;
    }

    public override string ChipKey => "chip.express";

    public override WizardStepId StepId => WizardStepId.Express;

    public override string TitleKey => "express.title";

    public override string DescriptionKey => "express.desc";

    public override bool CanAdvance => ExpressPlacement.CanAdvance(_busy);

    public override bool IsBusy => _busy;

    private bool ExFatRecorded =>
        !ExpressPlacement.NeedsExFatConfirmation(PlacementSession.ExFatChoice);

    private static string? SystemRoot => DrivePickerSection.SystemRoot;

    private DriveCandidate? SelectedDrive => _drivePicker.SelectedDrive;

    private ExpressDriveVerdict SelectedVerdict => SelectedDrive is { } drive
        ? ExpressPlacement.Evaluate(drive, SystemRoot, allowFixedDrive: _drivePicker.ShowAllDrives)
        : ExpressDriveVerdict.NotReady;

    private bool CanInstall => ExpressPlacement.CanPlace(
        ExFatRecorded || _exFatConfirmed, _busy, SelectedDrive is not null,
        SelectedVerdict, _fat32Confirmed);

    private IReadOnlyList<HomebrewApp> SelectedApps => Catalog
        .Where(app => PlacementSession.SelectedAppIds.Contains(
            app.Id, StringComparer.OrdinalIgnoreCase))
        .ToList();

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

        if (!_busy && HomebrewCatalogSession.TryBeginRefresh())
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

    public override void OnLeave()
    {
        if (_busy)
        {
            _cts?.Cancel();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        stack.AddBody(L.T("express.body"), 8);
        var pinLabel = Theme.Label(
            L.F("sd.pin.line", PlacementSession.CurrentSelection.Kaihen.Version, PlacementSession.CurrentSelection.Esp32Package.Version),
            9f, FontStyle.Bold, Theme.Accent);
        stack.Add(pinLabel, Math.Max(20, StackLayout.Measure(pinLabel.Text, stack.Width, pinLabel.Font)), 8);

        if (!ExFatRecorded)
        {
            stack.AddNotice(L.T("express.notRecorded"), 8);
            stack.AddCheckNotice(
                L.T("express.exfatCheck"), L.T("express.exfatNote"), out var exFatBox, 10);
            exFatBox.Checked = _exFatConfirmed;
            exFatBox.Enabled = !_busy;
            exFatBox.CheckedChanged += (_, _) =>
            {
                _exFatConfirmed = exFatBox.Checked;
                UpdateInstallButton();
            };
        }

        stack.AddNotice(L.T("express.noFormat"), 10);

        // --- ドライブ選択（共通コンポーネント） ---
        _drivePicker.Build(
            stack,
            disabled: _busy,
            compactWhenSelected: false,
            infoText: DriveInfoText(),
            infoColor: DriveInfoColor(),
            onDriveChanged: () =>
            {
                _fat32Confirmed = false;
                RefreshCardStatus();
                ApplyLanguage();
                RaiseStateChanged();
            },
            onRescanRequested: () => RescanDrives(),
            onRebuildRequested: ApplyLanguage);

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

        // --- 配置する内容＋ソフト選択（モーダルダイアログ） ---
        stack.AddSeparator(8);
        stack.AddSection(L.T("express.contents.heading"), 4);
        stack.AddSmall(L.T("express.contents.kaihen"), 2);
        if (PlacementSession.LocalNroPath is { } local)
        {
            stack.AddSmall(L.F("express.contents.apps", Path.GetFileName(local)), 4);
        }

        var selectedNames = SelectedApps.Select(app => app.Name).ToList();
        var summaryText = selectedNames.Count == 0
            ? L.T("sd.apps.summary.none")
            : L.F("sd.apps.summary.some", selectedNames.Count,
                string.Join(", ", selectedNames.Take(5)) + (selectedNames.Count > 5 ? " …" : string.Empty));
        var summaryLabel = Theme.Label(
            summaryText, 9f,
            selectedNames.Count > 0 ? FontStyle.Bold : FontStyle.Regular,
            selectedNames.Count > 0 ? Theme.Accent : Theme.Muted);
        stack.Add(summaryLabel, Math.Max(20, StackLayout.Measure(summaryLabel.Text, stack.Width, summaryLabel.Font)), 6);

        var openPicker = Theme.SecondaryButton(L.T("sd.apps.openPicker"));
        openPicker.Enabled = !_busy;
        openPicker.Click += OnOpenAppPickerClicked;
        stack.AddAt(openPicker, new Rectangle(0, stack.Y, 210, 32), 4);
        stack.AddSmall(L.T("express.apps.note"), 2);
        stack.AddSmall(L.T("express.apps.autoNote"), 4);

        if (_catalogStatusMessage is { } catalogStatus)
        {
            var catalogLabel = Theme.Label(
                L.Format(catalogStatus), 8.4f, FontStyle.Regular, _catalogStatusColor);
            stack.Add(catalogLabel,
                Math.Max(18, StackLayout.Measure(catalogLabel.Text, stack.Width, catalogLabel.Font)), 8);
        }

        // --- 配置ボタン＋進捗・状況 ---
        stack.AddSeparator(8);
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
        stack.Space(buttonY + 48 - stack.Y);

        _progressBar = Theme.Progress();
        _progressBar.Value = Math.Clamp(_progressValue, 0, 100);
        stack.Add(_progressBar, 16, 6);

        _statusLabel = Theme.Label(
            _statusMessage is { } message ? L.Format(message) : string.Empty,
            9f, FontStyle.Regular, _statusMessage is null ? Theme.Muted : _statusColor);
        stack.Add(_statusLabel, Math.Max(20, StackLayout.Measure(_statusLabel.Text, stack.Width, _statusLabel.Font)), 10);

        // --- カード上の実地確認 ○/× ---
        stack.AddSection(L.T("express.card.heading"), 4);
        AddCardStatus(stack);
        stack.AddSmall(L.T("express.skipNote"), 0);
    }

    private void OnOpenAppPickerClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        using var dialog = new HomebrewPickerDialog(Catalog, PlacementSession.SelectedAppIds);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        PlacementSession.SetSdSelections(
            dialog.SelectedIds, PlacementSession.LocalNroPath, PlacementSession.IncludeS2);
        ApplyLanguage();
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
        _kaihenStatus = SelectedDrive is { } drive
            ? KaihenCardCheck.CheckCard(drive.RootPath)
            : null;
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
                PlacementSession.CurrentSelection.Kaihen, downloadProgress,
                message => Post(() => SetStatus(message, Theme.Muted)),
                _cts.Token).ConfigureAwait(true);

            string? s2Path = null;
            if (PlacementSession.IncludeS2)
            {
                s2Path = await downloader.GetAsync(
                    PlacementSession.CurrentSelection.AutoloaderS2, downloadProgress,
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
                DrivePickerSection.DriveText(drive),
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
            ExpressDriveVerdict.OkExFat => L.T("express.drive.exfatOk"),
            ExpressDriveVerdict.WarnFat32 => L.T("express.drive.fat32Warn"),
            ExpressDriveVerdict.BlockedOtherFs => L.F("express.drive.otherFs", drive.FileSystem),
            ExpressDriveVerdict.Blocked => L.T("sd.drive.blocked"),
            _ => L.T("sd.drive.notReady"),
        };
        var text = DrivePickerSection.DriveText(drive) + "\r\n" + note;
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

    private Color DriveInfoColor() =>
        SelectedVerdict == ExpressDriveVerdict.OkExFat ? Theme.Accent : Theme.Danger;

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
