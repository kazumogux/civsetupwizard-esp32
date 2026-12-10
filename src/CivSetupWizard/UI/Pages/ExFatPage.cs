using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.ExFat;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// S8: exFAT 有効化（任意）。
/// kaiHEN / ounceshell 起動済みの本体へ、ユーザーが用意した既存の
/// nx2-exfat-installer.nro を ounceshell FTP で sdcard/switch/ へ送るだけ。
/// インストーラー・ファームウェア・prod.keys は同梱もダウンロードもしない。
/// 表示は「送信完了」までで、exFAT の適用成功は断定しない。
/// </summary>
internal sealed class ExFatPage : WizardPage
{
    private readonly List<(DateTime At, string Text)> _logLines = new();

    private bool _agreed;
    private bool _skipped;
    private bool _busy;
    private ExFatSendState _state = ExFatSendState.Idle;
    private string? _installerPath;
    private ExFatInstallerCheck? _installerCheck;
    private string? _builtTarget;
    private int _progressValue;
    private Msg? _status;
    private Color _statusColor = Theme.Muted;

    private TextBox? _ipBox;
    private TextBox? _portBox;
    private TextBox? _userBox;
    private TextBox? _passwordBox;
    private Button? _pickButton;
    private Label? _fileLabel;
    private CheckBox? _agreeBox;
    private Button? _sendButton;
    private ProgressBar? _progressBar;
    private Label? _progressLabel;
    private Label? _statusLabel;
    private TextBox? _logBox;
    private CheckBox? _skipBox;
    private Button? _autoButton;
    private bool _autoFetchTried;
    private readonly ExFatCompanionPicker _companions = new();
    private PlacementRoute _builtRoute = PlacementSession.Route;

    public override string ChipKey => "chip.exfat";

    public override string TitleKey => "exfat.title";

    public override string DescriptionKey => "exfat.desc";

    public override bool CanAdvance => PlacementSession.IsSdRoute
        ? PlacementRoutes.CanAdvanceExFatSdRoute(PlacementSession.ExFatInstallerPlaced, _skipped)
        : ExFatPlan.CanAdvance(_state, _skipped);

    public override bool IsBusy => _busy;

    public override void OnEnter()
    {
        if (_busy)
        {
            return;
        }

        // キャッシュ済みインストーラーは選択済みにしておく。
        if (_installerPath is null && ExFatInstallerFetcher.TryGetCached(out var cached))
        {
            _installerPath = cached;
            _installerCheck = ExFatPlan.ValidateInstaller(cached);
        }

        var current = ConsoleSession.Address;
        if (_builtTarget != current)
        {
            // 接続先が変わったら、前回の送信結果は今の接続先のものではないので捨てる
            _builtTarget = current;
            if (_state == ExFatSendState.Sent)
            {
                _state = ExFatSendState.Idle;
                _status = null;
                _progressValue = 0;
            }
        }

        // 配置記録・経路の最新状態で必ず作り直す
        // （S5 で配置したのに古い「配置記録がありません」が残らないように）。
        ApplyLanguage();

        // FTP 経由ではインストーラーを自動ダウンロードして選択済みにする（初回のみ）。
        if (!PlacementSession.IsSdRoute && !_autoFetchTried && _installerPath is null)
        {
            _autoFetchTried = true;
            _ = FetchInstallerAsync();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        _builtRoute = PlacementSession.Route;

        if (PlacementSession.IsSdRoute)
        {
            // SD カード経由: FTP 送信 UI は出さず、配置済み案内と本体側手順だけを表示する。
            stack.AddBody(L.T("exfat.route.sd.body"), 12);
            stack.AddNotice(L.T("exfat.warn.sd"), 14);
            stack.AddSmall(
                L.T(PlacementSession.ExFatInstallerPlaced
                    ? "exfat.route.sd.placed"
                    : "exfat.route.sd.notPlaced"),
                4);
            var placedCompanions = PlacementSession.PlacedCompanions;
            if (placedCompanions.Count > 0)
            {
                stack.AddSmall(
                    L.F(
                        "exfat.route.sd.companionPlaced",
                        string.Join(", ", placedCompanions.Select(ExFatCompanions.DisplayName))),
                    4);
            }

            var missingCompanions = ExFatCompanions.All
                .Where(kind => !placedCompanions.Contains(kind))
                .ToArray();
            if (missingCompanions.Length > 0)
            {
                var missingLabel = Theme.Label(
                    L.F(
                        "exfat.route.sd.companionMissing",
                        string.Join(", ", missingCompanions.Select(ExFatCompanions.DisplayName))),
                    9f, FontStyle.Bold, Theme.Danger);
                stack.Add(
                    missingLabel,
                    Math.Max(20, StackLayout.Measure(missingLabel.Text, stack.Width)),
                    8);
            }
            stack.AddLinkedSmall(L.T("exfat.source.note"), L.T("exfat.source.linkText"), ExFatInstallerSource.ThreadUrl, 8);
            stack.AddNotice(ExFatInstallerSource.SdLayout, 12);
            AddConsoleSteps(stack);
            _skipBox = Theme.CheckBox(L.T("exfat.skip"));
            _skipBox.Checked = _skipped;
            _skipBox.CheckedChanged += (_, _) =>
            {
                _skipped = _skipBox?.Checked == true;
                RaiseStateChanged();
            };
            stack.Add(_skipBox, 24, 0);
            return;
        }

        stack.AddBody(L.T("exfat.body"), 12);
        stack.AddNotice(L.T("exfat.route.ftp.premise"), 10);
        stack.AddNotice(L.T("exfat.warn.ftp"), 14);

        // --- 接続先 ---
        stack.AddSection(L.T("exfat.target.heading"), 6);

        var ipY = stack.Y;
        AddFieldLabel(stack, L.T("apps.target.ip"), 0, ipY, 76);
        _ipBox = Theme.TextBox();
        _ipBox.Text = ConsoleSession.Address ?? string.Empty;
        _ipBox.PlaceholderText = "192.168.1.19";
        _ipBox.Bounds = new Rectangle(80, ipY, 160, 26);
        _ipBox.TextChanged += (_, _) =>
        {
            ConsoleSession.TrySetAddress(_ipBox?.Text);
            SyncControls();
            RaiseStateChanged();
        };
        Body.Controls.Add(_ipBox);
        var ipNote = Theme.Label(
            ConsoleSession.HasAddress
                ? L.F("exfat.target.ok", ConsoleSession.Address ?? string.Empty)
                : L.T("exfat.target.none"),
            8.8f, FontStyle.Regular,
            ConsoleSession.HasAddress ? Theme.Accent : Theme.Danger);
        ipNote.Bounds = new Rectangle(252, ipY + 5, stack.Width - 252, 22);
        stack.AddAt(ipNote, ipNote.Bounds, 0);
        stack.Space(ipY + 34 - stack.Y);

        // --- FTP の設定（S7 と同じセッション値を共有する） ---
        var ftpY = stack.Y;
        AddFieldLabel(stack, L.T("apps.ftp.port"), 0, ftpY, 46);
        _portBox = Theme.TextBox();
        _portBox.Text = HomebrewSession.PortText;
        _portBox.Bounds = new Rectangle(50, ftpY, 58, 26);
        _portBox.TextChanged += (_, _) => HomebrewSession.TrySetPort(_portBox?.Text, out _);
        Body.Controls.Add(_portBox);

        AddFieldLabel(stack, L.T("apps.ftp.user"), 120, ftpY, 50);
        _userBox = Theme.TextBox();
        _userBox.Text = HomebrewSession.User;
        _userBox.Bounds = new Rectangle(172, ftpY, 96, 26);
        _userBox.TextChanged += (_, _) => HomebrewSession.User = _userBox?.Text ?? HomebrewSession.DefaultUser;
        Body.Controls.Add(_userBox);

        AddFieldLabel(stack, L.T("apps.ftp.password"), 280, ftpY, 62);
        _passwordBox = Theme.TextBox();
        _passwordBox.Text = HomebrewSession.Password;
        _passwordBox.UseSystemPasswordChar = true;
        _passwordBox.Bounds = new Rectangle(344, ftpY, 100, 26);
        _passwordBox.TextChanged += (_, _) => HomebrewSession.Password = _passwordBox?.Text ?? string.Empty;
        Body.Controls.Add(_passwordBox);
        stack.Space(ftpY + 30 - stack.Y);
        stack.AddSmall(L.T("apps.ftp.default"), 10);

        // --- インストーラー ---
        stack.AddSection(L.T("exfat.file.heading"), 6);
        stack.AddLinkedSmall(L.T("exfat.source.note"), L.T("exfat.source.linkText"), ExFatInstallerSource.ThreadUrl, 6);
        stack.AddNotice(ExFatInstallerSource.SdLayout, 8);
        _autoButton = Theme.PrimaryButton(L.T("exfat.auto.button"));
        _autoButton.Width = 320;
        _autoButton.Click += (_, _) => _ = FetchInstallerAsync(forceRefresh: true);
        stack.Add(_autoButton, 36, 6);
        _pickButton = Theme.SecondaryButton(L.T("exfat.file.pick"));
        _pickButton.Width = 232;
        _pickButton.Click += OnPickClicked;
        stack.Add(_pickButton, 32, 6);

        _fileLabel = Theme.Label(FileStatusText(), 9f, FontStyle.Regular, FileStatusColor());
        stack.Add(_fileLabel, Math.Max(20, StackLayout.Measure(_fileLabel.Text, stack.Width)), 10);

        // --- 付随ファイル（インストーラーと一緒に FTP 送信する） ---
        stack.AddSmall(L.T("exfat.companion.ftpNote"), 6);
        _companions.Build(stack, this, _busy, () =>
        {
            ApplyLanguage();
            RaiseStateChanged();
        });

        // --- 同意と送信 ---
        _agreeBox = Theme.CheckBox(L.T("exfat.agree"));
        _agreeBox.Checked = _agreed;
        _agreeBox.CheckedChanged += (_, _) =>
        {
            _agreed = _agreeBox?.Checked == true;
            SyncControls();
            RaiseStateChanged();
        };
        stack.Add(_agreeBox, 24, 12);

        _sendButton = Theme.PrimaryButton(L.T(_busy ? "exfat.sending" : "exfat.send"));
        _sendButton.Width = 232;
        _sendButton.Click += OnSendClicked;
        stack.Add(_sendButton, 40, 10);

        _progressBar = Theme.Progress();
        _progressBar.Value = Math.Clamp(_progressValue, 0, 100);
        stack.Add(_progressBar, 16, 6);

        _progressLabel = Theme.Label(ProgressText(), 8.8f, FontStyle.Regular, Theme.Muted);
        stack.Add(_progressLabel, 20, 4);

        _statusLabel = Theme.Label(StatusText(), 9.2f, FontStyle.Regular, _status is null ? Theme.Muted : _statusColor);
        stack.Add(_statusLabel, Math.Max(22, StackLayout.Measure(_statusLabel.Text, stack.Width)), 12);

        // --- 送信後の本体側手順 ---
        AddConsoleSteps(stack);

        // --- ログ ---
        stack.AddSection(L.T("exfat.log.heading"), 4);
        _logBox = CreateLogBox();
        stack.Add(_logBox, 100, 10);
        RenderLog();

        _builtTarget = ConsoleSession.Address;

        _skipBox = Theme.CheckBox(L.T("exfat.skip"));
        _skipBox.Checked = _skipped;
        _skipBox.CheckedChanged += (_, _) =>
        {
            _skipped = _skipBox?.Checked == true;
            RaiseStateChanged();
        };
        stack.Add(_skipBox, 24, 0);

        SyncControls();
    }

    private static void AddConsoleSteps(StackLayout stack)
    {
        var sd = PlacementSession.IsSdRoute;
        stack.AddSection(L.T(sd ? "exfat.steps.heading.sd" : "exfat.steps.heading.ftp"), 8);
        stack.AddNumbered(
            "1", L.T("exfat.step1.title"),
            L.T(sd ? "exfat.step1.body.sd" : "exfat.step1.body.ftp"), 10);
        stack.AddNumbered("2", L.T("exfat.step2.title"), L.T("exfat.step2.body"), 10);
        stack.AddNumbered("3", L.T("exfat.step3.title"), L.T("exfat.step3.body"), 10);
        stack.AddNumbered("4", L.T("exfat.step4.title"), L.T("exfat.step4.body"), 10);
        stack.AddNumbered("5", L.T("exfat.step5.title"), L.T("exfat.step5.body"), 12);
        stack.AddNotice(L.T("exfat.note.2211"), 12);
    }

    /// <summary>公式配布元からインストーラーを取得して選択済みにする。</summary>
    private async Task FetchInstallerAsync(bool forceRefresh = false)
    {
        if (_busy)
        {
            return;
        }

        _busy = true;
        SyncControls();
        RaiseStateChanged();
        try
        {
            var result = await ExFatInstallerFetcher.GetAsync(
                new HttpDownloader(),
                (received, total) => Post(() =>
                {
                    _progressValue = total > 0
                        ? (int)Math.Clamp(received * 100 / total, 0, 100)
                        : 0;
                    SyncControls();
                }),
                message => Post(() => SetStatus(message, Theme.Muted)),
                CancellationToken.None,
                forceRefresh: forceRefresh);
            if (result.Ok && result.Path is not null)
            {
                _installerPath = result.Path;
                _installerCheck = ExFatPlan.ValidateInstaller(result.Path);
                SetStatus(
                    Msg.Of(result.FromCache ? "exfat.fetch.cacheHit" : "exfat.fetch.done",
                        ExFatInstallerSource.ZipEntryPath),
                    Theme.Accent);
                AppendLog(FileStatusText());
            }
            else
            {
                SetStatus(result.Error ?? Msg.Of("exfat.fetch.failed", "-"), Theme.Danger);
            }
        }
        catch (Exception ex)
        {
            SetStatus(Msg.Of("exfat.fetch.failed", ex.GetType().Name), Theme.Danger);
        }
        finally
        {
            _busy = false;
            _progressValue = 0;
            Post(ApplyLanguage);
            RaiseStateChanged();
        }
    }

    private static void AddFieldLabel(StackLayout stack, string text, int left, int top, int width)
    {
        var label = Theme.Label(text, 8.6f, FontStyle.Regular, Theme.Muted);
        label.Bounds = new Rectangle(left, top + 5, width, 18);
        stack.AddAt(label, label.Bounds, 0);
    }

    private string FileStatusText()
    {
        if (_installerCheck is null)
        {
            return L.T("exfat.file.none");
        }

        if (!_installerCheck.Ok)
        {
            return L.Format(_installerCheck.Error ?? Msg.Of("exfat.error.noFile"));
        }

        var text = L.F(
            "exfat.file.ok",
            _installerCheck.FileName ?? ExFatPlan.ExpectedInstallerName,
            ReleaseSource.FormatBytes(_installerCheck.Size));
        return _installerCheck.NameMismatch
            ? text + Environment.NewLine + L.T("exfat.file.nameWarn")
            : text;
    }

    private Color FileStatusColor() =>
        _installerCheck is null ? Theme.Muted : _installerCheck.Ok ? Theme.Accent : Theme.Danger;

    private string ProgressText() =>
        _busy || _state == ExFatSendState.Sent
            ? L.F("exfat.progress.upload", _progressValue)
            : L.T("exfat.progress.idle");

    private string StatusText() => _status is { } message ? L.Format(message) : string.Empty;

    private void SyncControls()
    {
        var hasTarget = ConsoleSession.HasAddress;
        var canSend = ExFatPlan.CanSend(
            _agreed,
            _installerCheck?.Ok == true,
            hasTarget,
            _busy,
            folderSelectionValid: true);

        if (_agreeBox is not null)
        {
            _agreeBox.Enabled = !_busy;
        }

        if (_sendButton is not null)
        {
            _sendButton.Enabled = canSend;
            _sendButton.Text = L.T(_busy ? "exfat.sending" : "exfat.send");
        }

        if (_pickButton is not null)
        {
            _pickButton.Enabled = !_busy;
        }

        if (_autoButton is not null)
        {
            _autoButton.Enabled = !_busy;
        }


        if (_skipBox is not null)
        {
            _skipBox.Enabled = !_busy;
        }

        foreach (var box in new[] { _portBox, _userBox, _passwordBox })
        {
            if (box is not null)
            {
                box.Enabled = !_busy;
            }
        }

        if (_progressBar is not null)
        {
            _progressBar.Value = Math.Clamp(_progressValue, 0, 100);
        }

        if (_progressLabel is not null)
        {
            _progressLabel.Text = ProgressText();
        }
    }

    private void SetStatus(Msg message, Color color)
    {
        _status = message;
        _statusColor = color;
        if (_statusLabel is not null && !_statusLabel.IsDisposed)
        {
            _statusLabel.Text = L.Format(message);
            _statusLabel.ForeColor = color;
            _statusLabel.Height = Math.Max(20, StackLayout.Measure(_statusLabel.Text, _statusLabel.Width));
        }
    }

    private void AppendLog(string text)
    {
        _logLines.Add((DateTime.Now, text));
        if (_logLines.Count > 200)
        {
            _logLines.RemoveAt(0);
        }

        if (_logBox is not null && !_logBox.IsDisposed)
        {
            var line = $"[{Timestamp(DateTime.Now)}] {text}";
            _logBox.AppendText(_logBox.TextLength == 0 ? line : Environment.NewLine + line);
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }
    }

    private void RenderLog()
    {
        if (_logBox is null || _logBox.IsDisposed)
        {
            return;
        }

        _logBox.Text = string.Join(
            Environment.NewLine,
            _logLines.Select(entry => $"[{Timestamp(entry.At)}] {entry.Text}"));
        _logBox.SelectionStart = _logBox.TextLength;
        _logBox.ScrollToCaret();
    }

    /// <summary>通信は別スレッドから戻ることがあるので、UI 更新は UI スレッドに寄せる。</summary>
    private void Post(Action action)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(action);
            }
            catch (ObjectDisposedException)
            {
                // 画面が閉じている
            }
            catch (InvalidOperationException)
            {
                // ハンドルが無い
            }

            return;
        }

        action();
    }

    private void OnPickClicked(object? sender, EventArgs e)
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

        _installerPath = dialog.FileName;
        _installerCheck = ExFatPlan.ValidateInstaller(_installerPath);
        if (_state == ExFatSendState.Sent)
        {
            _state = ExFatSendState.Idle;
            _status = null;
            _progressValue = 0;
        }

        AppendLog(FileStatusText());
        ApplyLanguage();
        RaiseStateChanged();
    }

    private FtpEndpoint? BuildEndpoint(out Msg error)
    {
        error = Msg.Of("exfat.error.noTarget");
        var target = ConsoleSession.Address;
        if (target is null)
        {
            return null;
        }

        if (!HomebrewSession.TrySetPort(_portBox?.Text, out _))
        {
            error = Msg.Of("ep.port", _portBox?.Text ?? string.Empty);
            return null;
        }

        HomebrewSession.User = string.IsNullOrWhiteSpace(_userBox?.Text) ? HomebrewSession.DefaultUser : _userBox.Text;
        HomebrewSession.Password = _passwordBox?.Text ?? string.Empty;

        return new FtpEndpoint(target, HomebrewSession.Port, HomebrewSession.User, HomebrewSession.Password);
    }

    private async void OnSendClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (!_agreed)
        {
            SetStatus(Msg.Of("exfat.needAgree"), Theme.Danger);
            return;
        }

        // 送信直前に再検証する（選択後にファイルが差し替わっていた場合に止める）
        _installerCheck = ExFatPlan.ValidateInstaller(_installerPath);
        if (!_installerCheck.Ok || _installerPath is null)
        {
            SetStatus(_installerCheck.Error ?? Msg.Of("exfat.error.noFile"), Theme.Danger);
            ApplyLanguage();
            return;
        }

        var companionPlan = _companions.TryPlan(out var companionError);
        if (companionPlan is null)
        {
            SetStatus(companionError, Theme.Danger);
            ApplyLanguage();
            return;
        }

        if (!companionPlan.Complete)
        {
            var answer = MessageBox.Show(
                this,
                L.F(
                    "exfat.send.confirm.body",
                    string.Join(", ", companionPlan.MissingKinds.Select(ExFatCompanions.DisplayName))),
                L.T("exfat.send.confirm.title"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (answer != DialogResult.Yes)
            {
                return;
            }
        }

        var endpoint = BuildEndpoint(out var error);
        if (endpoint is null)
        {
            SetStatus(error, Theme.Danger);
            return;
        }

        _busy = true;
        _state = ExFatSendState.Sending;
        _skipped = false;
        _progressValue = 0;
        if (_skipBox is not null)
        {
            _skipBox.Checked = false;
        }

        AppendLog(L.F("exfat.log.start", _installerCheck.FileName ?? ExFatPlan.ExpectedInstallerName));
        SetStatus(Msg.Of("exfat.sending"), Theme.Muted);
        SyncControls();
        RaiseStateChanged();

        try
        {
            var sendFiles = new List<(string LocalPath, string RelativePath)>
            {
                (_installerPath, "nx2-exfat-installer/" + ExFatPlan.ExpectedInstallerName),
            };
            sendFiles.AddRange(companionPlan.Files.Select(f =>
                (f.SourcePath, f.RelativePath["switch/".Length..])));
            var outcome = await HomebrewInstaller.UploadFilesAsync(
                sendFiles,
                endpoint,
                line => Post(() => AppendLog(line)),
                value => Post(() =>
                {
                    _progressValue = value.Percent;
                    SyncControls();
                }),
                CancellationToken.None);

            if (outcome.Ok && outcome.FileName is not null && outcome.RemotePath is not null)
            {
                _state = ExFatSendState.Sent;
                _progressValue = 100;
                // 「成功」ではなく「送信完了（適用は未検証）」までしか言わない
                SetStatus(Msg.Of("exfat.done", outcome.FileName, outcome.RemotePath), Theme.Accent);
                AppendLog(L.Format(_status!.Value));
                AppendLog(L.T("exfat.done.note"));
            }
            else
            {
                _state = ExFatSendState.Failed;
                var reason = outcome.Error ?? Msg.Of("exfat.error.io", "-");
                SetStatus(Msg.Of("exfat.failed", L.Format(reason)), Theme.Danger);
                AppendLog(L.Format(_status!.Value));
            }
        }
        catch (Exception ex)
        {
            _state = ExFatSendState.Failed;
            SetStatus(Msg.Of("exfat.failed", ex.Message), Theme.Danger);
            AppendLog(ex.Message);
        }
        finally
        {
            _busy = false;
            SyncControls();
            RaiseStateChanged();
        }
    }
}
