using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;
using CivSetupWizard.UI.Pages;

namespace CivSetupWizard.UI;

/// <summary>
/// 上部バー（ブランド + 言語切替）→ ステップチップ → 中央寄せカード → フッタ、の構成。
/// 寸法は Layout クラスに集約している。
/// </summary>
public sealed class MainForm : Form
{
    private readonly StepChips _chips = new();
    private readonly LanguageSwitch _languageSwitch = new();
    private readonly Panel _content = new BufferedPanel();
    private readonly Label _brand = Theme.Label(string.Empty, 15f, FontStyle.Bold, Theme.Ink);
    private readonly Label _subtitle = Theme.Label(string.Empty, 8.4f, FontStyle.Regular, Theme.Muted);
    private readonly Label _hint = Theme.Label(string.Empty, 8.6f, FontStyle.Regular, Theme.Muted);
    private readonly Button _back = Theme.SecondaryButton(string.Empty);
    private readonly Button _next = Theme.PrimaryButton(string.Empty);
    private readonly Label _scaleLabel = Theme.Label(string.Empty, 9.8f, FontStyle.Regular, Theme.Muted);
    private readonly ComboBox _scaleCombo = Theme.Combo();
    private bool _syncingScaleCombo;
    // ウィンドウの 100% 相当サイズ（論理サイズ）。ユーザーの手動リサイズで
    // 更新し、倍率変更時は 論理サイズ × 新倍率 で実寸を決める。
    // 実寸同士の比率でリサイズすると、作業領域クランプや最大化で
    // 膨らんだ分が残って 200% → 100% で元の大きさに戻らない。
    private double _logicalWidth;
    private double _logicalHeight;
    // 倍率変更に伴うプログラム的なリサイズ中は論理サイズを更新しない
    // （クランプされた実寸で論理サイズを上書きしないため）。
    private bool _applyingScaleSize;
    // 最大化・最小化から通常表示へ戻った直後のリサイズは、復帰サイズが
    // クランプされていた場合に論理サイズを縮めてしまうため覚えない。
    private bool _restoreResizePending;
    private bool _fullScreen;
    private FormWindowState _stateBeforeFullScreen;
    private Rectangle _boundsBeforeFullScreen;
    private readonly List<WizardPage> _pages = new();
    // 「戻る」の履歴。1 → 10 Express のような飛び越しでも元のページへ戻れる。
    private readonly List<int> _history = new();
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private int _index = -1;

    public MainForm()
    {
        // 保存済みの表示倍率（ページ構築前に決める）
        Theme.ScalePercent = _settings.LoadUiScalePercent();

        // 保存済みの言語 → 無ければ OS の UI 言語
        L.SetLanguage(LanguageDetector.ResolveForApp(_settings.LoadLanguage()));

        // アプリアイコン（タイトルバー / タスクバー）。埋め込みリソースから読む。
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

        // 保存済みの配置経路（SD カード経由 / FTP 経由）→ 無ければ SD 経由
        PlacementSession.SetRoute(_settings.LoadPlacementRoute() ?? PlacementRoutes.Default);

        // 前回の配置記録（配置成功時のみ保存）を復元し、各ページ表示と一致させる。
        var record = _settings.LoadPlacementRecord();
        if (record.InstallerPlaced || record.Companions.Count > 0 || record.Files.Count > 0)
        {
            PlacementSession.MarkPlaced(record.Files, record.InstallerPlaced, record.Companions);
        }

        Text = $"{L.T("app.title")} {AppVersion.Display}";
        StartPosition = FormStartPosition.CenterScreen;
        // リサイズ可能にする。固定サイズだと、高 DPI（OS の拡大表示）や
        // 小さい画面でウィンドウ下部（「次へ」ボタン）が画面外に出てしまう。
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        MinimumSize = new Size(Theme.S(760), Theme.S(540));
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        // 初期サイズは作業領域（タスクバーを除く表示範囲）に収める。
        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, UiLayout.WindowWidth, UiLayout.WindowHeight);
        ClientSize = new Size(
            Math.Min(UiLayout.WindowWidth, Math.Max(MinimumSize.Width, workingArea.Width - 16)),
            Math.Min(UiLayout.WindowHeight, Math.Max(MinimumSize.Height, workingArea.Height - 16)));
        // 論理サイズの初期値は既定サイズ（枠の分を含む外寸）。
        // 作業領域が狭くて初期表示がクランプされても、論理サイズは
        // 既定のままにし、倍率を下げたときに既定へ戻るようにする。
        (_logicalWidth, _logicalHeight) = UiScale.ToLogical(
            UiLayout.WindowWidth + (Width - ClientSize.Width),
            UiLayout.WindowHeight + (Height - ClientSize.Height),
            Theme.ScalePercent);
        BackColor = Theme.Background;
        Font = Theme.Body();
        DoubleBuffered = true;

        BuildPages();
        BuildChrome();
        ShowPage(0);
    }

    private WizardPage? CurrentPage => _index >= 0 && _index < _pages.Count ? _pages[_index] : null;

    private void BuildChrome()
    {
        RefreshChromeFonts();
        _brand.Text = $"{L.T("app.brand")}  {AppVersion.Display}";
        _subtitle.Text = L.T("app.subtitle");
        _back.Text = L.T("nav.back");
        _next.Text = L.T("nav.next");

        // 表示倍率プルダウン（100 / 125 / 150 / 200%）。選ぶと即時適用して保存する。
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

        _back.Click += (_, _) => GoBack();
        _next.Click += (_, _) => GoNext();

        _languageSwitch.SetValue(L.Current);
        _languageSwitch.ValueChanged += (_, _) => SwitchLanguage(_languageSwitch.Value);

        Controls.Add(_chips);
        Controls.Add(_content);
        Controls.Add(_brand);
        Controls.Add(_subtitle);
        Controls.Add(_languageSwitch);
        Controls.Add(_hint);
        Controls.Add(_scaleLabel);
        Controls.Add(_scaleCombo);
        Controls.Add(_back);
        Controls.Add(_next);

        // フッタ（ヒント・戻る・次へ）は本文より常に手前に出す。
        _hint.BringToFront();
        _scaleLabel.BringToFront();
        _scaleCombo.BringToFront();
        _back.BringToFront();
        _next.BringToFront();
    }

    private void BuildPages()
    {
        var downloader = new HttpDownloader();
        _pages.Add(new DisclaimerPage());
        _pages.Add(new PreparationPage());
        _pages.Add(new FirmwarePage());
        _pages.Add(new ConsoleSettingsPage());
        _pages.Add(new SdPreparationPage(downloader));
        _pages.Add(new ExFatFilesPage());
        _pages.Add(new AutoloaderPage());
        _pages.Add(new AppsPage(downloader));
        _pages.Add(new ExFatPage());
        _pages.Add(new ExpressPage(downloader));
        _pages.Add(new FinishPage());

        foreach (var page in _pages)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            page.StateChanged += (sender, _) =>
            {
                if (sender == CurrentPage)
                {
                    UpdateChrome();
                }
            };

            page.NavigationRequested += (_, pageType) =>
            {
                var target = _pages.FindIndex(candidate => pageType.IsInstanceOfType(candidate));
                if (target >= 0 && target != _index)
                {
                    _history.Add(_index);
                    ShowPage(target);
                }
            };

            page.Initialize();
            _content.Controls.Add(page);
        }

        _chips.SetLabels(_pages.Select(page => L.T(page.ChipKey)));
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

        // 全ページを今の言語で組み直す（状態はページ側のフィールドに残している）
        foreach (var page in _pages)
        {
            page.ApplyLanguage();
        }

        _chips.SetLabels(_pages.Select(page => L.T(page.ChipKey)));
        UpdateChrome();
    }

    /// <summary>表示倍率を切り替えて保存し、全ページと外枠を作り直す。</summary>
    private void ApplyScale(int percent, bool resizeWindow)
    {
        var normalized = UiScale.Normalize(percent);
        if (normalized == Theme.ScalePercent && resizeWindow)
        {
            // プルダウンで同じ倍率を選び直した等、同じ倍率なら何もしない。
            return;
        }

        Theme.ScalePercent = normalized;
        _settings.TrySaveUiScalePercent(normalized, out _);

        if (resizeWindow)
        {
            // 実寸は 論理サイズ × 新倍率 で決定的に決める。
            // 作業領域でクランプされても論理サイズは保持されるので、
            // 倍率を戻せば元の大きさに正確に戻る。
            // 最大化・全画面中はその状態を維持し、復帰サイズだけ
            // 新しい倍率の実寸に合わせる。
            _applyingScaleSize = true;
            try
            {
                // 先に最小サイズを新しい倍率へ下げる（上げるときも下げる前だと
                // 縮小が旧倍率の最小サイズで止まってしまう）。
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
                    // 最大化は維持する。ただし解除したとき旧倍率の大きさに
                    // 戻らないよう、復帰サイズだけ合わせる。
                    SetRestoreBounds(newSize);
                }
                else if (WindowState == FormWindowState.Normal)
                {
                    var center = new Point(Left + Width / 2, Top + Height / 2);
                    Size = newSize;
                    // 中心を保ちつつ作業領域からはみ出さない位置へ寄せる
                    // （縮小時に左上へ張り付いたままにならないように）。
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
        foreach (var page in _pages)
        {
            page.ApplyLanguage();
        }

        _chips.Invalidate();
        _languageSwitch.Invalidate();
        UpdateChrome();
        PerformLayout();
        Invalidate(true);
    }

    private void RefreshChromeFonts()
    {
        _brand.Font = Theme.BoldScaled(15f);
        _subtitle.Font = Theme.BodyScaled(8.4f);
        _hint.Font = Theme.BodyScaled(8.6f);
        _back.Font = Theme.BodyScaled(9.8f);
        _next.Font = Theme.BoldScaled(10f);
        _scaleLabel.Font = Theme.BodyScaled(9.8f);
        _scaleCombo.Font = Theme.BodyScaled(9.8f);
        _scaleCombo.ItemHeight = Theme.S(24);
        Font = Theme.BodyScaled();
    }

    /// <summary>F11: 枠なし全画面と通常表示を切り替える。</summary>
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
            // 復帰時のリサイズで論理サイズを上書きしない
            // （復帰サイズが作業領域でクランプされていた場合に備える）。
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
        if (index < 0 || index >= _pages.Count)
        {
            return;
        }

        CurrentPage?.OnLeave();

        _index = index;
        var page = _pages[index];

        _content.SuspendLayout();
        foreach (var candidate in _pages)
        {
            candidate.Visible = ReferenceEquals(candidate, page);
        }

        _content.ResumeLayout();

        page.OnEnter();
        UpdateChrome();
    }

    private void GoNext()
    {
        var page = CurrentPage;
        if (page is null || !page.CanAdvance)
        {
            return;
        }

        if (_index >= _pages.Count - 1)
        {
            Close();
            return;
        }

        // 1 ページ目のショートカット等、遷移先の上書きがあればそこへ飛ぶ。
        var target = _index + 1;
        if (page.NextPageType is { } nextType)
        {
            var jump = _pages.FindIndex(candidate => nextType.IsInstanceOfType(candidate));
            if (jump >= 0)
            {
                target = jump;
            }
        }

        if (page is DisclaimerPage { ExpressOnly: true })
        {
            // 導入済み（exFAT 有効化済み）として記録し、「10 Express」で
            // 有効化済み確認チェックを出さない。
            PlacementSession.SetExFatChoice(ExFatChoice.SkipOrAlreadyActivated);
        }

        _history.Add(_index);
        ShowPage(target);
    }

    private void GoBack()
    {
        if (_history.Count > 0)
        {
            var previous = _history[^1];
            _history.RemoveAt(_history.Count - 1);
            ShowPage(previous);
        }
        else if (_index > 0)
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
        _next.Text = L.T(page.NextKey);
        _next.Enabled = page.CanAdvance;
        _back.Enabled = _history.Count > 0 || _index > 0;
        _hint.Text = HintFor(page);
        _chips.SetCurrent(_index);
    }

    /// <summary>プルダウンの表示を現在の倍率に合わせる（Ctrl++ 等での変更も反映）。</summary>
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

    /// <summary>
    /// フッタの常時ヒント。全画面で「今なにをするか / 次へを押すとどうなるか」を示す。
    /// 進めない画面では進めない理由、進める画面では「次へ」の案内を出す。
    /// </summary>
    private string HintFor(WizardPage page) => _index switch
    {
        0 => L.T(page is DisclaimerPage { ExpressOnly: true }
            ? "s1.hint.express"
            : page.CanAdvance ? "s1.hint.ready" : "s1.hint"),
        1 => L.T("s2.hint"),
        2 => L.T(page.CanAdvance ? "s3.hint.ready" : "s3.hint.wait"),
        3 => L.T("s4.hint"),
        4 => L.T(page is SdPreparationPage sd ? sd.AdvanceHintKey : "s5.hint.wait"),
        5 => L.T(page is ExFatFilesPage exfatFiles ? exfatFiles.AdvanceHintKey : "exfatfiles.hint.wait"),
        6 => L.T(page.CanAdvance ? "s6.hint.ready" : "s6.hint.wait"),
        7 => L.T("s7.hint"),
        8 => L.T(page.CanAdvance
            ? "exfat.hint.ready"
            : PlacementSession.IsSdRoute ? "exfat.hint.wait.sd" : "exfat.hint.wait.ftp"),
        9 => L.T("express.hint"),
        10 => L.T("s9.hint"),
        _ => L.F("hint.step", _index + 1, _pages.Count),
    };

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        // ユーザーの手動リサイズを論理サイズとして覚える（どの倍率でも）。
        // 最大化・全画面・倍率変更に伴うプログラム的なリサイズでは
        // 更新しない（膨らんだ実寸やクランプ後の実寸を覚えないため）。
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

        var languageWidth = Math.Min(
            Theme.S(504), Math.Max(Theme.S(300), width - UiLayout.Margin * 2 - Theme.S(320)));
        _brand.Bounds = new Rectangle(
            UiLayout.Margin, Theme.S(15),
            Math.Max(Theme.S(160), width - UiLayout.Margin * 2 - languageWidth - Theme.S(12)),
            Theme.S(26));
        _subtitle.Bounds = new Rectangle(
            UiLayout.Margin, Theme.S(41), _brand.Width, Theme.S(18));
        _languageSwitch.Bounds = new Rectangle(
            width - UiLayout.Margin - languageWidth, Theme.S(17), languageWidth, Theme.S(30));

        _chips.Bounds = new Rectangle(0, UiLayout.TopBarHeight, width, UiLayout.ChipsHeight);

        _content.Bounds = new Rectangle(
            0,
            UiLayout.ContentTop,
            width,
            Math.Max(0, height - UiLayout.ContentTop - UiLayout.FooterHeight));

        // フッタは常にウィンドウ下端に固定する（本文の高さだけが伸縮する）。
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
        // 表示倍率: ラベル + プルダウン（どちらも倍率で拡大する）。
        // 論理幅の合計は 92 + 6 + 84 = 182 で、最小ウィンドウ幅 760 でも
        // ヒント最小幅 120 と戻る/次へボタンと重ならない。
        _scaleCombo.Bounds = new Rectangle(
            _back.Left - Theme.S(12) - Theme.S(84),
            footerTop + Theme.S(25),
            Theme.S(84),
            Theme.S(34));
        _scaleLabel.Bounds = new Rectangle(
            _scaleCombo.Left - Theme.S(6) - Theme.S(92),
            footerTop + Theme.S(25),
            Theme.S(92),
            Theme.S(34));
        _scaleLabel.TextAlign = ContentAlignment.MiddleRight;
        // ヒントは倍率プルダウンと重ならない幅で、2 行まで折り返す。
        _hint.Bounds = new Rectangle(
            UiLayout.Margin,
            footerTop + Theme.S(20),
            Math.Max(Theme.S(120), _scaleLabel.Left - UiLayout.Margin - Theme.S(16)),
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

    /// <summary>
    /// 最大化中の復帰サイズ（rcNormalPosition）を 論理サイズ × 倍率 の
    /// 実寸に合わせる。WinForms の RestoreBounds は読み取り専用のため
    /// Win32 API で書く。失敗しても最大化表示自体には影響しないので、
    /// 静かに諦める。
    /// </summary>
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
