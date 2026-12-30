using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core.Autoloader;
using CivSetup.Core.Downloads;
using CivSetup.Core.Esp32;
using CivSetup.Core;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>S3: 公式 Civ-Autoloader ESP32 パッケージと鍵 blob の書き込み。</summary>
internal sealed class FirmwarePage : WizardPage
{
    private readonly Esp32FirmwareInstaller _installer = new();

    private readonly List<SerialPortItem> _ports = new();
    private int _selectedPort;
    private Esp32DeviceInfo? _device;
    private bool _busy;
    private bool _done;
    private bool _skipped;
    private bool _detectHasRun;
    private int _progressValue;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private bool _logVisible;
    private bool _showPackageAdvanced;
    private bool _showHelp;
    private bool _showSkip;
    private AutoloaderPackage? _package;
    private bool _packageInvalid;
    private bool _packageFromCache;
    private bool _restoredSavedState;
    private Msg? _packageMessage;
    private Color _packageColor = Theme.Muted;
    private ProdKeys.Loaded? _keys;
    private bool _keysInvalid;
    private Msg? _keysMessage;
    private Color _keysColor = Theme.Muted;
    private readonly List<(DateTime At, Msg Message)> _logLines = new();
    private CancellationTokenSource? _cts;

    private Button? _rescan;
    private Button? _detect;
    private ComboBox? _portCombo;
    private Label? _detectLabel;
    private Label? _deviceLabel;
    private Button? _packageButton;
    private Button? _packageAutoButton;
    private Button? _cancelButton;
    private bool _downloading;
    private Label? _packageLabel;
    private Button? _keysButton;
    private Label? _keysLabel;
    private Button? _write;
    private Label? _checklist;
    private Panel? _banner;
    private Label? _bannerLabel;
    private Button? _bannerCancel;
    private Button? _bannerStart;
    private bool _bannerShowStart;
    private TaskCompletionSource<bool>? _bootWait;
    private System.Windows.Forms.Timer? _bannerTimer;
    private Msg? _bannerMessage;
    private int _bannerCountdown;
    private ProgressBar? _progressBar;
    private Label? _status;
    private TextBox? _logBox;
    private int _writeButtonY;

    public override string ChipKey => "chip.flash";

    public override WizardStepId StepId => WizardStepId.Firmware;

    public override string TitleKey => "s3.title";

    public override string DescriptionKey => "s3.desc";

    public override bool CanAdvance => WriteAttemptState.CanAdvancePage(_done, _skipped);

    protected override bool HasAdvanceRequirement => true;

    protected override string? GetAdvanceRequirementText()
    {
        if (CanAdvance)
        {
            return null;
        }

        var missing = MissingItems();
        if (missing.Count == 0)
        {
            return L.T("req.s3.readyToFlash");
        }

        var names = missing.Select(item => item switch
        {
            WriteMissingItem.Port => L.T("s3.check.port"),
            WriteMissingItem.Chip => L.T("s3.check.chip"),
            WriteMissingItem.Package or WriteMissingItem.PackageInvalid => L.T("s3.check.package"),
            _ => L.T("s3.check.keys"),
        }).Distinct();
        return L.F("req.s3.missing", string.Join(", ", names));
    }

    protected override int? GetAdvanceTargetY() => _writeButtonY;

    public override bool IsBusy => _busy;

    public override void OnEnter()
    {
        if (!_restoredSavedState)
        {
            _restoredSavedState = true;
            TryRestoreSavedKeys();
        }

        // キャッシュは入場のたびに実ファイルで再確認する
        // （フォルダで消した場合に「キャッシュ済み」のまま残らないように）。
        if (!_busy)
        {
            RefreshPackageCacheState();
        }

        if (!_busy)
        {
            // 検出済みでも、入場のたびにポート再検出＋デバイス再検出を行う
            // （ボードを挿し替えた場合に前の検出結果が残らないように）。
            _ = RescanAndAutoDetectAsync();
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
        stack.AddBody(L.T("s3.body"), 10);

        // 1. ボード接続（ポート再検出・選択・チップ確認）
        var rowY = stack.Y;
        _rescan = Theme.SecondaryButton(L.T("s3.rescan"));
        _rescan.Bounds = new Rectangle(0, rowY, 150, 32);
        _rescan.Click += OnRescanClicked;
        stack.AddAt(_rescan, _rescan.Bounds, 0);

        _detect = Theme.SecondaryButton(L.T("s3.detect"));
        _detect.Bounds = new Rectangle(158, rowY, 130, 32);
        _detect.Enabled = _ports.Count > 0 && !_busy;
        _detect.Click += OnDetectClicked;
        stack.AddAt(_detect, _detect.Bounds, 0);

        _deviceLabel = Theme.Label(DeviceText(), 8.9f, FontStyle.Bold, DeviceColor());
        _deviceLabel.Bounds = new Rectangle(298, rowY + 7, stack.Width - 298, 22);
        stack.AddAt(_deviceLabel, _deviceLabel.Bounds, 0);
        stack.Space(rowY + 36 - stack.Y);

        _detectLabel = Theme.Label(DetectText(), 8.6f, FontStyle.Regular, DetectColor());
        stack.Add(_detectLabel, Math.Max(18, StackLayout.Measure(_detectLabel.Text, stack.Width, _detectLabel.Font)), 6);

        var portRowY = stack.Y;
        var portLabel = Theme.Label(L.T("s3.port.label"), 9f, FontStyle.Regular, Theme.Muted);
        portLabel.Bounds = new Rectangle(0, portRowY + 6, 98, 22);
        stack.AddAt(portLabel, portLabel.Bounds, 0);

        _portCombo = Theme.Combo();
        foreach (var port in _ports)
        {
            _portCombo.Items.Add(port.ToString());
        }

        if (_ports.Count > 0)
        {
            _portCombo.SelectedIndex = Math.Clamp(_selectedPort, 0, _ports.Count - 1);
        }

        _portCombo.Bounds = new Rectangle(102, portRowY, stack.Width - 102, 28);
        _portCombo.SelectedIndexChanged += OnPortSelected;
        stack.AddAt(_portCombo, _portCombo.Bounds, 0);
        stack.Space(portRowY + 36 - stack.Y);

        // 2. 公式パッケージ（準備済みなら 1 行サマリー。手動選択・キャッシュ設定は折りたたみ）
        var pkgReady = _package is not null && !_packageInvalid;
        if (pkgReady && !_downloading)
        {
            var readyText = _packageFromCache
                ? L.F("s3.pkg.ready", PlacementSession.CurrentSelection.Esp32Package.FileName, PlacementSession.CurrentSelection.Esp32Package.SizeText)
                : L.Format(_packageMessage ?? Msg.Of("s3.pkg.none"));
            _packageLabel = Theme.Label(readyText, 9.2f, FontStyle.Bold, Theme.Accent);
            stack.Add(_packageLabel, Math.Max(20, StackLayout.Measure(_packageLabel.Text, stack.Width, _packageLabel.Font)), 4);
        }
        else
        {
            var packageY = stack.Y;
            var packageCaption = Theme.Label(L.T("s3.pkg.label"), 9.2f);
            packageCaption.Bounds = new Rectangle(0, packageY + 7, 122, 22);
            stack.AddAt(packageCaption, packageCaption.Bounds, 0);
            _packageAutoButton = Theme.SecondaryButton(L.T(_packageFromCache ? "s3.pkg.redownload" : "s3.pkg.auto"));
            _packageAutoButton.Bounds = new Rectangle(126, packageY, 200, 32);
            _packageAutoButton.Enabled = !_busy;
            _packageAutoButton.Click += OnPackageAutoClicked;
            stack.AddAt(_packageAutoButton, _packageAutoButton.Bounds, 0);
            _cancelButton = Theme.SecondaryButton(L.T("s3.cancel"));
            _cancelButton.Bounds = new Rectangle(334, packageY, 94, 32);
            _cancelButton.Enabled = _downloading;
            _cancelButton.Visible = _downloading;
            _cancelButton.Click += (_, _) => _cts?.Cancel();
            stack.AddAt(_cancelButton, _cancelButton.Bounds, 0);
            stack.Space(packageY + 38 - stack.Y);

            _packageLabel = Theme.Label(
                _packageMessage is { } pm ? L.Format(pm) : L.T("s3.pkg.none"),
                8.8f, FontStyle.Regular, _packageMessage is null ? Theme.Muted : _packageColor);
            stack.Add(_packageLabel, Math.Max(20, StackLayout.Measure(_packageLabel.Text, stack.Width, _packageLabel.Font)), 4);
        }

        stack.AddToggleLink(
            L.T(_showPackageAdvanced ? "s3.pkg.advanced.hide" : "s3.pkg.advanced.show"),
            () =>
            {
                _showPackageAdvanced = !_showPackageAdvanced;
                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: _showPackageAdvanced ? 4 : 10);

        if (_showPackageAdvanced)
        {
            var advY = stack.Y;
            _packageButton = Theme.SecondaryButton(L.T("s3.pkg.pick"));
            _packageButton.Bounds = new Rectangle(14, advY, 210, 30);
            _packageButton.Enabled = !_busy;
            _packageButton.Click += OnPackageClicked;
            stack.AddAt(_packageButton, _packageButton.Bounds, 0);

            var redownload = Theme.SecondaryButton(L.T(_packageFromCache ? "s3.pkg.redownload" : "s3.pkg.auto"));
            redownload.Bounds = new Rectangle(232, advY, 190, 30);
            redownload.Enabled = !_busy;
            redownload.Click += OnPackageAutoClicked;
            stack.AddAt(redownload, redownload.Bounds, 0);

            var cacheLink = Theme.Link(L.T("dl.cache.openFolder"));
            cacheLink.Bounds = new Rectangle(432, advY + 6, stack.Width - 432, 22);
            cacheLink.LinkClicked += (_, _) => new PinnedDownloader().OpenCacheFolder();
            stack.AddAt(cacheLink, cacheLink.Bounds, 0);
            stack.Space(advY + 38 - stack.Y);
        }

        // 3. prod.keys 選択（値は表示しない）
        var keysY = stack.Y;
        var keysCaption = Theme.Label(L.T("s3.keys.label"), 9.2f);
        keysCaption.Bounds = new Rectangle(0, keysY + 7, 122, 22);
        stack.AddAt(keysCaption, keysCaption.Bounds, 0);
        _keysButton = Theme.SecondaryButton(L.T("s3.keys.pick"));
        _keysButton.Bounds = new Rectangle(126, keysY, 220, 32);
        _keysButton.Enabled = !_busy;
        _keysButton.Click += OnKeysClicked;
        stack.AddAt(_keysButton, _keysButton.Bounds, 0);
        stack.Space(keysY + 38 - stack.Y);
        _keysLabel = Theme.Label(
            _keysMessage is { } km ? L.Format(km) : L.T("s3.keys.none"),
            8.9f, FontStyle.Regular, _keysMessage is null ? Theme.Muted : _keysColor);
        stack.Add(_keysLabel, Math.Max(20, StackLayout.Measure(_keysLabel.Text, stack.Width, _keysLabel.Font)), 10);

        // 4. 実行（準備完了なら 1 行、不足時のみチェックリストを展開）
        _writeButtonY = stack.Y;
        _checklist = Theme.Label(ChecklistText(), 9f, MissingItems().Count == 0 ? FontStyle.Bold : FontStyle.Regular, ChecklistColor());
        stack.Add(_checklist, Math.Max(20, StackLayout.Measure(_checklist.Text, stack.Width, _checklist.Font)), 8);

        _write = Theme.PrimaryButton(L.T(_busy ? "s3.writing" : "s3.write"));
        _write.Width = 240;
        _write.Enabled = !_busy;
        _write.Click += OnWriteClicked;
        stack.Add(_write, 42, 8);

        _progressBar = Theme.Progress();
        _progressBar.Value = Math.Clamp(_progressValue, 0, 100);
        stack.Add(_progressBar, 16, 6);

        _status = Theme.Label(StatusText(), 9f, FontStyle.Regular, _statusMessage is null ? Theme.Muted : _statusColor);
        stack.Add(_status, Math.Max(22, StackLayout.Measure(_status.Text, stack.Width, _status.Font)), 10);

        stack.AddSeparator(8);

        // 折りたたみ 1: 書き込み済みボード向けスキップ
        stack.AddToggleLink(
            L.T(_showSkip || _skipped ? "s3.skip.hide" : "s3.skip.show"),
            () =>
            {
                _showSkip = !_showSkip;
                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: 4);
        if (_showSkip || _skipped)
        {
            var skip = Theme.CheckBox(L.T("s3.skip"));
            skip.Checked = _skipped;
            skip.Enabled = !_busy;
            skip.CheckedChanged += (_, _) =>
            {
                _skipped = skip.Checked;
                RaiseStateChanged();
            };
            stack.AddAt(skip, new Rectangle(14, stack.Y, stack.Width - 14, 26), 2);
            stack.AddSmall(L.T("s3.skip.note"), 8, indent: 14);
        }

        // 折りたたみ 2: 実機の操作ヘルプ（BOOT+RST / ドライバ / N-Hole）
        stack.AddToggleLink(
            L.T(_showHelp ? "s3.help.hide" : "s3.help.show"),
            () =>
            {
                _showHelp = !_showHelp;
                if (_showHelp)
                {
                    RequestScrollToBottom();
                }

                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: _showHelp ? 6 : 4);
        if (_showHelp)
        {
            stack.AddSmall(L.T("s3.tips"), 8, indent: 14);
            stack.AddSection(L.T("s3.boot.title"), 4, indent: 14);
            stack.AddSmall(L.T("s3.boot.body"), 8, indent: 14);
            stack.AddSection(L.T("s3.driver.title"), 4, indent: 14);
            stack.AddSmall(L.T("s3.driver.body"), 8, indent: 14);
            stack.AddSection(L.T("s3.notes.title"), 4, indent: 14);
            stack.AddSmall(L.T("s3.notes.body"), 8, indent: 14);
        }

        // 折りたたみ 3: ログ
        stack.AddToggleLink(
            L.T(_logVisible ? "log.hide" : "log.show"),
            () =>
            {
                _logVisible = !_logVisible;
                if (_logVisible)
                {
                    RequestScrollToBottom();
                }

                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: 6);

        if (_logVisible)
        {
            _logBox = CreateLogBox();
            stack.Add(_logBox, 124, 0);
            RenderLog();
        }
        else
        {
            _logBox = null;
        }
    }

    private string DetectText()
    {
        if (!_detectHasRun)
        {
            return L.T("s3.ready");
        }

        return _ports.Count > 0 ? L.F("s3.detected", _ports.Count) : L.T("s3.notfound");
    }

    private Color DetectColor()
    {
        if (!_detectHasRun)
        {
            return Theme.Muted;
        }

        return _ports.Count > 0 ? Theme.Accent : Theme.Danger;
    }

    private string DeviceText()
    {
        if (_busy && _device is null)
        {
            return L.T("s3.detecting");
        }

        if (_device is null)
        {
            return L.T("s3.board.none");
        }

        return L.F("s3.board.summary", _device.ChipName, _device.FlashSizeText);
    }

    private Color DeviceColor()
    {
        if (_device is null)
        {
            return Theme.Muted;
        }

        return _device.IsEsp32S3 && _device.IsSixteenMegabytes ? Theme.Accent : Theme.Danger;
    }

    private string StatusText() => _statusMessage is { } message ? L.Format(message) : L.T("s3.ready");

    private void SetStatusMessage(Msg message, Color color)
    {
        _statusMessage = message;
        _statusColor = color;
        if (_status is not null)
        {
            _status.Text = L.Format(message);
            _status.ForeColor = color;
        }
    }

    /// <summary>
    /// 公式パッケージのキャッシュ状態を実ファイル（存在＋サイズ＋SHA-256）で
    /// 再確認する。手動選択したパッケージには触らない。キャッシュが消えていれば
    /// 選択も解除して「キャッシュなし」にし、自動ダウンロードに戻す。
    /// </summary>
    private void RefreshPackageCacheState()
    {
        if (_package is not null && !_packageFromCache)
        {
            return;
        }

        var downloader = new PinnedDownloader();
        if (!downloader.TryGetCached(PlacementSession.CurrentSelection.Esp32Package, out var path))
        {
            _package = null;
            _packageInvalid = false;
            _packageFromCache = false;
            _packageMessage = Msg.Of("dl.cache.none", PlacementSession.CurrentSelection.Esp32Package.FileName,
                PlacementSession.CurrentSelection.Esp32Package.SizeText, downloader.CacheDirectory);
            _packageColor = Theme.Muted;
            return;
        }

        _package = TryLoadSelected(path, out var error);
        _packageInvalid = _package is null;
        _packageFromCache = _package is not null;
        _packageMessage = _package is null
            ? error
            : Msg.Of("dl.cache.cached", PlacementSession.CurrentSelection.Esp32Package.FileName,
                PlacementSession.CurrentSelection.Esp32Package.SizeText, path);
        _packageColor = _package is null ? Theme.Danger : Theme.Accent;
    }

    /// <summary>
    /// 選択中バージョンのパッケージを、そのバージョンの書き込み配置で
    /// 読み込む。配置が未登録のバージョンは読み込まず、その旨を返す。
    /// </summary>
    private AutoloaderPackage? TryLoadSelected(string path, out Msg error)
    {
        var version = PlacementSession.CurrentSelection.Esp32Package.Version;
        if (!PlacementSession.Layouts.TryGetValue(version, out var layout))
        {
            error = Msg.Of("fw.layout.missing", version);
            return null;
        }

        return AutoloaderPackage.TryLoad(path, out error, layout.KeysOffset, layout.Images);
    }

    /// <summary>前回選択した prod.keys のパスを復元する（パスだけ保存、値は保存しない）。</summary>
    private void TryRestoreSavedKeys()
    {
        if (_keys is not null)
        {
            return;
        }

        var savedPath = SettingsStore.CreateDefault().LoadProdKeysPath();
        if (string.IsNullOrWhiteSpace(savedPath))
        {
            return;
        }

        if (!File.Exists(savedPath))
        {
            _keysInvalid = false;
            _keysMessage = Msg.Of("s3.keys.savedMissing", savedPath);
            _keysColor = Theme.Danger;
            return;
        }

        _keys = ProdKeys.TryLoadFile(savedPath, out var error);
        if (_keys is null)
        {
            _keysInvalid = true;
            _keysMessage = error;
            _keysColor = Theme.Danger;
        }
        else if (!_keys.Ok)
        {
            _keysInvalid = true;
            _keysMessage = Msg.Of("s3.keys.ng", string.Join(", ", _keys.MissingNames));
            _keysColor = Theme.Danger;
            _keys.Zeroize();
            _keys = null;
        }
        else
        {
            _keysInvalid = false;
            _keysMessage = Msg.Of("s3.keys.restored", savedPath);
            _keysColor = Theme.Accent;
        }
    }

    private void OnRescanClicked(object? sender, EventArgs e) => _ = RescanAndAutoDetectAsync();

    /// <summary>
    /// ポートを再列挙し、ESP32-S3 らしい順に短いチップ確認を試して
    /// 確認できたポートを自動選択する。見つからなければ手動選択に戻す。
    /// </summary>
    private async Task RescanAndAutoDetectAsync()
    {
        if (_busy)
        {
            return;
        }

        Rescan();
        if (_ports.Count == 0)
        {
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        UpdateWriteButton();
        RaiseStateChanged();
        try
        {
            foreach (var port in _ports.ToList())
            {
                token.ThrowIfCancellationRequested();
                ShowBanner(Msg.Of("s3.autoDetecting", port.Name));
                SetStatusMessage(Msg.Of("s3.autoDetecting", port.Name), Theme.Muted);
                try
                {
                    var device = await Task.Run(
                        () =>
                        {
                            using var transport = new SerialPortTransport(port.Name);
                            var client = new Esp32BootloaderClient(
                                transport,
                                message => Post(() => AppendLog(message)));
                            return client.ConnectProbe(token);
                        },
                        token).ConfigureAwait(true);

                    _selectedPort = _ports.FindIndex(
                        p => string.Equals(p.Name, port.Name, StringComparison.OrdinalIgnoreCase));
                    if (_portCombo is not null && _selectedPort >= 0)
                    {
                        _portCombo.SelectedIndex = _selectedPort;
                    }

                    _device = device;
                    var message = Msg.Of(
                        "s3.autoDetected", port.Name, device.ChipName, device.FlashSizeText);
                    AppendLog(message);
                    SetStatusMessage(message, Theme.Accent);
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (
                    ex is Esp32Exception or IOException or UnauthorizedAccessException
                        or InvalidOperationException or ArgumentException)
                {
                    AppendLog(Msg.Of("s3.autoDetectSkip", port.Name));
                }
            }

            _device = null;
            var notFound = Msg.Of("s3.autoNotFound");
            AppendLog(notFound);
            SetStatusMessage(notFound, Theme.Danger);
        }
        catch (OperationCanceledException)
        {
            SetStatusMessage(Msg.Of("s3.canceled"), Theme.Danger);
        }
        finally
        {
            HideBanner();
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            UpdateWriteButton();
            UpdateDeviceLabel();
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    // ---- 案内バナー（BOOT+RST 誘導・自動確認中のキャンセル） ----

    private const int BootPromptWaitSeconds = 15;

    /// <summary>
    /// BOOT + RST の案内バナーを出し、実際に15秒しっかり待ってから次へ進む。
    /// 自動リセットが効くボードでも即座に接続へ進まないので、
    /// 利用者が手動で BOOT + RST を押す時間が確保できる。
    /// 準備ができたら「開始」で待たずに進める。「キャンセル」で中断する。
    /// 15秒経過しても自動で開始する。
    /// </summary>
    private async Task WaitBootPromptAsync(CancellationToken token)
    {
        _bootWait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        ShowBanner(Msg.Of("s3.banner.boot"), countdownSeconds: BootPromptWaitSeconds, showStart: true);
        try
        {
            var delay = Task.Delay(TimeSpan.FromSeconds(BootPromptWaitSeconds), token);
            var finished = await Task.WhenAny(_bootWait.Task, delay).ConfigureAwait(true);
            if (finished == delay)
            {
                // キャンセル時はここで OperationCanceledException になる。
                await delay.ConfigureAwait(true);
            }
        }
        finally
        {
            _bootWait = null;
            HideBanner();
        }
    }

    private void ShowBanner(Msg message, int countdownSeconds = 0, bool showStart = false)
    {
        _bannerMessage = message;
        _bannerCountdown = countdownSeconds;
        _bannerShowStart = showStart;
        EnsureBanner();
        UpdateBannerText();
        _banner!.Visible = true;
        _banner.BringToFront();
        if (countdownSeconds > 0)
        {
            _bannerTimer ??= new System.Windows.Forms.Timer { Interval = 1000 };
            _bannerTimer.Tick -= OnBannerTick;
            _bannerTimer.Tick += OnBannerTick;
            _bannerTimer.Start();
        }
    }

    private void HideBanner()
    {
        _bannerTimer?.Stop();
        _bannerMessage = null;
        _bannerCountdown = 0;
        _bannerShowStart = false;
        if (_banner is not null)
        {
            _banner.Visible = false;
        }
    }

    private void OnBannerTick(object? sender, EventArgs e)
    {
        if (_bannerCountdown > 0)
        {
            _bannerCountdown--;
            UpdateBannerText();
        }
    }

    private void UpdateBannerText()
    {
        if (_bannerLabel is null || _bannerMessage is not { } message)
        {
            return;
        }

        _bannerLabel.Text = _bannerCountdown > 0
            ? L.Format(message) + Environment.NewLine + L.F("s3.banner.countdown", _bannerCountdown)
            : L.Format(message);
    }

    private void EnsureBanner()
    {
        // 表示倍率・言語が変わっても追従できるよう、表示のたびに作り直す
        // （使い回すと作成時の倍率・言語のまま固定されてしまう）。
        if (_banner is not null)
        {
            Controls.Remove(_banner);
            _banner.Dispose();
            _banner = null;
            _bannerLabel = null;
            _bannerCancel = null;
            _bannerStart = null;
        }

        _banner = new Panel
        {
            Bounds = new Rectangle(150, 128, 700, 104),
            BackColor = Theme.AccentSoft,
            BorderStyle = BorderStyle.FixedSingle,
            Visible = false,
        };
        _bannerLabel = Theme.Label(string.Empty, 11f, FontStyle.Bold, Theme.AccentDark);
        _bannerLabel.Bounds = new Rectangle(16, 12, 404, 80);
        _bannerLabel.AutoSize = false;
        _banner.Controls.Add(_bannerLabel);
        _bannerStart = Theme.PrimaryButton(L.T("s3.start"));
        _bannerStart.Bounds = new Rectangle(436, 34, 112, 36);
        _bannerStart.Visible = _bannerShowStart;
        _bannerStart.Click += (_, _) => _bootWait?.TrySetResult(true);
        _banner.Controls.Add(_bannerStart);
        _bannerCancel = Theme.SecondaryButton(L.T("s3.cancel"));
        _bannerCancel.Bounds = new Rectangle(572, 34, 112, 36);
        _bannerCancel.Click += (_, _) => _cts?.Cancel();
        _banner.Controls.Add(_bannerCancel);
        Controls.Add(_banner);
        // 論理座標で組み立てたので表示倍率で一括拡大する（寸法＋フォント）。
        Theme.ScaleBodyControl(_banner);
    }

    private void Rescan()
    {
        if (_busy)
        {
            return;
        }

        var previousPort = _ports.Count > 0 ? SelectedPortName : null;
        var ports = SerialPortScanner.Enumerate();
        _ports.Clear();
        _ports.AddRange(ports);
        var previousIndex = previousPort is null
            ? -1
            : _ports.FindIndex(p => string.Equals(p.Name, previousPort, StringComparison.OrdinalIgnoreCase));
        _selectedPort = previousIndex >= 0 ? previousIndex : 0;
        if (previousIndex < 0)
        {
            _device = null;
        }
        _detectHasRun = true;

        if (_ports.Count == 0)
        {
            AppendLog(Msg.Of("s3.notfound"));
        }
        else
        {
            foreach (var port in _ports)
            {
                AppendLog(Msg.Of("s3.log.port", port.Name));
            }
        }

        if (_portCombo is not null)
        {
            _portCombo.Items.Clear();
            foreach (var port in _ports)
            {
                _portCombo.Items.Add(port.ToString());
            }

            if (_ports.Count > 0)
            {
                _portCombo.SelectedIndex = Math.Clamp(_selectedPort, 0, _ports.Count - 1);
            }
        }

        if (_detectLabel is not null)
        {
            _detectLabel.Text = DetectText();
            _detectLabel.ForeColor = DetectColor();
        }

        if (_detect is not null)
        {
            _detect.Enabled = _ports.Count > 0 && !_busy;
        }

        UpdateWriteButton();
        RaiseStateChanged();
    }

    private void OnPortSelected(object? sender, EventArgs e)
    {
        if (_portCombo is null)
        {
            return;
        }

        _selectedPort = Math.Max(0, _portCombo.SelectedIndex);
        // ポートを変えたら、前のポートの判定結果は捨てる。
        _device = null;
        UpdateDeviceLabel();
        UpdateWriteButton();
    }

    private void UpdateDeviceLabel()
    {
        if (_deviceLabel is null)
        {
            return;
        }

        _deviceLabel.Text = DeviceText();
        _deviceLabel.ForeColor = DeviceColor();
        _deviceLabel.Height = Math.Max(Theme.S(20), StackLayout.Measure(_deviceLabel.Text, _deviceLabel.Width, _deviceLabel.Font));
    }

    private IReadOnlyList<WriteMissingItem> MissingItems() =>
        WriteAttemptState.MissingItems(
            _ports.Count,
            _device is { IsEsp32S3: true },
            _package is not null,
            _packageInvalid,
            _keys is { Ok: true },
            _keysInvalid);

    private string ChecklistText()
    {
        var missing = MissingItems();
        if (missing.Count == 0)
        {
            return L.T("s3.check.allOk");
        }

        string Mark(bool ok) => ok ? "✓" : "✗";
        var lines = new[]
        {
            L.T("s3.check.title"),
            $"{Mark(_ports.Count > 0)} {L.T("s3.check.port")}" +
                (_ports.Count > 0 ? $": {SelectedPortName}" : string.Empty),
            $"{Mark(!missing.Contains(WriteMissingItem.Chip) && _ports.Count > 0)} {L.T("s3.check.chip")}",
            $"{Mark(_package is not null)} {L.T("s3.check.package")}",
            $"{Mark(_keys is { Ok: true })} {L.T("s3.check.keys")}",
        };
        return string.Join(Environment.NewLine, lines);
    }

    private Color ChecklistColor() => MissingItems().Count == 0 ? Theme.Accent : Theme.Muted;

    private static string MissingKey(WriteMissingItem item) => item switch
    {
        WriteMissingItem.Port => "s3.missing.port",
        WriteMissingItem.Chip => "s3.missing.chip",
        WriteMissingItem.Package => "s3.missing.package",
        WriteMissingItem.PackageInvalid => "s3.missing.packageInvalid",
        WriteMissingItem.Keys => "s3.missing.keys",
        _ => "s3.missing.keysInvalid",
    };

    private void UpdateWriteButton()
    {
        // ボタンは処理中以外は常時押せる。不足は押下時に警告する
        // （失敗後に押せなくなる問題の再発防止も兼ねる）。
        if (_write is not null)
        {
            _write.Enabled = !_busy;
            _write.Text = L.T(_busy ? "s3.writing" : "s3.write");
        }

        if (_checklist is not null)
        {
            _checklist.Text = ChecklistText();
            _checklist.ForeColor = ChecklistColor();
            _checklist.Height = Math.Max(Theme.S(20), StackLayout.Measure(_checklist.Text, _checklist.Width, _checklist.Font));
        }

        RefreshRequirementBanner();
    }

    private string SelectedPortName =>
        _ports.Count == 0 ? string.Empty : _ports[Math.Clamp(_selectedPort, 0, _ports.Count - 1)].Name;

    private void AppendLog(Msg message)
    {
        _logLines.Add((DateTime.Now, message));
        if (_logBox is not null)
        {
            var line = $"[{Timestamp(DateTime.Now)}] {L.Format(message)}";
            _logBox.AppendText(_logBox.TextLength == 0 ? line : Environment.NewLine + line);
        }
    }

    private void RenderLog()
    {
        if (_logBox is null)
        {
            return;
        }

        _logBox.Text = string.Join(
            Environment.NewLine,
            _logLines.Select(entry => $"[{Timestamp(entry.At)}] {L.Format(entry.Message)}"));
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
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

    private async void OnDetectClicked(object? sender, EventArgs e)
    {
        if (_busy || _ports.Count == 0)
        {
            return;
        }

        var portName = SelectedPortName;
        _busy = true;
        _device = null;
        _cts = new CancellationTokenSource();
        UpdateWriteButton();
        UpdateDeviceLabel();
        SetStatusMessage(Msg.Of("esp.connecting", portName), Theme.Muted);
        RaiseStateChanged();

        var token = _cts.Token;
        try
        {
            await WaitBootPromptAsync(token).ConfigureAwait(true);
            var (device, baud) = await Task.Run(
                () =>
                {
                    using var transport = new SerialPortTransport(portName);
                    var client = new Esp32BootloaderClient(
                        transport,
                        message => Post(() => AppendLog(message)));
                    var detected = client.Connect(
                        message => Post(() =>
                        {
                            SetStatusMessage(message, Theme.Muted);
                            if (message.Key == "esp.waitingBoot")
                            {
                                ShowBanner(Msg.Of("s3.banner.boot"), countdownSeconds: BootPromptWaitSeconds);
                            }
                        }),
                        token);
                    return (detected, client.IsFastBaud ? client.FastBaudRate : client.InitialBaudRate);
                },
                token).ConfigureAwait(true);

            _device = device;
            var message = Msg.Of("esp.device", device.ChipName, device.FlashSizeText, baud);
            AppendLog(message);
            SetStatusMessage(message, Theme.Accent);
        }
        catch (OperationCanceledException)
        {
            SetStatusMessage(Msg.Of("s3.canceled"), Theme.Danger);
        }
        catch (Esp32Exception ex)
        {
            AppendLog(Msg.Of("esp.detail", ex.Message));
            SetStatusMessage(ex.UserMessage, Theme.Danger);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            SetStatusMessage(Msg.Of("esp.portOpen", portName, ex.Message), Theme.Danger);
        }
        finally
        {
            HideBanner();
            _busy = false;
            _cts?.Dispose();
            _cts = null;
            UpdateWriteButton();
            UpdateDeviceLabel();
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    private async void OnWriteClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var missing = MissingItems();
        if (missing.Count > 0)
        {
            var lines = missing.Select(item => "・" + L.T(MissingKey(item)));
            var body = L.T("s3.missing.intro") + Environment.NewLine + string.Join(Environment.NewLine, lines);
            SetStatusMessage(Msg.Of("s3.missing.title"), Theme.Danger);
            AppendLog(Msg.Of("s3.missing.title"));
            UpdateWriteButton();
            MessageBox.Show(
                this,
                body,
                L.T("s3.missing.title"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var portName = SelectedPortName;
        var package = _package;
        var keys = _keys;
        if (package is null || keys is not { Ok: true } || keys.Blob is null)
        {
            // MissingItems と矛盾しないはずだが、念のための安全側。
            SetStatusMessage(Msg.Of("s3.needBoth"), Theme.Danger);
            return;
        }

        _busy = true;
        _done = false;
        _cts = new CancellationTokenSource();
        _logLines.Clear();
        _logBox?.Clear();
        _progressValue = 0;
        if (_progressBar is not null)
        {
            _progressBar.Value = 0;
        }

        SetStatusMessage(Msg.Of("esp.validating"), Theme.Muted);
        UpdateWriteButton();
        RaiseStateChanged();

        AppendLog(Msg.Of("s3.log.target", portName, package.Version ?? L.T("s3.pkg.unknownVersion")));

        var progress = new Progress<int>(percent =>
        {
            _progressValue = Math.Clamp(percent, 0, 100);
            if (_progressBar is not null)
            {
                _progressBar.Value = _progressValue;
            }

            SetStatusMessage(Msg.Of("s3.progress", _progressValue), Theme.Muted);
        });

        try
        {
            // BOOT + RST の案内を出し、実際に30秒待ってから書き込みを始める。
            await WaitBootPromptAsync(_cts.Token).ConfigureAwait(true);

            var outcome = await _installer.FlashAsync(
                portName,
                package,
                keys.Blob,
                progress,
                message => Post(() => AppendLog(message)),
                message => Post(() =>
                {
                    SetStatusMessage(message, Theme.Muted);
                    if (message.Key == "esp.waitingBoot")
                    {
                        ShowBanner(Msg.Of("s3.banner.boot"), countdownSeconds: BootPromptWaitSeconds);
                    }
                    else if (message.Key is "esp.erasing" or "esp.writingImage"
                             or "esp.writingKeys" or "esp.verifyingImage"
                             or "esp.verifyingKeys" or "esp.done")
                    {
                        HideBanner();
                    }
                }),
                _cts.Token, _package?.KeysOffset ?? ProdKeys.KeysOffset).ConfigureAwait(true);

            _done = outcome.Success;
            _progressValue = outcome.Success ? 100 : _progressValue;
            if (_progressBar is not null)
            {
                _progressBar.Value = _progressValue;
            }

            SetStatusMessage(outcome.Message, outcome.Success ? Theme.Accent : Theme.Danger);
            AppendLog(outcome.Message);

            MessageBox.Show(
                this,
                L.Format(outcome.Message),
                L.T(outcome.Success ? "s3.dialog.done" : "s3.dialog.fail"),
                MessageBoxButtons.OK,
                outcome.Success ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        }
        catch (OperationCanceledException)
        {
            SetStatusMessage(Msg.Of("s3.canceled"), Theme.Danger);
            AppendLog(Msg.Of("s3.canceled"));
        }
        catch (Exception ex)
        {
            var message = Msg.Of("s3.error", ex.Message);
            SetStatusMessage(message, Theme.Danger);
            AppendLog(message);
        }
        finally
        {
            HideBanner();
            // 成功時のみ鍵 blob をゼロ化する。失敗・キャンセル時はメモリに保持し、
            // prod.keys を選び直さずにそのまま再試行できるようにする。
            if (!WriteAttemptState.RetainKeysAfterAttempt(_done))
            {
                keys.Zeroize();
                _keys = null;
                _keysInvalid = false;
                _keysMessage = Msg.Of("s3.keys.done");
                _keysColor = Theme.Accent;
            }
            else
            {
                _keysMessage = Msg.Of("s3.keys.retained");
                _keysColor = Theme.Accent;
            }

            _busy = false;
            _cts?.Dispose();
            _cts = null;
            UpdateWriteButton();
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    private void OnPackageClicked(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = L.T("s3.pkg.dialog.title"),
            Filter = L.T("s3.pkg.dialog.filter"),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _package = AutoloaderPackage.TryLoad(dialog.FileName, out var error);
        _packageInvalid = _package is null;
        _packageFromCache = false;
        if (_package is null)
        {
            _packageMessage = error;
            _packageColor = Theme.Danger;
        }
        else
        {
            _packageMessage = Msg.Of(
                "s3.pkg.ok",
                _package.SourceName,
                _package.Version ?? L.T("s3.pkg.unknownVersion"),
                _package.Images.Count);
            _packageColor = Theme.Accent;
        }

        AppendLog(_packageMessage.Value);
        ApplyLanguage();
    }


    private async void OnPackageAutoClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        _downloading = true;
        _cts = new CancellationTokenSource();
        UpdateWriteButton();
        RaiseStateChanged();
        ApplyLanguage();

        try
        {
            var downloader = new PinnedDownloader();
            var forceRefresh = _packageFromCache;
            var path = await downloader.GetAsync(
                PlacementSession.CurrentSelection.Esp32Package,
                (received, total) => Post(() =>
                {
                    var percent = total > 0 ? (int)Math.Clamp(received * 100 / total, 0, 100) : 0;
                    _progressValue = percent;
                    if (_progressBar is not null)
                    {
                        _progressBar.Value = percent;
                    }

                    SetStatusMessage(Msg.Of("s3.pkg.downloading", percent), Theme.Muted);
                }),
                message => Post(() => AppendLog(message)),
                _cts.Token,
                forceRefresh).ConfigureAwait(true);

            _package = TryLoadSelected(path, out var error);
            _packageInvalid = _package is null;
            _packageFromCache = _package is not null;
            if (_package is null)
            {
                _packageMessage = error;
                _packageColor = Theme.Danger;
            }
            else
            {
                _packageMessage = Msg.Of(
                    "dl.cache.cached",
                    PlacementSession.CurrentSelection.Esp32Package.FileName,
                    PlacementSession.CurrentSelection.Esp32Package.SizeText,
                    path);
                _packageColor = Theme.Accent;
            }

            AppendLog(_packageMessage.Value);
            SetStatusMessage(_packageMessage.Value, _packageColor);
        }
        catch (OperationCanceledException)
        {
            SetStatusMessage(Msg.Of("s3.canceled"), Theme.Danger);
            AppendLog(Msg.Of("s3.canceled"));
        }
        catch (PinnedDownloadException ex)
        {
            SetStatusMessage(ex.UserMessage, Theme.Danger);
            AppendLog(ex.UserMessage);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or UnauthorizedAccessException)
        {
            var message = Msg.Of("s3.pkg.downloadFailed");
            SetStatusMessage(message, Theme.Danger);
            AppendLog(message);
            AppendLog(Msg.Of("s3.error", ex.Message));
        }
        finally
        {
            _busy = false;
            _downloading = false;
            _cts?.Dispose();
            _cts = null;
            // 失敗・キャンセルでキャッシュが消えていたら表示も実態に合わせる。
            RefreshPackageCacheState();
            UpdateWriteButton();
            RaiseStateChanged();
            ApplyLanguage();
        }
    }

    private void OnKeysClicked(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = L.T("s3.keys.dialog.title"),
            Filter = L.T("s3.keys.dialog.filter"),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _keys?.Zeroize();
        _keys = ProdKeys.TryLoadFile(dialog.FileName, out var error);
        if (_keys is null)
        {
            _keysInvalid = true;
            _keysMessage = error;
            _keysColor = Theme.Danger;
        }
        else if (!_keys.Ok)
        {
            _keysInvalid = true;
            _keysMessage = Msg.Of("s3.keys.ng", string.Join(", ", _keys.MissingNames));
            _keysColor = Theme.Danger;
            _keys.Zeroize();
            _keys = null;
        }
        else
        {
            _keysInvalid = false;
            // パスだけ記憶する（鍵の中身は設定ファイルに書かない）。
            SettingsStore.CreateDefault().TrySaveProdKeysPath(dialog.FileName, out _);
            _keysMessage = Msg.Of("s3.keys.okPath", dialog.FileName);
            _keysColor = Theme.Accent;
        }

        AppendLog(_keysMessage.Value);
        ApplyLanguage();
    }
}
