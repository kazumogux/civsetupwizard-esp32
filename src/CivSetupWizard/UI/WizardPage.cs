using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;

namespace CivSetupWizard.UI;

/// <summary>
/// 1 ステップ分のページ。角丸カードの上に「見出し / 説明 /（必要時）固定の進行条件バー / 本文」を置く。
/// 言語を切り替えたら ApplyLanguage() を呼ぶと文言とレイアウトを作り直す。
/// </summary>
internal abstract class WizardPage : UserControl
{
    private readonly CardPanel _card = new();
    private readonly Label _titleLabel = Theme.Label(string.Empty, 21f, FontStyle.Bold, Theme.Ink);
    private readonly Label _descLabel = Theme.Label(string.Empty, 9.8f, FontStyle.Regular, Theme.Muted);

    // スクロールしても常に見える固定の「次へ進む条件」バー（HasAdvanceRequirement == true のページのみ表示）
    private readonly Panel _reqBanner = new();
    private readonly Panel _reqAccentBar = new();
    private readonly Label _reqLabel = Theme.Label(string.Empty, 8.9f, FontStyle.Bold, Theme.WarnText);
    private readonly Button _reqJumpButton = Theme.SecondaryButton(string.Empty);

    protected readonly Panel Body;

    private int? _scrollYOnRebuild;
    private int _descBottom;
    private int _bodyTop;
    private int _contentHeight;

    protected WizardPage()
    {
        BackColor = Theme.Background;
        DoubleBuffered = true;

        _card.Bounds = new Rectangle(UiLayout.CardLeft, 0, UiLayout.ContentWidth, UiLayout.CardHeight);

        _reqBanner.Visible = false;
        _reqBanner.Controls.Add(_reqAccentBar);
        _reqBanner.Controls.Add(_reqLabel);
        _reqJumpButton.Click += OnRequirementJumpClicked;
        _reqBanner.Controls.Add(_reqJumpButton);

        Body = new BufferedPanel
        {
            BackColor = Theme.Card,
            AutoScroll = true,
        };

        _card.Controls.Add(_titleLabel);
        _card.Controls.Add(_descLabel);
        _card.Controls.Add(_reqBanner);
        _card.Controls.Add(Body);
        Controls.Add(_card);
    }

    /// <summary>生成直後に MainForm から呼ぶ（派生クラスのフィールド初期化後に本文を作るため）。</summary>
    public void Initialize()
    {
        ApplyLanguage();
    }

    /// <summary>ステップチップに出す短い名前のキー。</summary>
    public abstract string ChipKey { get; }

    /// <summary>動的ルート計画で識別するためのステップ ID。</summary>
    public abstract WizardStepId StepId { get; }

    public abstract string TitleKey { get; }

    public abstract string DescriptionKey { get; }

    public virtual bool CanAdvance => true;

    /// <summary>次へ進むための前提条件（チェック・完了等）があるページか。</summary>
    protected virtual bool HasAdvanceRequirement => false;

    /// <summary>未達成時に上部固定バー・フッタへ表示する具体的な不足条件文。</summary>
    protected virtual string? GetAdvanceRequirementText() => null;

    /// <summary>「該当箇所へ移動 ↓」押下時にスクロールする本文の論理 Y 座標。</summary>
    protected virtual int? GetAdvanceTargetY() => null;

    /// <summary>スクロール前に折りたたみ展開等の処理が必要な場合のジャンプハンドラ。</summary>
    protected virtual Action? GetAdvanceJumpAction() => null;

    /// <summary>MainForm フッタ連携用: 進めない場合の具体的な理由文。</summary>
    public string? AdvanceBlockerHint => CanAdvance ? null : GetAdvanceRequirementText();

    /// <summary>「次へ」の遷移先を上書きするときのページ型（null なら次のステップ）。</summary>
    public virtual Type? NextPageType => null;

    public virtual string NextKey => "nav.next";

    public virtual bool IsBusy => false;

    /// <summary>本文末尾の下余白（論理px）。</summary>
    protected virtual int BottomPadding => 24;

    /// <summary>カード高さを本文に合わせ、末尾の下に大きな空白を残さないか。</summary>
    protected virtual bool FitCardToContent => false;

    public event EventHandler? StateChanged;

    /// <summary>コース設定が変わったとき（上部チップと遷移ルートを再計算する）。</summary>
    public event EventHandler? CourseChanged;

    /// <summary>別のステップへ移りたいとき（S6 → S5 など）。引数は遷移先ページの型。</summary>
    public event EventHandler<Type>? NavigationRequested;

    protected void RaiseStateChanged()
    {
        RefreshRequirementBanner();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    protected void RaiseCourseChanged() => CourseChanged?.Invoke(this, EventArgs.Empty);

    protected void RequestNavigate(Type pageType) => NavigationRequested?.Invoke(this, pageType);

    /// <summary>次の再構築後に一番下までスクロールする（詳細表示の展開時など）。</summary>
    protected void RequestScrollToBottom() => _scrollYOnRebuild = int.MaxValue;

    /// <summary>
    /// 次の再構築後に指定 Y 位置（本文座標）が見えるようスクロールする。
    /// BuildUi の中から呼んでもよい（再構築の最後に反映される）。
    /// </summary>
    protected void RequestScrollTo(int y) => _scrollYOnRebuild = Math.Max(0, y);

    /// <summary>現在の本文を指定した論理 Y 座標付近まで即時スクロールする。</summary>
    protected void ScrollBodyToLogicalY(int logicalY)
    {
        var target = ScrollPositionMath.Clamp(
            Theme.S(Math.Max(0, logicalY - 12)),
            _contentHeight,
            Body.ClientSize.Height);
        Body.AutoScrollPosition = new Point(0, target);
    }

    /// <summary>カード内の本文を組み立てる。言語切替時にも呼ばれるので、状態はフィールドに持つこと。</summary>
    protected abstract void BuildUi(StackLayout stack);

    public virtual void OnEnter()
    {
        RefreshRequirementBanner();
    }

    public virtual void OnLeave()
    {
    }

    /// <summary>文言を当て直し、レイアウトと本文を作り直す。</summary>
    public void ApplyLanguage()
    {
        _titleLabel.Font = Theme.BoldScaled(21f);
        _titleLabel.Text = L.T(TitleKey);
        _titleLabel.Bounds = new Rectangle(
            UiLayout.CardPadding, Theme.S(20), UiLayout.InnerWidth, Theme.S(34));

        _descLabel.Font = Theme.BodyScaled(9.8f);
        _descLabel.Text = L.T(DescriptionKey);
        var descHeight = StackLayout.Measure(_descLabel.Text, UiLayout.InnerWidth, _descLabel.Font);
        _descLabel.Bounds = new Rectangle(
            UiLayout.CardPadding, Theme.S(58), UiLayout.InnerWidth, descHeight);

        _descBottom = _descLabel.Bounds.Bottom;
        _reqLabel.Font = Theme.BoldScaled(8.8f);
        _reqJumpButton.Font = Theme.BoldScaled(8.4f);

        Rebuild();
        RefreshRequirementBanner();
    }

    /// <summary>上部固定の「次へ進む条件」バーを最新状態に更新する。</summary>
    protected void RefreshRequirementBanner()
    {
        if (!HasAdvanceRequirement)
        {
            if (_reqBanner.Visible)
            {
                _reqBanner.Visible = false;
                LayoutCard();
            }

            return;
        }

        var canAdvance = CanAdvance;
        var blocker = canAdvance ? null : GetAdvanceRequirementText();
        var showBanner = canAdvance || !string.IsNullOrWhiteSpace(blocker);
        if (!showBanner)
        {
            if (_reqBanner.Visible)
            {
                _reqBanner.Visible = false;
                LayoutCard();
            }

            return;
        }

        _reqBanner.Visible = true;
        var bg = canAdvance ? Theme.AccentSoft : Theme.WarnSoft;
        _reqBanner.BackColor = bg;
        _reqAccentBar.BackColor = canAdvance ? Theme.Accent : Theme.WarnBorder;
        _reqLabel.BackColor = bg;
        _reqLabel.ForeColor = canAdvance ? Theme.AccentDark : Theme.WarnText;
        _reqLabel.Text = canAdvance
            ? "✓  " + L.T("req.met")
            : "🔒 " + L.F("req.prefix", blocker!);

        var hasJump = !canAdvance && (GetAdvanceJumpAction() is not null || GetAdvanceTargetY() is not null);
        _reqJumpButton.Visible = hasJump;
        _reqJumpButton.Enabled = hasJump && !IsBusy;
        _reqJumpButton.Text = L.T("req.jump");
        _reqJumpButton.BackColor = Theme.Card;
        _reqJumpButton.ForeColor = Theme.WarnText;
        _reqJumpButton.FlatAppearance.BorderColor = Theme.WarnBorder;

        LayoutCard();
    }

    private void OnRequirementJumpClicked(object? sender, EventArgs e)
    {
        if (IsBusy)
        {
            return;
        }

        if (GetAdvanceJumpAction() is { } customAction)
        {
            customAction();
            return;
        }

        if (GetAdvanceTargetY() is { } targetY)
        {
            ScrollBodyToLogicalY(targetY);
        }
    }

    private void LayoutCard()
    {
        var cardWidth = Math.Min(UiLayout.ContentWidth, Math.Max(Theme.S(320), Width - 16));
        var innerWidth = Math.Max(Theme.S(200), cardWidth - UiLayout.CardPadding * 2);
        var cardHeight = Height > 0 ? Height : UiLayout.CardHeight;

        _titleLabel.Width = innerWidth;
        _descLabel.Width = innerWidth;

        var topCursor = _descBottom > 0 ? _descBottom + Theme.S(10) : Theme.S(86);

        if (_reqBanner.Visible)
        {
            var jumpWidth = _reqJumpButton.Visible ? Theme.S(136) : 0;
            var labelWidth = Math.Max(
                Theme.S(120),
                innerWidth - Theme.S(24) - (jumpWidth > 0 ? jumpWidth + Theme.S(10) : 0));
            var textHeight = Math.Max(
                Theme.S(20),
                StackLayout.Measure(_reqLabel.Text, labelWidth, _reqLabel.Font));
            var bannerHeight = Math.Max(Theme.S(36), textHeight + Theme.S(14));

            _reqBanner.Bounds = new Rectangle(UiLayout.CardPadding, topCursor, innerWidth, bannerHeight);
            _reqAccentBar.Bounds = new Rectangle(0, 0, Theme.S(3), bannerHeight);
            _reqLabel.Bounds = new Rectangle(
                Theme.S(12),
                Math.Max(Theme.S(6), (bannerHeight - textHeight) / 2),
                labelWidth,
                textHeight);
            if (_reqJumpButton.Visible)
            {
                var btnH = Theme.S(26);
                _reqJumpButton.Bounds = new Rectangle(
                    innerWidth - jumpWidth - Theme.S(8),
                    Math.Max(Theme.S(4), (bannerHeight - btnH) / 2),
                    jumpWidth,
                    btnH);
            }

            topCursor = _reqBanner.Bottom + Theme.S(10);
        }

        _bodyTop = topCursor;

        if (FitCardToContent && _contentHeight > 0 && _bodyTop > 0)
        {
            cardHeight = Math.Min(cardHeight, _bodyTop + _contentHeight + Theme.S(20));
        }

        _card.Bounds = new Rectangle(
            Math.Max(0, (Width - cardWidth) / 2), 0, cardWidth, cardHeight);

        if (_bodyTop > 0)
        {
            Body.Bounds = new Rectangle(
                UiLayout.CardPadding,
                _bodyTop,
                innerWidth,
                Math.Max(Theme.S(60), cardHeight - _bodyTop - Theme.S(20)));
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutCard();
    }

    private void Rebuild()
    {
        // 組み替え途中の描画（旧コントロールの残像・二重表示）を出さないよう、
        // 破棄と再構築が終わるまでウィンドウ描画を止める。
        using var redrawLock = RedrawScope.Lock(this);

        var savedScrollY = Math.Abs(Body.AutoScrollPosition.Y);
        Body.AutoScrollPosition = Point.Empty;
        Body.AutoScrollMinSize = Size.Empty;

        Body.SuspendLayout();
        try
        {
            var previous = Body.Controls.Cast<Control>().ToArray();
            Body.Controls.Clear();
            foreach (var control in previous)
            {
                control.Dispose();
            }

            var logicalStackWidth = UiLayout.StackWidth / Theme.ScaleFactor;
            var stack = new StackLayout(Body, 0, (int)Math.Round(logicalStackWidth));
            BuildUi(stack);
            foreach (var control in Body.Controls.Cast<Control>().ToArray())
            {
                Theme.ScaleBodyControl(control);
            }

            var contentHeight = Theme.S(stack.Y + BottomPadding);
            _contentHeight = contentHeight;
            Body.AutoScrollMinSize = new Size(UiLayout.StackWidth, contentHeight);
            LayoutCard();

            var target = _scrollYOnRebuild is { } requestedY
                ? ScrollPositionMath.Clamp(Theme.S(requestedY), contentHeight, Body.ClientSize.Height)
                : ScrollPositionMath.Clamp(savedScrollY, contentHeight, Body.ClientSize.Height);
            _scrollYOnRebuild = null;
            Body.AutoScrollPosition = new Point(0, target);
        }
        finally
        {
            Body.ResumeLayout(true);
        }

        // ロック解放時に組み替え後の状態で全面描き直させる。
        Invalidate(true);
    }

    protected static TextBox CreateLogBox()
    {
        var box = Theme.TextBox(readOnly: true, multiline: true);
        box.ScrollBars = ScrollBars.Vertical;
        box.Font = new Font("Consolas", Theme.Px(8.4f), FontStyle.Regular, GraphicsUnit.Pixel);
        box.BackColor = Theme.LogBackground;
        return box;
    }

    protected static string Timestamp(DateTime at) => at.ToString("HH:mm:ss");

    protected static void SetStatus(Label label, string text, Color color)
    {
        label.Text = text;
        label.ForeColor = color;
    }
}
