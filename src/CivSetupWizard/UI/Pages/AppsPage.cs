using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「8 アプリ」: 自作ソフトを入れる。
/// 一覧のカードを押すと、配布元の最新リリースから .nro を取得し、
/// ounceshell の内蔵 FTP で sdcard/switch へ送る。
///
/// 画面寸法（読み取り用）:
///   カード 312 x 118 / 間隔 14 / 2 列（左 x=0, 右 x=326）
///   名前 12,9 / カテゴリ 12,28 / 配布元 12,44 / 備考 12,60（高さ 20）
///   状態 12,88（幅 200）/ ボタン 214,84（86 x 26）
/// </summary>
internal sealed class AppsPage : WizardPage
{
    private const int CardWidth = 312;
    private const int CardHeight = 118;
    private const int CardGap = 14;

    private readonly HttpDownloader _downloader;
    private readonly IReadOnlyList<HomebrewApp> _bundled;
    private readonly List<(DateTime At, string Text)> _logLines = new();
    private readonly Dictionary<string, Msg> _cardErrors = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(HomebrewApp App, Label Status, Button Button)> _cards = new();

    private IReadOnlyList<HomebrewApp> _catalog;
    private IReadOnlyCollection<string>? _remoteNames;
    private string _category = HomebrewCategories.All;
    private string _search = string.Empty;
    private bool _suppressFilter;

    private bool _testing;
    private bool _busy;
    private string? _activeAppId;
    private Msg? _testMessage;
    private Color _testColor = Theme.Muted;
    private Msg? _statusMessage;
    private Color _statusColor = Theme.Muted;
    private HomebrewProgress _progress = new(HomebrewPhase.Idle, 0);
    private string? _builtTarget;

    private TextBox? _ipBox;
    private TextBox? _portBox;
    private TextBox? _userBox;
    private TextBox? _passwordBox;
    private Button? _testButton;
    private Label? _testLabel;
    private ComboBox? _categoryCombo;
    private TextBox? _searchBox;
    private Button? _refreshButton;
    private Label? _countLabel;
    private Button? _pickButton;
    private Label? _statusLabel;
    private ProgressBar? _progressBar;
    private Label? _progressLabel;
    private TextBox? _logBox;
    private bool _refocusSearch;
    private bool _autoRefreshed;
    private bool _refreshing;
    private PlacementRoute _builtRoute = PlacementSession.Route;

    public AppsPage(HttpDownloader downloader)
    {
        _downloader = downloader;
        _bundled = HomebrewResources.LoadCatalog();
        _catalog = _bundled;
    }

    public override string ChipKey => "chip.apps";

    public override string TitleKey => "apps.title";

    public override string DescriptionKey => "apps.desc";

    public override bool CanAdvance => !_busy;

    public override bool IsBusy => _busy;

    public override void OnEnter()
    {
        var target = ConsoleSession.Address;
        if (_builtTarget != target || _builtRoute != PlacementSession.Route)
        {
            _builtTarget = target;
            _remoteNames = target is null ? null : HomebrewSession.RemoteNames;
            ApplyLanguage();
        }
        else
        {
            SyncControls();
        }

        // 画面を開いたら一覧を自動で 1 回更新する（PC のネット取得のみで IP 不要）。
        if (!_autoRefreshed && !_busy)
        {
            _autoRefreshed = true;
            _ = RefreshListAsync();
        }
    }

    protected override void BuildUi(StackLayout stack)
    {
        // 組み直し中の TextChanged / SelectedIndexChanged で再入しないようにする
        _suppressFilter = true;
        _builtRoute = PlacementSession.Route;

        if (PlacementSession.IsSdRoute)
        {
            // SD カード経由: FTP 送信 UI は出さず、配置済み案内だけを表示する。
            stack.AddBody(L.T("apps.route.sd.body"), 12);
            stack.AddNotice(L.T("apps.warn"), 14);
            var placed = PlacementSession.PlacedFiles;
            stack.AddSmall(
                placed.Count > 0
                    ? L.F("apps.route.sd.placed", string.Join(", ", placed))
                    : L.T("apps.route.sd.none"),
                8);
            stack.AddSmall(L.T("apps.list.autoNote"), 8);
            if (_testMessage is { } refreshMessage)
            {
                stack.AddSmall(L.Format(refreshMessage), 8);
            }

            _suppressFilter = false;
            return;
        }

        stack.AddBody(L.T("apps.body"), 12);
        stack.AddNotice(L.T("apps.route.ftp.premise"), 10);
        stack.AddNotice(L.T("apps.warn"), 14);
        stack.AddSmall(L.T("apps.list.autoNote"), 12);

        // --- 接続先 ---
        stack.AddSection(L.T("apps.target.heading"), 6);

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
                ? L.F("apps.target.ok", ConsoleSession.Address ?? string.Empty)
                : L.T("apps.target.none"),
            8.8f, FontStyle.Regular,
            ConsoleSession.HasAddress ? Theme.Accent : Theme.Danger);
        ipNote.Bounds = new Rectangle(252, ipY + 5, stack.Width - 252, 22);
        stack.AddAt(ipNote, ipNote.Bounds, 0);
        stack.Space(ipY + 34 - stack.Y);

        // --- FTP の設定（ポート / ユーザー / パスワード / 接続テスト） ---
        var ftpY = stack.Y;
        AddFieldLabel(stack, L.T("apps.ftp.port"), 0, ftpY, 46);
        _portBox = Theme.TextBox();
        _portBox.Text = HomebrewSession.PortText;
        _portBox.Bounds = new Rectangle(50, ftpY, 58, 26);
        _portBox.TextChanged += OnPortChanged;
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

        _testButton = Theme.SecondaryButton(L.T(_testing ? "apps.ftp.testing" : "apps.ftp.test"));
        _testButton.Bounds = new Rectangle(456, ftpY, 180, 28);
        _testButton.Click += OnTestClicked;
        Body.Controls.Add(_testButton);
        stack.Space(ftpY + 30 - stack.Y);

        stack.AddSmall(L.T("apps.ftp.default"), 4);

        _testLabel = Theme.Label(
            _testMessage is { } message ? L.Format(message) : string.Empty,
            8.8f,
            FontStyle.Regular,
            _testMessage is null ? Theme.Muted : _testColor);
        stack.Add(_testLabel, Math.Max(20, StackLayout.Measure(_testLabel.Text, stack.Width, _testLabel.Font)), 8);

        stack.AddSeparator(10);

        // --- 絞り込み / 一覧の更新 ---
        var filterY = stack.Y;
        _categoryCombo = Theme.Combo();
        _categoryCombo.Bounds = new Rectangle(0, filterY, 140, 26);
        FillCategories();
        _categoryCombo.SelectedIndexChanged += OnCategoryChanged;
        Body.Controls.Add(_categoryCombo);

        _searchBox = Theme.TextBox();
        _searchBox.Text = _search;
        _searchBox.PlaceholderText = L.T("apps.search.placeholder");
        _searchBox.Bounds = new Rectangle(150, filterY, 240, 26);
        _searchBox.TextChanged += OnSearchChanged;
        Body.Controls.Add(_searchBox);

        _refreshButton = Theme.SecondaryButton(L.T("apps.list.refresh"));
        _refreshButton.Bounds = new Rectangle(400, filterY, 150, 28);
        _refreshButton.Click += OnRefreshClicked;
        Body.Controls.Add(_refreshButton);

        _countLabel = Theme.Label(string.Empty, 8.4f, FontStyle.Regular, Theme.Muted);
        _countLabel.Bounds = new Rectangle(558, filterY + 6, 80, 18);
        Body.Controls.Add(_countLabel);
        stack.Space(filterY + 36 - stack.Y);

        // --- カード（2 列） ---
        var filtered = Filtered();
        _cards.Clear();
        var gridTop = stack.Y;
        var rows = (filtered.Count + 1) / 2;
        for (var i = 0; i < filtered.Count; i++)
        {
            var app = filtered[i];
            var column = i % 2;
            var row = i / 2;
            var card = BuildCard(app);
            card.Bounds = new Rectangle(
                column * (CardWidth + CardGap),
                gridTop + row * (CardHeight + CardGap),
                CardWidth,
                CardHeight);
            Body.Controls.Add(card);
        }

        stack.Space(rows * (CardHeight + CardGap) + 4);

        // --- 手元のファイル ---
        stack.AddSection(L.T("apps.local.heading"), 4);
        stack.AddSmall(L.T("apps.note.pick"), 6);
        _pickButton = Theme.SecondaryButton(L.T("apps.button.pick"));
        _pickButton.Width = 232;
        _pickButton.Click += OnPickClicked;
        stack.Add(_pickButton, 32, 10);

        stack.AddSmall(L.T("apps.note.prereq"), 4);
        stack.AddSmall(L.T("apps.note.list"), 4);
        stack.AddSmall(L.T("apps.note.plugin"), 10);

        // --- 進捗 ---
        stack.AddSection(L.T("apps.progress.heading"), 6);
        _statusLabel = Theme.Label(
            _statusMessage is { } status ? L.Format(status) : string.Empty,
            9f,
            FontStyle.Bold,
            _statusMessage is null ? Theme.Muted : _statusColor);
        stack.Add(_statusLabel, Math.Max(20, StackLayout.Measure(_statusLabel.Text, stack.Width, _statusLabel.Font)), 6);
        _progressBar = Theme.Progress();
        stack.Add(_progressBar, 16, 6);
        _progressLabel = Theme.Label(ProgressText(), 8.8f, FontStyle.Regular, Theme.Muted);
        stack.Add(_progressLabel, 20, 10);

        // --- ログ ---
        stack.AddSection(L.T("apps.log.heading"), 4);
        _logBox = CreateLogBox();
        stack.Add(_logBox, 120, 0);
        RenderLog();

        _builtTarget = ConsoleSession.Address;
        UpdateCount();
        SyncControls();
        _suppressFilter = false;
    }

    private static void AddFieldLabel(StackLayout stack, string text, int left, int top, int width)
    {
        var label = Theme.Label(text, 8.6f, FontStyle.Regular, Theme.Muted);
        label.Bounds = new Rectangle(left, top + 5, width, 18);
        stack.AddAt(label, label.Bounds, 0);
    }

    private HomebrewCard BuildCard(HomebrewApp app)
    {
        var card = new HomebrewCard();

        // カードの地色（Theme.Subtle）に合わせて、ラベルは透過ではなく同色で塗る
        var name = Theme.Label(app.Name, 10.4f, FontStyle.Bold, Theme.Ink);
        name.AutoEllipsis = true;
        name.BackColor = Theme.Subtle;
        name.Bounds = new Rectangle(12, 9, CardWidth - 24, 18);
        card.Controls.Add(name);

        var metaText = $"{L.T("apps.cat." + app.CategoryKey)} · {KindText(app.Kind)}";
        var meta = Theme.Label(metaText, 8.2f, FontStyle.Regular, Theme.Muted);
        meta.BackColor = Theme.Subtle;
        meta.Bounds = new Rectangle(12, 28, CardWidth - 24, 14);
        card.Controls.Add(meta);

        var source = Theme.Label(app.SourceText, 8.2f, FontStyle.Regular, Theme.Muted);
        source.AutoEllipsis = true;
        source.BackColor = Theme.Subtle;
        source.Bounds = new Rectangle(12, 44, CardWidth - 24, 14);
        card.Controls.Add(source);

        var noteText = app.NoteForLocalizedUi(L.Current == AppLanguage.Japanese);
        if (!string.IsNullOrWhiteSpace(noteText))
        {
            var note = Theme.Label(noteText, 8f, FontStyle.Regular, Theme.Muted);
            note.AutoEllipsis = true;
            note.BackColor = Theme.Subtle;
            note.Bounds = new Rectangle(12, 60, CardWidth - 24, 20);
            card.Controls.Add(note);
        }

        var (statusText, statusColor) = Describe(app);
        var status = Theme.Label(statusText, 8.8f, FontStyle.Bold, statusColor);
        status.AutoEllipsis = true;
        status.BackColor = Theme.Subtle;
        status.Bounds = new Rectangle(12, 88, 196, 18);
        card.Controls.Add(status);

        var button = new Button
        {
            Text = ButtonText(app),
            Bounds = new Rectangle(CardWidth - 98, 82, 86, 26),
            FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Subtle,
            ForeColor = Theme.Ink,
            Font = Theme.Body(8.8f),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            FlatAppearance = { BorderSize = 1, BorderColor = Theme.Border },
        };
        button.Click += (_, _) => OnInstallClicked(app);
        card.Controls.Add(button);

        _cards.Add((app, status, button));
        SyncCard(app, status, button);
        return card;
    }

    private static string KindText(HomebrewKind kind) => kind switch
    {
        HomebrewKind.App => L.T("apps.kind.app"),
        HomebrewKind.Plugin => L.T("apps.kind.plugin"),
        _ => L.T("apps.kind.unknown"),
    };

    private (string Text, Color Color) Describe(HomebrewApp app)
    {
        if (_activeAppId == app.Id && _busy)
        {
            return (L.T("apps.state.installing"), Theme.Accent);
        }

        if (_cardErrors.TryGetValue(app.Id, out var reason))
        {
            return (L.F("apps.state.failed", L.Format(reason)), Theme.Danger);
        }

        var state = HomebrewStateResolver.Resolve(app, _remoteNames, HomebrewSession.InstalledIds);
        return state.Availability switch
        {
            HomebrewAvailability.Bundled => (L.T("apps.state.bundled"), Theme.Muted),
            HomebrewAvailability.PluginUnsupported => (L.T("apps.state.plugin"), Theme.Muted),
            HomebrewAvailability.ForeignHost => (L.T("apps.state.foreign"), Theme.Muted),
            _ => _remoteNames is null
                ? (L.T("apps.state.unknown"), Theme.Muted)
                : state.Installed
                    ? (L.T("apps.state.installed"), Theme.Accent)
                    : (L.T("apps.state.notInstalled"), Theme.Muted),
        };
    }

    private string ButtonText(HomebrewApp app)
    {
        var availability = HomebrewStateResolver.AvailabilityOf(app);
        if (availability == HomebrewAvailability.Bundled)
        {
            return L.T("apps.button.bundled");
        }

        if (availability != HomebrewAvailability.Installable)
        {
            return L.T("apps.button.manual");
        }

        if (_activeAppId == app.Id && _busy)
        {
            return L.T("apps.button.installing");
        }

        var state = HomebrewStateResolver.Resolve(app, _remoteNames, HomebrewSession.InstalledIds);
        return state.Installed ? L.T("apps.button.reinstall") : L.T("apps.button.install");
    }

    private void SyncCard(HomebrewApp app, Label status, Button button)
    {
        var (text, color) = Describe(app);
        status.Text = text;
        status.ForeColor = color;

        button.Text = ButtonText(app);
        var installable = HomebrewStateResolver.AvailabilityOf(app) == HomebrewAvailability.Installable;
        button.Enabled = installable && !_busy && ConsoleSession.HasAddress;
        button.BackColor = Theme.Subtle;
        button.ForeColor = installable ? Theme.Ink : Theme.Muted;
    }

    private void SyncCards()
    {
        foreach (var (app, status, button) in _cards)
        {
            if (status.IsDisposed || button.IsDisposed)
            {
                continue;
            }

            SyncCard(app, status, button);
        }
    }

    private IReadOnlyList<HomebrewApp> Filtered()
    {
        var search = _search.Trim();
        return _catalog
            .Where(app => _category == HomebrewCategories.All || app.CategoryKey == _category)
            .Where(app => search.Length == 0 ||
                          app.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                          app.Repo.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void FillCategories()
    {
        if (_categoryCombo is null)
        {
            return;
        }

        var present = _catalog.Select(app => app.CategoryKey).Distinct().ToHashSet();
        var keys = new List<string> { HomebrewCategories.All };
        keys.AddRange(HomebrewCategories.Order.Where(present.Contains));
        if (present.Contains("other") && !keys.Contains("other"))
        {
            keys.Add("other");
        }

        var previous = _suppressFilter;
        _suppressFilter = true;
        _categoryCombo.Items.Clear();
        foreach (var key in keys)
        {
            _categoryCombo.Items.Add(L.T("apps.cat." + key));
        }

        var index = keys.IndexOf(_category);
        if (index < 0)
        {
            _category = HomebrewCategories.All;
            index = 0;
        }

        _categoryCombo.SelectedIndex = index;
        _suppressFilter = previous;
    }

    private void UpdateCount()
    {
        if (_countLabel is not null && !_countLabel.IsDisposed)
        {
            _countLabel.Text = L.F("apps.count", Filtered().Count);
        }
    }

    private string ProgressText()
    {
        return _progress.Phase switch
        {
            HomebrewPhase.Resolving => L.T("apps.progress.resolving"),
            HomebrewPhase.Downloading => L.F("apps.progress.download", _progress.Percent),
            HomebrewPhase.Verifying => L.T("apps.progress.verifying"),
            HomebrewPhase.Extracting => L.T("apps.progress.extracting"),
            HomebrewPhase.Uploading => L.F("apps.progress.upload", _progress.Percent),
            HomebrewPhase.Done => L.T("apps.progress.done"),
            _ => L.T("apps.progress.idle"),
        };
    }

    private void SetStatus(Msg message, Color color)
    {
        _statusMessage = message;
        _statusColor = color;
        if (_statusLabel is not null && !_statusLabel.IsDisposed)
        {
            _statusLabel.Text = L.Format(message);
            _statusLabel.ForeColor = color;
            _statusLabel.Height = Math.Max(Theme.S(20), StackLayout.Measure(_statusLabel.Text, _statusLabel.Width, _statusLabel.Font));
        }
    }

    private void SyncControls()
    {
        var hasTarget = ConsoleSession.HasAddress;

        if (_testButton is not null)
        {
            _testButton.Enabled = hasTarget && !_testing && !_busy;
            _testButton.Text = L.T(_testing ? "apps.ftp.testing" : "apps.ftp.test");
        }


        if (_refreshButton is not null)
        {
            _refreshButton.Enabled = !_busy;
        }

        if (_pickButton is not null)
        {
            _pickButton.Enabled = hasTarget && !_busy;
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
            _progressBar.Value = Math.Clamp(_progress.Percent, 0, 100);
        }

        if (_progressLabel is not null)
        {
            _progressLabel.Text = ProgressText();
        }

        SyncCards();
    }

    // 入力途中（"13" など）は無効なので、その間は直前の有効値を保持する
    private void OnPortChanged(object? sender, EventArgs e) => HomebrewSession.TrySetPort(_portBox?.Text, out _);

    private void OnCategoryChanged(object? sender, EventArgs e)
    {
        if (_suppressFilter || _categoryCombo is null)
        {
            return;
        }

        var text = _categoryCombo.SelectedItem?.ToString() ?? string.Empty;
        var key = new[] { HomebrewCategories.All }
            .Concat(HomebrewCategories.Order)
            .FirstOrDefault(candidate => L.T("apps.cat." + candidate) == text);

        _category = key ?? HomebrewCategories.All;
        RebuildDeferred(refocusSearch: false);
    }

    private void OnSearchChanged(object? sender, EventArgs e)
    {
        if (_suppressFilter || _searchBox is null)
        {
            return;
        }

        _search = _searchBox.Text;
        RebuildDeferred(refocusSearch: true);
    }

    /// <summary>絞り込みの変更は入力中にイベントが飛ぶので、1 回だけ遅らせて組み直す。</summary>
    private void RebuildDeferred(bool refocusSearch)
    {
        if (_refocusSearch || IsDisposed)
        {
            return;
        }

        _refocusSearch = true;
        BeginInvoke(new Action(() =>
        {
            _refocusSearch = false;
            if (IsDisposed)
            {
                return;
            }

            ApplyLanguage();
            if (refocusSearch && _searchBox is not null && !_searchBox.IsDisposed)
            {
                _searchBox.Focus();
                _searchBox.SelectionStart = _searchBox.TextLength;
            }
        }));
    }

    private async void OnTestClicked(object? sender, EventArgs e)
    {
        if (_testing || _busy)
        {
            return;
        }

        var endpoint = BuildEndpoint(out var error);
        if (endpoint is null)
        {
            _testMessage = error;
            _testColor = Theme.Danger;
            Post(ApplyLanguage);
            return;
        }

        _testing = true;
        _testMessage = Msg.Of("apps.ftp.testing");
        _testColor = Theme.Muted;
        SyncControls();
        if (_testLabel is not null)
        {
            _testLabel.Text = L.Format(_testMessage.Value);
            _testLabel.ForeColor = _testColor;
        }

        try
        {
            var result = await HomebrewInstaller.TestAsync(endpoint, CancellationToken.None);
            _testMessage = result.Message;
            _testColor = result.Ok ? Theme.Accent : Theme.Danger;

            if (result.Ok && result.Directory is not null)
            {
                HomebrewSession.MarkListed(result.Directory, result.Names);
                _remoteNames = result.Names;
                AppendLog(L.Format(result.Message));
            }
            else
            {
                HomebrewSession.ClearListing();
                _remoteNames = null;
                AppendLog(L.F("apps.log.listFailed", L.Format(result.Message)));
            }
        }
        catch (Exception ex)
        {
            _testMessage = Msg.Of("apps.error.io", ex.Message);
            _testColor = Theme.Danger;
        }
        finally
        {
            _testing = false;
            Post(ApplyLanguage);
        }
    }

    private void OnRefreshClicked(object? sender, EventArgs e) => _ = RefreshListAsync();

    /// <summary>一覧の更新（PC のインターネット取得のみ。Switch の IP は使わない）。</summary>
    private async Task RefreshListAsync()
    {
        if (_busy || _refreshing)
        {
            return;
        }

        _refreshing = true;
        if (_refreshButton is not null && !_refreshButton.IsDisposed)
        {
            _refreshButton.Enabled = false;
            _refreshButton.Text = L.T("apps.list.refreshing");
        }

        try
        {
            var markdown = await HomebrewResources.FetchListAsync(CancellationToken.None);
            if (markdown is null)
            {
                _testMessage = Msg.Of("apps.list.failed", "HTTP");
                _testColor = Theme.Danger;
                AppendLog(L.Format(_testMessage.Value));
                return;
            }

            var listed = HomebrewListParser.Parse(markdown);
            var merged = HomebrewCatalogMerger.Merge(_bundled, listed);
            _catalog = merged.Apps;
            _testMessage = Msg.Of("apps.list.updated", _catalog.Count, merged.Added);
            _testColor = Theme.Accent;
            AppendLog(L.Format(_testMessage.Value));
        }
        catch (Exception ex)
        {
            _testMessage = Msg.Of("apps.list.failed", ex.GetType().Name);
            _testColor = Theme.Danger;
            AppendLog(L.Format(_testMessage.Value));
        }
        finally
        {
            _refreshing = false;
            Post(ApplyLanguage);
        }
    }

    private async void OnPickClicked(object? sender, EventArgs e)
    {
        if (_busy)
        {
            return;
        }

        var endpoint = BuildEndpoint(out var error);
        if (endpoint is null)
        {
            _testMessage = error;
            _testColor = Theme.Danger;
            ApplyLanguage();
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = L.T("apps.pick.title"),
            Filter = L.T("apps.pick.filter"),
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _busy = true;
        _activeAppId = null;
        _logLines.Clear();
        _logBox?.Clear();
        _progress = new HomebrewProgress(HomebrewPhase.Uploading, 0);
        SyncControls();
        RaiseStateChanged();

        try
        {
            AppendLog(L.Format(Msg.Of("apps.log.start", Path.GetFileName(dialog.FileName))));
            var outcome = await HomebrewInstaller.InstallLocalAsync(
                dialog.FileName,
                endpoint,
                line => Post(() => AppendLog(line)),
                value => Post(() => { _progress = value; SyncControls(); }),
                CancellationToken.None);

            if (outcome.Ok && outcome.FileName is not null)
            {
                SetStatus(Msg.Of("apps.pick.done", outcome.FileName), Theme.Accent);
                AppendLog(L.Format(_statusMessage!.Value));
            }
            else
            {
                SetStatus(outcome.Error ?? Msg.Of("apps.error.io", "-"), Theme.Danger);
                AppendLog(L.Format(_statusMessage!.Value));
            }
        }
        catch (Exception ex)
        {
            SetStatus(Msg.Of("apps.error.io", ex.Message), Theme.Danger);
            AppendLog(ex.Message);
        }
        finally
        {
            _busy = false;
            _activeAppId = null;
            SyncControls();
            RaiseStateChanged();
        }
    }

    private async void OnInstallClicked(HomebrewApp app)
    {
        if (_busy)
        {
            SetStatus(Msg.Of("apps.error.busy"), Theme.Danger);
            return;
        }

        var endpoint = BuildEndpoint(out var error);
        if (endpoint is null)
        {
            SetStatus(error, Theme.Danger);
            return;
        }

        _busy = true;
        _activeAppId = app.Id;
        _cardErrors.Remove(app.Id);
        _logLines.Clear();
        _logBox?.Clear();
        _progress = new HomebrewProgress(HomebrewPhase.Resolving, 0);
        AppendLog(L.Format(Msg.Of("apps.log.start", app.Name)));
        SyncControls();
        RaiseStateChanged();

        try
        {
            var outcome = await HomebrewInstaller.InstallAsync(
                app,
                endpoint,
                _downloader,
                line => Post(() => AppendLog(line)),
                value => Post(() =>
                {
                    _progress = value;
                    SyncControls();
                }),
                CancellationToken.None);

            if (outcome.Ok && outcome.FileName is not null && outcome.RemotePath is not null)
            {
                _cardErrors.Remove(app.Id);
                _remoteNames = HomebrewSession.RemoteNames;
                SetStatus(Msg.Of("apps.state.done"), Theme.Accent);
                AppendLog(L.F("apps.log.done", outcome.FileName, outcome.RemotePath));
            }
            else
            {
                var reason = outcome.Error ?? Msg.Of("apps.error.io", "-");
                _cardErrors[app.Id] = reason;
                SetStatus(reason, Theme.Danger);
                AppendLog(L.Format(reason));
            }
        }
        catch (Exception ex)
        {
            _cardErrors[app.Id] = Msg.Of("apps.error.io", ex.Message);
            SetStatus(Msg.Of("apps.error.io", ex.Message), Theme.Danger);
            AppendLog(ex.Message);
        }
        finally
        {
            _busy = false;
            _activeAppId = null;
            SyncControls();
            RaiseStateChanged();
        }
    }

    private FtpEndpoint? BuildEndpoint(out Msg error)
    {
        error = Msg.Of("apps.error.noTarget");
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

    /// <summary>通信・ダウンロードは別スレッドから戻るので、UI 更新は UI スレッドに寄せる。</summary>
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
}
