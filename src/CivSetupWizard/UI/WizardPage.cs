using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI;

/// <summary>
/// 1 ステップ分のページ。角丸カードの上に「見出し / 説明 / 本文」を置く。
/// 言語を切り替えたら ApplyLanguage() を呼ぶと文言とレイアウトを作り直す。
/// </summary>
internal abstract class WizardPage : UserControl
{
    private readonly CardPanel _card = new();
    private readonly Label _titleLabel = Theme.Label(string.Empty, 21f, FontStyle.Bold, Theme.Ink);
    private readonly Label _descLabel = Theme.Label(string.Empty, 9.8f, FontStyle.Regular, Theme.Muted);

    protected readonly Panel Body;

    private int? _scrollYOnRebuild;
    private int _bodyTop;
    private int _contentHeight;

    protected WizardPage()
    {
        BackColor = Theme.Background;
        DoubleBuffered = true;

        _card.Bounds = new Rectangle(UiLayout.CardLeft, 0, UiLayout.ContentWidth, UiLayout.CardHeight);

        Body = new BufferedPanel
        {
            BackColor = Theme.Card,
            AutoScroll = true,
        };

        _card.Controls.Add(_titleLabel);
        _card.Controls.Add(_descLabel);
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

    public abstract string TitleKey { get; }

    public abstract string DescriptionKey { get; }

    public virtual bool CanAdvance => true;

    /// <summary>「次へ」の遷移先を上書きするときのページ型（null なら次のステップ）。</summary>
    public virtual Type? NextPageType => null;

    public virtual string NextKey => "nav.next";

    public virtual bool IsBusy => false;

    /// <summary>本文末尾の下余白（論理px）。</summary>
    protected virtual int BottomPadding => 24;

    /// <summary>カード高さを本文に合わせ、末尾の下に大きな空白を残さないか。</summary>
    protected virtual bool FitCardToContent => false;

    public event EventHandler? StateChanged;

    /// <summary>別のステップへ移りたいとき（S6 → S5 など）。引数は遷移先ページの型。</summary>
    public event EventHandler<Type>? NavigationRequested;

    protected void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    protected void RequestNavigate(Type pageType) => NavigationRequested?.Invoke(this, pageType);

    /// <summary>次の再構築後に一番下までスクロールする（詳細表示の展開時など）。</summary>
    protected void RequestScrollToBottom() => _scrollYOnRebuild = int.MaxValue;

    /// <summary>
    /// 次の再構築後に指定 Y 位置（本文座標）が見えるようスクロールする。
    /// BuildUi の中から呼んでもよい（再構築の最後に反映される）。
    /// </summary>
    protected void RequestScrollTo(int y) => _scrollYOnRebuild = Math.Max(0, y);

    /// <summary>カード内の本文を組み立てる。言語切替時にも呼ばれるので、状態はフィールドに持つこと。</summary>
    protected abstract void BuildUi(StackLayout stack);

    public virtual void OnEnter()
    {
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
            UiLayout.CardPadding, Theme.S(22), UiLayout.InnerWidth, Theme.S(34));

        _descLabel.Font = Theme.BodyScaled(9.8f);
        _descLabel.Text = L.T(DescriptionKey);
        // 実寸の幅と拡大済みフォントで測る（同じ座標系で渡す）。
        var descHeight = StackLayout.Measure(_descLabel.Text, UiLayout.InnerWidth, _descLabel.Font);
        _descLabel.Bounds = new Rectangle(
            UiLayout.CardPadding, Theme.S(62), UiLayout.InnerWidth, descHeight);

        _bodyTop = _descLabel.Bounds.Bottom + Theme.S(16);
        LayoutCard();

        Rebuild();
    }

    /// <summary>
    /// カードをページの実サイズに合わせる。ウィンドウを小さくしても
    /// カード下部がフッタ（戻る/次へ）に重ならず、本文だけがスクロールする。
    /// </summary>
    private void LayoutCard()
    {
        var cardWidth = Math.Min(UiLayout.ContentWidth, Math.Max(Theme.S(320), Width - 16));
        var cardHeight = Height > 0 ? Height : UiLayout.CardHeight;
        if (FitCardToContent && _contentHeight > 0 && _bodyTop > 0)
        {
            // 本文が収まるページでは、カードを本文末尾＋下パディングで終わらせる。
            cardHeight = Math.Min(cardHeight, _bodyTop + _contentHeight + Theme.S(22));
        }
        _card.Bounds = new Rectangle(
            Math.Max(0, (Width - cardWidth) / 2), 0, cardWidth, cardHeight);
        _titleLabel.Width = Math.Max(0, cardWidth - UiLayout.CardPadding * 2);
        _descLabel.Width = _titleLabel.Width;
        if (_bodyTop > 0)
        {
            Body.Bounds = new Rectangle(
                UiLayout.CardPadding,
                _bodyTop,
                Math.Max(0, cardWidth - UiLayout.CardPadding * 2),
                Math.Max(Theme.S(60), cardHeight - _bodyTop - Theme.S(22)));
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        LayoutCard();
    }

    private void Rebuild()
    {
        // スクロールした状態で子コントロールを追加すると、WinForms が
        // 現在のスクロール量ぶん配置をずらしてしまい、上部に大きな空白ができる。
        // 先にスクロールを 0 に戻してから作り直し、最後に元の位置へ戻す。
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

            // 本文は 100% の論理座標・論理フォントで組み立て、最後に
            // 表示倍率で一括拡大する（寸法だけでなくフォントも。詳細は
            // Theme.ScaleBodyControl）。測定は論理座標で済んでいるため、
            // 拡大後の折り返し・余白は 100% と同じ比率で伸びる。
            var logicalStackWidth = UiLayout.StackWidth / Theme.ScaleFactor;
            var stack = new StackLayout(Body, 0, (int)Math.Round(logicalStackWidth));
            BuildUi(stack);
            foreach (var control in Body.Controls.Cast<Control>().ToArray())
            {
                Theme.ScaleBodyControl(control);
            }

            // 下端に余白を持たせ、最後の項目（同意チェック等）が
            // スクロールし切ってもカード下端で切れて見えないようにする。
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
