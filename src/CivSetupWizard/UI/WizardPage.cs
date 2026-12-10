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

    public virtual string NextKey => "nav.next";

    public virtual bool IsBusy => false;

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
        _titleLabel.Text = L.T(TitleKey);
        _titleLabel.Bounds = new Rectangle(UiLayout.CardPadding, 22, UiLayout.InnerWidth, 34);

        _descLabel.Text = L.T(DescriptionKey);
        var descHeight = StackLayout.Measure(_descLabel.Text, UiLayout.InnerWidth);
        _descLabel.Bounds = new Rectangle(UiLayout.CardPadding, 62, UiLayout.InnerWidth, descHeight);

        _bodyTop = _descLabel.Bounds.Bottom + 16;
        LayoutCard();

        Rebuild();
    }

    /// <summary>
    /// カードをページの実サイズに合わせる。ウィンドウを小さくしても
    /// カード下部がフッタ（戻る/次へ）に重ならず、本文だけがスクロールする。
    /// </summary>
    private void LayoutCard()
    {
        var cardWidth = Math.Min(UiLayout.ContentWidth, Math.Max(320, Width - 16));
        var cardHeight = Height > 0 ? Height : UiLayout.CardHeight;
        _card.Bounds = new Rectangle(
            Math.Max(0, (Width - cardWidth) / 2), 0, cardWidth, cardHeight);
        if (_bodyTop > 0)
        {
            Body.Bounds = new Rectangle(
                UiLayout.CardPadding,
                _bodyTop,
                UiLayout.InnerWidth,
                Math.Max(60, cardHeight - _bodyTop - 22));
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

            var stack = new StackLayout(Body, 0, UiLayout.StackWidth);
            BuildUi(stack);
            var contentHeight = stack.Y + 4;
            Body.AutoScrollMinSize = new Size(0, contentHeight);

            var target = _scrollYOnRebuild is { } requestedY
                ? ScrollPositionMath.Clamp(requestedY, contentHeight, Body.ClientSize.Height)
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
