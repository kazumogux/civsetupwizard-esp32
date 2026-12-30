using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Downloads;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;
using CivSetupWizard.UI.Pages;

namespace CivSetupWizard.UI;

/// <summary>
/// 上部バー（ブランド + 表示倍率 + 言語プルダウン）→ 動的ステップチップ → 中央寄せカード → フッタ、の構成。
/// 選択されたコースに応じて必要なステップだけを動的に並べ、空の通過画面を排除する。
/// </summary>
public sealed class MainForm : Form
{
    private static readonly AppLanguage[] Languages =
    {
        AppLanguage.Japanese,
        AppLanguage.English,
        AppLanguage.Spanish,
        AppLanguage.Chinese,
        AppLanguage.Portuguese,
        AppLanguage.Korean,
    };

    private readonly StepChips _chips = new();
    private readonly Panel _content = new BufferedPanel();
    private readonly Label _brand = Theme.Label(string.Empty, 15f, FontStyle.Bold, Theme.Ink);
    private readonly Label _subtitle = Theme.Label(string.Empty, 8.4f, FontStyle.Regular, Theme.Muted);
    private readonly Label _hint = Theme.Label(string.Empty, 8.8f, FontStyle.Regular, Theme.Muted);
    private readonly Button _back = Theme.SecondaryButton(string.Empty);
    private readonly Button _next = Theme.PrimaryButton(string.Empty);
    private readonly Label _scaleLabel = Theme.Label(string.Empty, 9.2f, FontStyle.Regular, Theme.Muted);
    private readonly ComboBox _scaleCombo = Theme.Combo();
    private readonly Label _langLabel = Theme.Label(string.Empty, 9.2f, FontStyle.Regular, Theme.Muted);
    private readonly ComboBox _langCombo = Theme.Combo();
    private bool _syncingScaleCombo;
    private bool _syncingLangCombo;

    private double _logicalWidth;
    private double _logicalHeight;
    private bool _applyingScaleSize;
    private bool _restoreResizePending;
    private bool _fullScreen;
    private FormWindowState _stateBeforeFullScreen;
    private Rectangle _boundsBeforeFullScreen;

    private readonly Dictionary<WizardStepId, WizardPage> _allPages = new();
    private List<WizardPage> _activePages = new();
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private int _index = -1;
    private int _maxReachedIndex;

    public MainForm()
    {
        Theme.ScalePercent = _settings.LoadUiScalePercent();
        L.SetLanguage(LanguageDetector.ResolveForApp(_settings.LoadLanguage()));

        try
        {
            using var iconStream = typeof(MainForm).Assembly
                .GetManifestResourceStream("CivSetupWizard.app.ico");
            if (iconStream is not null)
            {
                Icon = new Icon(iconStream);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            // アイコンが読めなくても起動は止めない。
        }

        var savedRoute = _settings.LoadPlacementRoute() ?? PlacementRoutes.Default;
        PlacementSession.SetCourse(WizardCourseConfig.Default(savedRoute));

        var savedTags = _settings.LoadVersionTags();
        PlacementSession.SavedVersionTags = savedTags;
        var knownAutoloader = VersionSets.KnownAutoloader
            .FirstOrDefault(r => r.Version == savedTags.Autoloader);
        var knownKaihen = VersionSets.KnownKaihen
            .FirstOrDefault(r => r.Version == savedTags.Kaihen);
        if (knownAutoloader is not null || knownKaihen is not null)
        {
            var current = PlacementSession.CurrentSelection;
            PlacementSession.SetSelection(new VersionSelection(
                knownAutoloader?.Esp32Package ?? current.Esp32Package,
                knownAutoloader?.AutoloaderS2 ?? current.AutoloaderS2,
                knownKaihen?.Asset ?? current.Kaihen));
        }

        var record = _settings.LoadPlacementRecord();
        if (record.InstallerPlaced || record.Companions.Count > 0 || record.Files.Count > 0)
        {
            PlacementSession.MarkPlaced(record.Files, record.InstallerPlaced, record.Companions);
        }

        Text = $"{L.T("app.title")} {AppVersion.Display}";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimumSize = new Size(Theme.S(760), Theme.S(540));
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;

        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, UiLayout.WindowWidth, UiLayout.WindowHeight);
        ClientSize = new Size(
            Math.Min(UiLayout.WindowWidth, Math.Max(MinimumSize.Width, workingArea.Width - 16)),
            Math.Min(UiLayout.WindowHeight, Math.Max(MinimumSize.Height, workingArea.Height - 16)));
        (_logicalWidth, _logicalHeight) = UiScale.ToLogical(
            UiLayout.WindowWidth + (Width - ClientSize.Width),
            UiLayout.WindowHeight + (Height - ClientSize.Height),
            Theme.ScalePercent);
        BackColor = Theme.Background;
        Font = Theme.Body();
        DoubleBuffered = true;

        BuildPages();
        BuildChrome();
        RebuildActivePages(keepCurrentPage: false);
        ShowPage(0);
    }

    private WizardPage? CurrentPage => _index >= 0 && _index < _activePages.Count ? _activePages[_index] : null;

    private void BuildChrome()
    {
        RefreshChromeFonts();
        _brand.Text = $"{L.T("app.brand")}  {AppVersion.Display}";
        _subtitle.Text = L.T("app.subtitle");
        _back.Text = L.T("nav.back");
        _next.Text = L.T("nav.next");

        // 表示倍率プルダウン（ヘッダ右上へ移動）
        _scaleCombo.BackColor = Theme.Card;
        _scaleCombo.ForeColor = Theme.Ink;
        _scaleCombo.FlatStyle = FlatStyle.Flat;
        _scaleCombo.Cursor = Cursors.Hand;
        foreach (var percent in UiScale.AllowedPercents)
        {
            _scaleCombo.Items.Add($"{percent}%");
        }

        SyncScaleCombo();
        _scaleCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingScaleCombo || _scaleCombo.SelectedIndex < 0)
            {
                return;
            }

            ApplyScale(UiScale.AllowedPercents[_scaleCombo.SelectedIndex], resizeWindow: true);
        };

        // 言語プルダウン（幅 504px の6連ボタンから省スペースなプルダウンへ）
        _langCombo.BackColor = Theme.Card;
        _langCombo.ForeColor = Theme.Ink;
        _langCombo.FlatStyle = FlatStyle.Flat;
        _langCombo.Cursor = Cursors.Hand;
        foreach (var language in Languages)
        {
            _langCombo.Items.Add(language.DisplayName());
        }

        SyncLangCombo();
        _langCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingLangCombo || _langCombo.SelectedIndex < 0)
            {
                return;
            }

            SwitchLanguage(Languages[_langCombo.SelectedIndex]);
        };

        _chips.StepClicked += (_, targetIndex) =>
        {
            if (CurrentPage is { IsBusy: true })
            {
                return;
            }

            if (targetIndex >= 0 && targetIndex < _activePages.Count && targetIndex <= _maxReachedIndex)
            {
                ShowPage(targetIndex);
            }
        };

        _back.Click += (_, _) => GoBack();
        _next.Click += (_, _) => GoNext();

        Controls.Add(_chips);
        Controls.Add(_content);
        Controls.Add(_brand);
        Controls.Add(_subtitle);
        Controls.Add(_scaleLabel);
        Controls.Add(_scaleCombo);
        Controls.Add(_langLabel);
        Controls.Add(_langCombo);
        Controls.Add(_hint);
        Controls.Add(_back);
        Controls.Add(_next);

        _hint.BringToFront();
        _back.BringToFront();
        _next.BringToFront();
        _scaleLabel.BringToFront();
        _scaleCombo.BringToFront();
        _langLabel.BringToFront();
        _langCombo.BringToFront();
    }

    private void BuildPages()
    {
        var downloader = new HttpDownloader();
        WizardPage[] all =
        {
            new DisclaimerPage(),
            new PreparationPage(),
            new FirmwarePage(),
            new ConsoleSettingsPage(),
            new SdPreparationPage(downloader),
            new ExFatFilesPage(),
            new AutoloaderPage(),
            new AppsPage(downloader),
            new ExFatPage(),
            new ExpressPage(downloader),
            new FinishPage(),
        };

        foreach (var page in all)
        {
            _allPages[page.StepId] = page;
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            page.StateChanged += (sender, _) =>
            {
                if (sender == CurrentPage)
                {
                    UpdateChrome();
                }
            };

            page.CourseChanged += (_, _) =>
            {
                RebuildActivePages(keepCurrentPage: true);
                UpdateChrome();
            };

            page.NavigationRequested += (_, pageType) =>
            {
                var target = _activePages.FindIndex(candidate => pageType.IsInstanceOfType(candidate));
                if (target >= 0 && target != _index)
                {
                    ShowPage(target);
                }
            };

            page.Initialize();
            _content.Controls.Add(page);
        }
    }

    /// <summary>
    /// 選択中のコースに応じて有効ページ一覧とステップチップを組み直す。
    /// </summary>
    private void RebuildActivePages(bool keepCurrentPage)
    {
        var current = keepCurrentPage ? CurrentPage : null;
        var plan = WizardFlowPlanner.Plan(PlacementSession.Course);
        _activePages = plan.Select(id => _allPages[id]).ToList();

        if (current is not null)
        {
            var newIndex = _activePages.IndexOf(current);
            if (newIndex >= 0)
            {
                _index = newIndex;
                // Step 1 でコースを変えた場合は到達履歴をリセットして矛盾を防ぐ。
                if (current.StepId == WizardStepId.Disclaimer)
                {
                    _maxReachedIndex = 0;
                }
                else
                {
                    _maxReachedIndex = Math.Min(_maxReachedIndex, _activePages.Count - 1);
                    _maxReachedIndex = Math.Max(_maxReachedIndex, _index);
                }
            }
            else
            {
                _index = Math.Clamp(_index, 0, _activePages.Count - 1);
                _maxReachedIndex = Math.Min(_maxReachedIndex, _activePages.Count - 1);
            }
        }
        else
        {
            _maxReachedIndex = 0;
        }

        _chips.SetLabels(_activePages.Select(page => L.T(page.ChipKey)));
    }

    private void SwitchLanguage(AppLanguage language)
    {
        if (language == L.Current)
        {
            return;
        }

        L.SetLanguage(language);
        _settings.TrySaveLanguage(language, out _);

        Text = $"{L.T("app.title")} {AppVersion.Display}";
        _brand.Text = $"{L.T("app.brand")}  {AppVersion.Display}";
        _subtitle.Text = L.T("app.subtitle");
        _back.Text = L.T("nav.back");

        foreach (var page in _allPages.Values)
        {
            page.ApplyLanguage();
        }

        _chips.SetLabels(_activePages.Select(page => L.T(page.ChipKey)));
        SyncLangCombo();
        UpdateChrome();
    }

    private void ApplyScale(int percent, bool resizeWindow)
    {
        var normalized = UiScale.Normalize(percent);
        if (normalized == Theme.ScalePercent && resizeWindow)
        {
            return;
        }

        Theme.ScalePercent = normalized;
        _settings.TrySaveUiScalePercent(normalized, out _);

        if (resizeWindow)
        {
            _applyingScaleSize = true;
            try
            {
                MinimumSize = new Size(Theme.S(760), Theme.S(540));
                var workingArea = Screen.FromControl(this).WorkingArea;
                var (actualWidth, actualHeight) = UiScale.ToActual(
                    _logicalWidth, _logicalHeight, normalized,
                    MinimumSize.Width, MinimumSize.Height,
                    workingArea.Width, workingArea.Height);
                var newSize = new Size(actualWidth, actualHeight);
                if (_fullScreen)
                {
                    if (_stateBeforeFullScreen == FormWindowState.Maximized)
                    {
                        SetRestoreBounds(newSize);
                    }
                    else
                    {
                        _boundsBeforeFullScreen = new Rectangle(
                            ClampLocation(_boundsBeforeFullScreen.Location, newSize, workingArea),
                            newSize);
                    }
                }
                else if (WindowState == FormWindowState.Maximized)
                {
                    SetRestoreBounds(newSize);
                }
                else if (WindowState == FormWindowState.Normal)
                {
                    var center = new Point(Left + Width / 2, Top + Height / 2);
                    Size = newSize;
                    Location = ClampLocation(
                        new Point(center.X - newSize.Width / 2, center.Y - newSize.Height / 2),
                        newSize, workingArea);
                }
            }
            finally
            {
                _applyingScaleSize = false;
            }
        }
        else
        {
            MinimumSize = new Size(Theme.S(760), Theme.S(540));
        }

        RefreshChromeFonts();
        foreach (var page in _allPages.Values)
        {
            page.ApplyLanguage();
        }

        _chips.Invalidate();
        UpdateChrome();
        PerformLayout();
        Invalidate(true);
    }

    private void RefreshChromeFonts()
    {
        _brand.Font = Theme.BoldScaled(15f);
        _subtitle.Font = Theme.BodyScaled(8.4f);
        _hint.Font = Theme.BodyScaled(8.8f);
        _back.Font = Theme.BodyScaled(9.8f);
        _next.Font = Theme.BoldScaled(10f);
        _scaleLabel.Font = Theme.BodyScaled(9.2f);
        _scaleCombo.Font = Theme.BodyScaled(9.2f);
        _scaleCombo.ItemHeight = Theme.S(22);
        _langLabel.Font = Theme.BodyScaled(9.2f);
        _langCombo.Font = Theme.BodyScaled(9.2f);
        _langCombo.ItemHeight = Theme.S(22);
        Font = Theme.BodyScaled();
    }

    private void ToggleFullScreen()
    {
        if (!_fullScreen)
        {
            _stateBeforeFullScreen = WindowState;
            _boundsBeforeFullScreen = Bounds;
            _fullScreen = true;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            _applyingScaleSize = true;
            try
            {
                _fullScreen = false;
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = _stateBeforeFullScreen;
                if (_stateBeforeFullScreen == FormWindowState.Normal)
                {
                    Bounds = _boundsBeforeFullScreen;
                }
            }
            finally
            {
                _applyingScaleSize = false;
                _restoreResizePending = _stateBeforeFullScreen != FormWindowState.Normal;
            }
        }

        PerformLayout();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F11:
                ToggleFullScreen();
                return true;
            case Keys.Escape when _fullScreen:
                ToggleFullScreen();
                return true;
            case Keys.Control | Keys.Oemplus:
            case Keys.Control | Keys.Add:
                ApplyScale(UiScale.StepUp(Theme.ScalePercent), resizeWindow: true);
                return true;
            case Keys.Control | Keys.OemMinus:
            case Keys.Control | Keys.Subtract:
                ApplyScale(UiScale.StepDown(Theme.ScalePercent), resizeWindow: true);
                return true;
            case Keys.Control | Keys.D0:
            case Keys.Control | Keys.NumPad0:
                ApplyScale(UiScale.DefaultPercent, resizeWindow: true);
                return true;
            default:
                return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    private void ShowPage(int index)
    {
        if (index < 0 || index >= _activePages.Count)
        {
            return;
        }

        // 切り替え途中の描画（旧ページの残像・組み替え途中の表示）を出さないよう、
        // 表示切替と OnEnter の更新が終わるまでウィンドウ描画を止める。
        using (RedrawScope.Lock(this))
        {
            CurrentPage?.OnLeave();

            _index = index;
            _maxReachedIndex = Math.Max(_maxReachedIndex, index);
            var page = _activePages[index];

            _content.SuspendLayout();
            foreach (var candidate in _allPages.Values)
            {
                candidate.Visible = ReferenceEquals(candidate, page);
            }

            _content.ResumeLayout();

            page.OnEnter();
            UpdateChrome();
        }

        _content.Refresh();
    }

    private void GoNext()
    {
        var page = CurrentPage;
        if (page is null || !page.CanAdvance)
        {
            return;
        }

        if (_index >= _activePages.Count - 1)
        {
            Close();
            return;
        }

        if (page is DisclaimerPage { ExpressOnly: true })
        {
            PlacementSession.SetExFatChoice(ExFatChoice.SkipOrAlreadyActivated);
        }

        ShowPage(_index + 1);
    }

    private void GoBack()
    {
        if (CurrentPage is { IsBusy: true })
        {
            return;
        }

        if (_index > 0)
        {
            ShowPage(_index - 1);
        }
    }

    private void UpdateChrome()
    {
        var page = CurrentPage;
        if (page is null)
        {
            return;
        }

        _scaleLabel.Text = L.T("ui.scale.label");
        _scaleCombo.AccessibleName = _scaleLabel.Text;
        SyncScaleCombo();

        _langLabel.Text = L.T("ui.lang.label");
        _langCombo.AccessibleName = _langLabel.Text;
        SyncLangCombo();

        _next.Text = L.T(page.NextKey);
        _next.Enabled = page.CanAdvance;
        _back.Enabled = _index > 0 && !page.IsBusy;
        _hint.Text = HintFor(page);
        _chips.Interactive = !page.IsBusy;
        _chips.SetCurrent(_index, _maxReachedIndex);
    }

    private void SyncScaleCombo()
    {
        var index = 0;
        for (var i = 0; i < UiScale.AllowedPercents.Count; i++)
        {
            if (UiScale.AllowedPercents[i] == Theme.ScalePercent)
            {
                index = i;
                break;
            }
        }

        if (_scaleCombo.SelectedIndex == index)
        {
            return;
        }

        _syncingScaleCombo = true;
        try
        {
            _scaleCombo.SelectedIndex = index;
        }
        finally
        {
            _syncingScaleCombo = false;
        }
    }

    private void SyncLangCombo()
    {
        var index = Array.IndexOf(Languages, L.Current);
        if (index < 0)
        {
            index = 0;
        }

        if (_langCombo.SelectedIndex == index)
        {
            return;
        }

        _syncingLangCombo = true;
        try
        {
            _langCombo.SelectedIndex = index;
        }
        finally
        {
            _syncingLangCombo = false;
        }
    }

    /// <summary>
    /// フッタの常時ヒント。動的ステップ構成に合わせて、進める場合は実際の次のステップ名を表示する。
    /// </summary>
    private string HintFor(WizardPage page)
    {
        if (_index == _activePages.Count - 1)
        {
            return L.T("s9.hint");
        }

        if (!page.CanAdvance)
        {
            if (!string.IsNullOrWhiteSpace(page.AdvanceBlockerHint))
            {
                return page.AdvanceBlockerHint!;
            }

            return page.StepId switch
            {
                WizardStepId.Disclaimer => L.T("s1.hint"),
                WizardStepId.Firmware => L.T("s3.hint.wait"),
                WizardStepId.SdPreparation => L.T("s5.hint.wait"),
                WizardStepId.ExFatFiles => L.T("exfatfiles.hint.wait"),
                WizardStepId.Autoloader => L.T("s6.hint.wait"),
                WizardStepId.ExFat => L.T(PlacementSession.IsSdRoute ? "exfat.hint.wait.sd" : "exfat.hint.wait.ftp"),
                _ => L.F("hint.step", _index + 1, _activePages.Count),
            };
        }

        var nextChip = L.T(_activePages[_index + 1].ChipKey);
        return L.F("hint.nextStep", nextChip);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        if (WindowState != FormWindowState.Normal)
        {
            _restoreResizePending = true;
            return;
        }

        if (_applyingScaleSize || _fullScreen || _logicalWidth <= 0)
        {
            return;
        }

        if (_restoreResizePending)
        {
            _restoreResizePending = false;
            return;
        }

        (_logicalWidth, _logicalHeight) =
            UiScale.ToLogical(Width, Height, Theme.ScalePercent);
    }

    private static Point ClampLocation(Point location, Size size, Rectangle workingArea) =>
        new(
            Math.Clamp(location.X,
                workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - size.Width)),
            Math.Clamp(location.Y,
                workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - size.Height)));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);

        var width = ClientSize.Width;
        var height = ClientSize.Height;

        // ヘッダ右側: [表示倍率][100% ▾]  [言語][日本語 ▾]
        var langComboWidth = Theme.S(124);
        var langLabelWidth = Theme.S(72);
        var scaleComboWidth = Theme.S(82);
        var scaleLabelWidth = Theme.S(96);
        var controlsRight = width - UiLayout.Margin;

        _langCombo.Bounds = new Rectangle(
            controlsRight - langComboWidth, Theme.S(17), langComboWidth, Theme.S(30));
        _langLabel.Bounds = new Rectangle(
            _langCombo.Left - Theme.S(4) - langLabelWidth, Theme.S(17), langLabelWidth, Theme.S(30));
        _langLabel.TextAlign = ContentAlignment.MiddleRight;

        _scaleCombo.Bounds = new Rectangle(
            _langLabel.Left - Theme.S(12) - scaleComboWidth, Theme.S(17), scaleComboWidth, Theme.S(30));
        _scaleLabel.Bounds = new Rectangle(
            _scaleCombo.Left - Theme.S(4) - scaleLabelWidth, Theme.S(17), scaleLabelWidth, Theme.S(30));
        _scaleLabel.TextAlign = ContentAlignment.MiddleRight;

        var brandWidth = Math.Max(Theme.S(180), _scaleLabel.Left - UiLayout.Margin - Theme.S(12));
        _brand.Bounds = new Rectangle(UiLayout.Margin, Theme.S(14), brandWidth, Theme.S(26));
        _subtitle.Bounds = new Rectangle(UiLayout.Margin, Theme.S(40), brandWidth, Theme.S(18));

        _chips.Bounds = new Rectangle(0, UiLayout.TopBarHeight, width, UiLayout.ChipsHeight);

        _content.Bounds = new Rectangle(
            0,
            UiLayout.ContentTop,
            width,
            Math.Max(0, height - UiLayout.ContentTop - UiLayout.FooterHeight));

        // フッタ: 左に広いヒント、右に「戻る / 次へ」だけ
        var footerTop = height - UiLayout.FooterHeight;
        _next.Bounds = new Rectangle(
            width - UiLayout.Margin - UiLayout.NextWidth,
            footerTop + Theme.S(22),
            UiLayout.NextWidth,
            UiLayout.ButtonHeight);
        _back.Bounds = new Rectangle(
            _next.Left - Theme.S(12) - UiLayout.BackWidth,
            footerTop + Theme.S(22),
            UiLayout.BackWidth,
            UiLayout.ButtonHeight);
        _hint.Bounds = new Rectangle(
            UiLayout.Margin,
            footerTop + Theme.S(20),
            Math.Max(Theme.S(180), _back.Left - UiLayout.Margin - Theme.S(20)),
            Theme.S(44));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        var width = ClientSize.Width;
        var height = ClientSize.Height;

        using (var bar = new SolidBrush(Theme.TopBar))
        {
            g.FillRectangle(bar, 0, 0, width, UiLayout.TopBarHeight);
        }

        using var line = new Pen(Theme.Border, 1f);
        g.DrawLine(line, 0, UiLayout.TopBarHeight - 1, width, UiLayout.TopBarHeight - 1);
        g.DrawLine(line, UiLayout.Margin, height - UiLayout.FooterHeight, width - UiLayout.Margin, height - UiLayout.FooterHeight);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && CurrentPage is { IsBusy: true })
        {
            var answer = MessageBox.Show(
                this,
                L.T("s1.busyConfirm"),
                L.T("app.brand"),
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (answer != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
        }

        base.OnFormClosing(e);
    }

    private void SetRestoreBounds(Size size)
    {
        try
        {
            var placement = new WindowPlacement
            {
                Length = System.Runtime.InteropServices.Marshal.SizeOf<WindowPlacement>(),
            };
            if (!GetWindowPlacement(Handle, ref placement))
            {
                return;
            }

            var normal = placement.NormalPosition;
            var workingArea = Screen.FromControl(this).WorkingArea;
            var location = ClampLocation(new Point(normal.Left, normal.Top), size, workingArea);
            placement.NormalPosition = new NativeRect
            {
                Left = location.X,
                Top = location.Y,
                Right = location.X + size.Width,
                Bottom = location.Y + size.Height,
            };
            SetWindowPlacement(Handle, ref placement);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // 復帰サイズの調整に失敗しても表示倍率の切替は続ける。
        }
    }

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct WindowPlacement
    {
        public int Length;
        public int Flags;
        public int ShowCmd;
        public Point MinPosition;
        public Point MaxPosition;
        public NativeRect NormalPosition;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WindowPlacement placement);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPlacement(IntPtr hWnd, ref WindowPlacement placement);
}
