using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core.Downloads;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// S1: 注意事項・同意とコース選択。
/// 実行モード（通常セットアップ / Express再配置のみ）やオプション（ESP32書込済み・exFAT有効化・配置経路）
/// を入口でまとめて選び、以降のウィザード手順を必要なステップだけに最適化する。
/// </summary>
internal sealed class DisclaimerPage : WizardPage
{
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();

    private bool _accepted;
    private WizardMode _mode = WizardMode.FullSetup;
    private bool _skipEsp32Flash;
    private bool _includeExFat = true;
    private PlacementRoute _route = PlacementSession.Route;
    private IReadOnlyList<AutoloaderRelease> _autoloaderReleases = VersionSets.KnownAutoloader;
    private IReadOnlyList<KaihenRelease> _kaihenReleases = VersionSets.KnownKaihen;
    private bool _catalogRequested;
    private bool _updatingBoxes;
    private ComboBox? _autoloaderBox;
    private ComboBox? _kaihenBox;
    private bool _showAbout;
    private bool _showNotice = true;
    private bool _showAdvanced;

    private CheckBox _agree = null!;
    private RadioButton _fullRadio = null!;
    private RadioButton _expressOnlyRadio = null!;
    private int _agreeY;

    /// <summary>導入済みで Express 再配置だけ行うコースか。</summary>
    public bool ExpressOnly => _accepted && _mode == WizardMode.ExpressOnly;

    /// <summary>現在選択中のコース設定。</summary>
    public WizardCourseConfig CourseConfig => new(
        _accepted ? _mode : WizardMode.FullSetup,
        _skipEsp32Flash,
        _includeExFat,
        _route);

    public override string ChipKey => "chip.notice";

    public override WizardStepId StepId => WizardStepId.Disclaimer;

    public override string TitleKey => "s1.title";

    public override string DescriptionKey => "s1.desc";

    public override bool CanAdvance => _accepted;

    protected override bool HasAdvanceRequirement => true;

    protected override string? GetAdvanceRequirementText() => _accepted ? null : L.T("req.s1");

    protected override int? GetAdvanceTargetY() => _agreeY;

    protected override int BottomPadding => 6;

    protected override bool FitCardToContent => false;

    public override void OnEnter()
    {
        // 外部（設定復元や後続ページ）の配置経路・exFAT選択と同期する。
        _route = PlacementSession.Route;
        SyncCourseToSession(raiseEvent: false);
        RequestCatalog();
    }

    protected override void BuildUi(StackLayout stack)
    {
        // 最重要の警告と同意チェックを上部に配置し、スクロールなしで全体を見渡せるよう余白を調整する。
        // 同意したら注意書きは自動で畳まれ、下のバージョン選択が見えるようになる
        // （トグルでいつでも読み直せる）。
        stack.AddSection(L.T("s1.heading"), 4);
        if (_showNotice)
        {
            stack.AddNotice(L.T("s1.notice"), 6);
        }

        stack.AddToggleLink(
            L.T(_showNotice ? "s1.notice.toggle.hide" : "s1.notice.toggle.show"),
            () =>
            {
                _showNotice = !_showNotice;
                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: 4,
            indent: 2);

        _agreeY = stack.Y;
        stack.AddRequiredCheck(
            L.T("s1.agree"),
            isChecked: _accepted,
            enabled: true,
            onChanged: isChecked => OnAgreeChanged(isChecked),
            out _agree,
            gapAfter: 4);

        // ツールの詳細説明は折りたたみ（初回画面の圧迫感を減らす）。
        stack.AddToggleLink(
            L.T(_showAbout ? "s1.about.toggle.hide" : "s1.about.toggle.show"),
            () =>
            {
                _showAbout = !_showAbout;
                BeginInvoke(new Action(ApplyLanguage));
            },
            gapAfter: _showAbout ? 4 : 6);

        if (_showAbout)
        {
            stack.AddSmall(L.T("s1.note1"), 6, indent: 14);
            stack.AddSmall(L.T("s1.note2"), 8, indent: 14);
        }

        stack.AddSeparator(6);

        // バージョン選択は同意の直後・コース選択より前に置く
        // （ページ下部だと見逃されやすいため）。
        stack.AddSection(L.T("course.set.heading"), 4);
        stack.AddSmall(L.T("course.set.note"), 4);
        AddVersionPickers(stack);

        stack.AddSeparator(6);

        // コース選択（同意チェック後に有効化）
        stack.AddSection(L.T("course.heading"), 4);

        _fullRadio = Theme.RadioButton(L.T("course.full"));
        _fullRadio.Font = Theme.Bold(10f);
        _fullRadio.Checked = _mode == WizardMode.FullSetup;
        _fullRadio.Enabled = _accepted;
        _fullRadio.CheckedChanged += (_, _) =>
        {
            if (!_fullRadio.Checked || _mode == WizardMode.FullSetup)
            {
                return;
            }

            _mode = WizardMode.FullSetup;
            SyncCourseToSession(raiseEvent: true);
            BeginInvoke(new Action(ApplyLanguage));
        };
        stack.Add(_fullRadio, 22, 1);
        stack.AddSmall(L.T("course.full.desc"), 4, indent: 22);

        if (_mode == WizardMode.FullSetup)
        {
            var skipFlash = Theme.CheckBox(L.T("course.skipFlash"));
            skipFlash.Checked = _skipEsp32Flash;
            skipFlash.Enabled = _accepted;
            skipFlash.CheckedChanged += (_, _) =>
            {
                _skipEsp32Flash = skipFlash.Checked;
                SyncCourseToSession(raiseEvent: true);
                BeginInvoke(new Action(ApplyLanguage));
            };
            stack.AddAt(skipFlash, new Rectangle(24, stack.Y, stack.Width - 24, 22), 2);

            var includeExFat = Theme.CheckBox(L.T("course.includeExFat"));
            includeExFat.Checked = _includeExFat;
            includeExFat.Enabled = _accepted;
            includeExFat.CheckedChanged += (_, _) =>
            {
                _includeExFat = includeExFat.Checked;
                SyncCourseToSession(raiseEvent: true);
                BeginInvoke(new Action(ApplyLanguage));
            };
            stack.AddAt(includeExFat, new Rectangle(24, stack.Y, stack.Width - 24, 22), 2);

            var routeName = L.T(_route == PlacementRoute.SdCard
                ? "course.route.short.sd"
                : "course.route.short.ftp");
            stack.AddToggleLink(
                L.F(_showAdvanced ? "course.advanced.hide" : "course.advanced.show", routeName),
                () =>
                {
                    _showAdvanced = !_showAdvanced;
                    BeginInvoke(new Action(ApplyLanguage));
                },
                gapAfter: _showAdvanced ? 4 : 4,
                indent: 24);

            if (_showAdvanced)
            {
                AddRouteOptions(stack);
            }
        }

        _expressOnlyRadio = Theme.RadioButton(L.T("s1.expressOnly"));
        _expressOnlyRadio.Font = Theme.Bold(10f);
        _expressOnlyRadio.Checked = _mode == WizardMode.ExpressOnly;
        _expressOnlyRadio.Enabled = _accepted;
        _expressOnlyRadio.CheckedChanged += (_, _) =>
        {
            if (!_expressOnlyRadio.Checked || _mode == WizardMode.ExpressOnly)
            {
                return;
            }

            _mode = WizardMode.ExpressOnly;
            SyncCourseToSession(raiseEvent: true);
            BeginInvoke(new Action(ApplyLanguage));
        };
        stack.Add(_expressOnlyRadio, 22, 1);
        stack.AddSmall(L.T("course.expressOnly.desc"), 6, indent: 22);

        stack.AddSeparator(6);

        // 選択中コースのステップ数を明示
        var stepCount = WizardFlowPlanner.Plan(CourseConfig).Count;
        var summary = Theme.Label(
            L.F("course.stepsSummary", stepCount),
            9f,
            FontStyle.Bold,
            Theme.Accent);
        stack.Add(summary, Math.Max(18, StackLayout.Measure(summary.Text, stack.Width, summary.Font)), 0);

        // 作者クレジット（クリックで GitHub リポジトリを開く）
        stack.AddSeparator(8);
        stack.AddToggleLink(
            L.T("s1.credit"),
            () =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        "https://github.com/kazumogux/civsetupwizard-esp32")
                    {
                        UseShellExecute = true,
                    });
                }
                catch (Exception)
                {
                    // ブラウザが開けない環境では何もしない。
                }
            },
            gapAfter: 2,
            indent: 2);
    }

    private void AddRouteOptions(StackLayout stack)
    {
        // SD / FTP の 2 つのラジオを同一の Panel に入れて排他制御を機能させつつ、
        // 外側のコースラジオボタンとはグループを分離する。
        var groupWidth = stack.Width - 40;
        var group = new Panel
        {
            BackColor = Color.Transparent,
        };
        var y = 0;

        void AddOption(PlacementRoute route, string titleKey, string descKey)
        {
            var radio = Theme.RadioButton(L.T(titleKey));
            radio.Font = Theme.Bold(9.2f);
            radio.Checked = _route == route;
            radio.Enabled = _accepted;
            radio.Location = new Point(0, y);
            radio.CheckedChanged += (_, _) =>
            {
                if (!radio.Checked || _route == route)
                {
                    return;
                }

                _route = route;
                _settings.TrySavePlacementRoute(route, out _);
                SyncCourseToSession(raiseEvent: true);
                BeginInvoke(new Action(ApplyLanguage));
            };
            group.Controls.Add(radio);

            var desc = Theme.Label(L.T(descKey), 8.4f, FontStyle.Regular, Theme.Muted);
            var descHeight = StackLayout.Measure(desc.Text, groupWidth - 20, desc.Font);
            desc.Bounds = new Rectangle(20, y + 22, groupWidth - 20, descHeight);
            group.Controls.Add(desc);
            y += 22 + descHeight + 6;
        }

        AddOption(PlacementRoute.SdCard, "route.sd", "route.sd.desc");
        AddOption(PlacementRoute.Ftp, "route.ftp", "route.ftp.desc");

        stack.AddAt(group, new Rectangle(40, stack.Y, groupWidth, y), 6);
    }

    private void AddVersionPickers(StackLayout stack)
    {
        // Civ-Autoloader と kaiHEN をそれぞれプルダウンで選ぶ。
        // 一覧は GitHub のリリース（新しい順）。取得前・取得失敗時は
        // 内蔵の既知バージョンだけが並ぶ。
        var groupWidth = stack.Width - 24;
        var group = new Panel
        {
            BackColor = Color.Transparent,
        };
        var y = 0;

        void AddPicker(string label, bool autoloader)
        {
            var caption = Theme.Label(label, 9.2f, FontStyle.Bold, Theme.Ink);
            caption.Bounds = new Rectangle(0, y, groupWidth, 20);
            group.Controls.Add(caption);
            y += 22;

            var combo = Theme.Combo();
            combo.Bounds = new Rectangle(0, y, Math.Min(320, groupWidth), combo.Height);
            combo.Enabled = _accepted;
            combo.SelectedIndexChanged += (_, _) =>
            {
                if (!_updatingBoxes)
                {
                    ApplyVersionSelection();
                }
            };
            group.Controls.Add(combo);
            if (autoloader)
            {
                _autoloaderBox = combo;
            }
            else
            {
                _kaihenBox = combo;
            }

            y += combo.Height + 8;
        }

        AddPicker(L.T("course.set.autoloader"), autoloader: true);
        AddPicker(L.T("course.set.kaihen"), autoloader: false);

        stack.AddAt(group, new Rectangle(24, stack.Y, groupWidth, y), 6);
        PopulateVersionBoxes();
    }

    /// <summary>プルダウンの中身と選択を、現在の選択に合わせて入れ直す。</summary>
    private void PopulateVersionBoxes()
    {
        if (_autoloaderBox is null || _kaihenBox is null)
        {
            return;
        }

        _updatingBoxes = true;
        try
        {
            var selection = PlacementSession.CurrentSelection;
            _autoloaderBox.Items.Clear();
            foreach (var release in _autoloaderReleases)
            {
                _autoloaderBox.Items.Add(release.Version);
            }

            _kaihenBox.Items.Clear();
            foreach (var release in _kaihenReleases)
            {
                _kaihenBox.Items.Add(release.Version);
            }

            _autoloaderBox.SelectedItem = selection.Esp32Package.Version;
            _kaihenBox.SelectedItem = selection.Kaihen.Version;
        }
        finally
        {
            _updatingBoxes = false;
        }
    }

    /// <summary>プルダウンの選択をセッションと設定へ反映する。</summary>
    private void ApplyVersionSelection()
    {
        if (_autoloaderBox?.SelectedItem is not string autoloaderVersion
            || _kaihenBox?.SelectedItem is not string kaihenVersion)
        {
            return;
        }

        var autoloader = _autoloaderReleases.FirstOrDefault(r => r.Version == autoloaderVersion);
        var kaihen = _kaihenReleases.FirstOrDefault(r => r.Version == kaihenVersion);
        if (autoloader is null || kaihen is null)
        {
            return;
        }

        var current = PlacementSession.CurrentSelection;
        if (current.Esp32Package.Version == autoloaderVersion
            && current.Kaihen.Version == kaihenVersion)
        {
            return;
        }

        PlacementSession.SetSelection(
            new VersionSelection(autoloader.Esp32Package, autoloader.AutoloaderS2, kaihen.Asset));
        _settings.TrySaveVersionTags(autoloaderVersion, kaihenVersion, out _);
        RaiseStateChanged();
    }

    /// <summary>
    /// GitHub からリリース一覧を取りに行き、届いたらプルダウンを
    /// 差し替える（選択はバージョン文字列で引き継ぐ）。保存済みの
    /// バージョン指定が一覧にあれば、ここで解決して反映する。
    /// </summary>
    private void RequestCatalog()
    {
        if (_catalogRequested)
        {
            return;
        }

        _catalogRequested = true;
        GitHubReleaseCatalog.GetAsync().ContinueWith(task =>
        {
            if (IsDisposed || task.Result is not { } catalog)
            {
                return;
            }

            _autoloaderReleases = catalog.Autoloader;
            _kaihenReleases = catalog.Kaihen;
            PlacementSession.Layouts = catalog.Layouts;

            // 解決の優先順位: 利用者が選んで保存したタグ → 定義ファイルの
            // 既定（"default" 節）→ 現在の選択（内蔵の既定）。
            // 定義ファイルの既定は設定へ保存しない（ファイル側の変更に追従する）。
            var tags = PlacementSession.SavedVersionTags;
            var selection = PlacementSession.CurrentSelection;
            var autoloader = _autoloaderReleases.FirstOrDefault(r => r.Version == tags.Autoloader)
                ?? _autoloaderReleases.FirstOrDefault(r => r.Version == catalog.RemoteDefaultTags.Autoloader)
                ?? _autoloaderReleases.FirstOrDefault(r => r.Version == selection.Esp32Package.Version);
            var kaihen = _kaihenReleases.FirstOrDefault(r => r.Version == tags.Kaihen)
                ?? _kaihenReleases.FirstOrDefault(r => r.Version == catalog.RemoteDefaultTags.Kaihen)
                ?? _kaihenReleases.FirstOrDefault(r => r.Version == selection.Kaihen.Version);
            if (autoloader is not null && kaihen is not null)
            {
                PlacementSession.SetSelection(new VersionSelection(
                    autoloader.Esp32Package, autoloader.AutoloaderS2, kaihen.Asset));
            }

            PopulateVersionBoxes();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void OnAgreeChanged(bool isChecked)
    {
        _accepted = isChecked;
        if (_accepted)
        {
            // 同意済みなら注意書きを畳んで、下の選択肢を見せる。
            _showNotice = false;
        }

        if (!_accepted)
        {
            _mode = WizardMode.FullSetup;
        }

        SyncCourseToSession(raiseEvent: true);
        BeginInvoke(new Action(ApplyLanguage));
    }

    private void SyncCourseToSession(bool raiseEvent)
    {
        PlacementSession.SetCourse(CourseConfig);
        if (raiseEvent)
        {
            RaiseCourseChanged();
            RaiseStateChanged();
        }
    }
}
