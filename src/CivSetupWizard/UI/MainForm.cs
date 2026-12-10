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
    private readonly List<WizardPage> _pages = new();
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private int _index = -1;

    public MainForm()
    {
        // 保存済みの言語 → 無ければ OS の UI 言語
        L.SetLanguage(LanguageDetector.ResolveForApp(_settings.LoadLanguage()));

        // 保存済みの配置経路（SD カード経由 / FTP 経由）→ 無ければ SD 経由
        PlacementSession.SetRoute(_settings.LoadPlacementRoute() ?? PlacementRoutes.Default);

        // 前回の配置記録（S5 配置成功時のみ保存）を復元し、S8 表示と一致させる。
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
        MinimumSize = new Size(760, 540);
        AutoScaleMode = AutoScaleMode.None;
        // 初期サイズは作業領域（タスクバーを除く表示範囲）に収める。
        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, UiLayout.WindowWidth, UiLayout.WindowHeight);
        ClientSize = new Size(
            Math.Min(UiLayout.WindowWidth, Math.Max(MinimumSize.Width, workingArea.Width - 16)),
            Math.Min(UiLayout.WindowHeight, Math.Max(MinimumSize.Height, workingArea.Height - 16)));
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
        _brand.Text = $"{L.T("app.brand")}  {AppVersion.Display}";
        _subtitle.Text = L.T("app.subtitle");
        _back.Text = L.T("nav.back");
        _next.Text = L.T("nav.next");

        _back.Height = UiLayout.ButtonHeight;
        _back.Width = UiLayout.BackWidth;
        _next.Width = UiLayout.NextWidth;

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
        Controls.Add(_back);
        Controls.Add(_next);

        // フッタ（ヒント・戻る・次へ）は本文より常に手前に出す。
        _hint.BringToFront();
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
        _pages.Add(new AutoloaderPage());
        _pages.Add(new AppsPage(downloader));
        _pages.Add(new ExFatPage());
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
                if (target >= 0)
                {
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

        ShowPage(_index + 1);
    }

    private void GoBack()
    {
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

        _next.Text = L.T(page.NextKey);
        _next.Enabled = page.CanAdvance;
        _back.Enabled = _index > 0;
        _hint.Text = HintFor(page);
        _chips.SetCurrent(_index);
    }

    /// <summary>
    /// フッタの常時ヒント。全画面で「今なにをするか / 次へを押すとどうなるか」を示す。
    /// 進めない画面では進めない理由、進める画面では「次へ」の案内を出す。
    /// </summary>
    private string HintFor(WizardPage page) => _index switch
    {
        0 => L.T(page.CanAdvance ? "s1.hint.ready" : "s1.hint"),
        1 => L.T("s2.hint"),
        2 => L.T(page.CanAdvance ? "s3.hint.ready" : "s3.hint.wait"),
        3 => L.T("s4.hint"),
        4 => L.T(page.CanAdvance ? "s5.hint.ready" : "s5.hint.wait"),
        5 => L.T(page.CanAdvance ? "s6.hint.ready" : "s6.hint.wait"),
        6 => L.T("s7.hint"),
        7 => L.T(page.CanAdvance
            ? "exfat.hint.ready"
            : PlacementSession.IsSdRoute ? "exfat.hint.wait.sd" : "exfat.hint.wait.ftp"),
        8 => L.T("s9.hint"),
        _ => L.F("hint.step", _index + 1, _pages.Count),
    };

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);

        var width = ClientSize.Width;
        var height = ClientSize.Height;

        var languageWidth = Math.Min(336, Math.Max(200, width - UiLayout.Margin * 2 - 320));
        _brand.Bounds = new Rectangle(
            UiLayout.Margin, 15, Math.Max(160, width - UiLayout.Margin * 2 - languageWidth - 12), 26);
        _subtitle.Bounds = new Rectangle(UiLayout.Margin, 41, _brand.Width, 18);
        _languageSwitch.Bounds = new Rectangle(
            width - UiLayout.Margin - languageWidth, 17, languageWidth, 30);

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
            footerTop + 22,
            UiLayout.NextWidth,
            UiLayout.ButtonHeight);
        _back.Bounds = new Rectangle(
            _next.Left - 12 - UiLayout.BackWidth,
            footerTop + 22,
            UiLayout.BackWidth,
            UiLayout.ButtonHeight);
        // ヒントはボタンと重ならない幅で、2 行まで折り返す。
        _hint.Bounds = new Rectangle(
            UiLayout.Margin,
            footerTop + 20,
            Math.Max(120, _back.Left - UiLayout.Margin - 16),
            44);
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
}
