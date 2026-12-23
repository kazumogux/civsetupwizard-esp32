using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;

namespace CivSetupWizard.UI;

/// <summary>
/// SD へ一緒に配置する自作ソフト（.nro）を選ぶモーダルダイアログ。
/// ページ本文にチェックボックスを縦積みする代わりに、検索・カテゴリ絞り込み付きの
/// 一覧から快適に選べるようにする。
/// </summary>
internal sealed class HomebrewPickerDialog : Form
{
    private readonly IReadOnlyList<HomebrewApp> _catalog;
    private readonly HashSet<string> _selected;
    private readonly List<HomebrewApp> _visible = new();
    private readonly ComboBox _categoryCombo = Theme.Combo();
    private readonly TextBox _searchBox = Theme.TextBox();
    private readonly CheckedListBox _list = new();
    private readonly Label _countLabel = Theme.Label(string.Empty, 9f, FontStyle.Bold, Theme.Accent);
    private readonly Button _selectAllButton = Theme.SecondaryButton(string.Empty);
    private readonly Button _clearAllButton = Theme.SecondaryButton(string.Empty);
    private readonly Button _okButton = Theme.PrimaryButton(string.Empty);
    private readonly Button _cancelButton = Theme.SecondaryButton(string.Empty);

    private string _category = HomebrewCategories.All;
    private bool _syncing;

    public HomebrewPickerDialog(
        IReadOnlyList<HomebrewApp> catalog,
        IEnumerable<string> initialSelectedIds)
    {
        _catalog = catalog;
        _selected = new HashSet<string>(initialSelectedIds, StringComparer.OrdinalIgnoreCase);

        Text = L.T("sd.apps.picker.title");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.Background;
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(Theme.S(520), Theme.S(420));
        ClientSize = new Size(Theme.S(640), Theme.S(520));

        var note = Theme.Label(L.T("sd.apps.note"), 8.8f, FontStyle.Regular, Theme.Muted);
        note.Font = Theme.BodyScaled(8.8f);
        note.Name = "note";
        Controls.Add(note);

        _categoryCombo.Font = Theme.BodyScaled(9.4f);
        _categoryCombo.ItemHeight = Theme.S(22);
        FillCategories();
        _categoryCombo.SelectedIndexChanged += OnCategoryChanged;
        Controls.Add(_categoryCombo);

        _searchBox.Font = Theme.BodyScaled(9.4f);
        _searchBox.PlaceholderText = L.T("apps.search.placeholder");
        _searchBox.TextChanged += (_, _) => PopulateList();
        Controls.Add(_searchBox);

        _selectAllButton.Text = L.T("sd.apps.picker.selectAll");
        _selectAllButton.Font = Theme.BodyScaled(8.8f);
        _selectAllButton.Click += (_, _) =>
        {
            foreach (var app in _visible)
            {
                _selected.Add(app.Id);
            }

            PopulateList();
        };
        Controls.Add(_selectAllButton);

        _clearAllButton.Text = L.T("sd.apps.picker.clearAll");
        _clearAllButton.Font = Theme.BodyScaled(8.8f);
        _clearAllButton.Click += (_, _) =>
        {
            _selected.Clear();
            PopulateList();
        };
        Controls.Add(_clearAllButton);

        _list.CheckOnClick = true;
        _list.IntegralHeight = false;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.BackColor = Theme.Card;
        _list.ForeColor = Theme.Ink;
        _list.Font = Theme.BodyScaled(9.6f);
        _list.ItemCheck += OnItemCheck;
        Controls.Add(_list);

        _countLabel.Font = Theme.BoldScaled(9.4f);
        Controls.Add(_countLabel);

        _okButton.Text = L.T("sd.apps.picker.ok");
        _okButton.Font = Theme.BoldScaled(9.8f);
        _okButton.DialogResult = DialogResult.OK;
        Controls.Add(_okButton);

        _cancelButton.Text = L.T("s3.cancel");
        _cancelButton.Font = Theme.BodyScaled(9.6f);
        _cancelButton.DialogResult = DialogResult.Cancel;
        Controls.Add(_cancelButton);

        AcceptButton = _okButton;
        CancelButton = _cancelButton;

        PopulateList();
    }

    public IReadOnlyCollection<string> SelectedIds => _selected;

    private void FillCategories()
    {
        var present = _catalog.Select(app => app.CategoryKey).Distinct().ToHashSet();
        var keys = new List<string> { HomebrewCategories.All };
        keys.AddRange(HomebrewCategories.Order.Where(present.Contains));
        if (present.Contains("other") && !keys.Contains("other"))
        {
            keys.Add("other");
        }

        _syncing = true;
        _categoryCombo.Items.Clear();
        foreach (var key in keys)
        {
            _categoryCombo.Items.Add(L.T("apps.cat." + key));
        }

        _categoryCombo.SelectedIndex = 0;
        _syncing = false;
    }

    private void OnCategoryChanged(object? sender, EventArgs e)
    {
        if (_syncing)
        {
            return;
        }

        var text = _categoryCombo.SelectedItem?.ToString() ?? string.Empty;
        var key = new[] { HomebrewCategories.All }
            .Concat(HomebrewCategories.Order)
            .Concat(new[] { "other" })
            .FirstOrDefault(candidate => L.T("apps.cat." + candidate) == text);
        _category = key ?? HomebrewCategories.All;
        PopulateList();
    }

    private void PopulateList()
    {
        var search = _searchBox.Text.Trim();
        _visible.Clear();
        foreach (var app in _catalog)
        {
            if (_category != HomebrewCategories.All && app.CategoryKey != _category)
            {
                continue;
            }

            if (search.Length > 0 &&
                !app.Name.Contains(search, StringComparison.OrdinalIgnoreCase) &&
                !app.SourceText.Contains(search, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _visible.Add(app);
        }

        _syncing = true;
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var app in _visible)
            {
                var cat = L.T("apps.cat." + app.CategoryKey);
                var label = $"{app.Name}  [{cat}]  ({app.SourceText})";
                _list.Items.Add(label, _selected.Contains(app.Id));
            }
        }
        finally
        {
            _list.EndUpdate();
            _syncing = false;
        }

        UpdateCountLabel();
    }

    private void OnItemCheck(object? sender, ItemCheckEventArgs e)
    {
        if (_syncing || e.Index < 0 || e.Index >= _visible.Count)
        {
            return;
        }

        var id = _visible[e.Index].Id;
        if (e.NewValue == CheckState.Checked)
        {
            _selected.Add(id);
        }
        else
        {
            _selected.Remove(id);
        }

        BeginInvoke(new Action(UpdateCountLabel));
    }

    private void UpdateCountLabel()
    {
        _countLabel.Text = L.F("sd.apps.picker.selectedCount", _selected.Count);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var margin = Theme.S(18);
        var width = ClientSize.Width - margin * 2;
        var y = margin;

        if (Controls["note"] is Label note)
        {
            var noteHeight = Math.Max(Theme.S(20), StackLayout.Measure(note.Text, width, note.Font));
            note.Bounds = new Rectangle(margin, y, width, noteHeight);
            y = note.Bottom + Theme.S(10);
        }

        var catWidth = Theme.S(148);
        var rowHeight = Theme.S(28);
        _categoryCombo.Bounds = new Rectangle(margin, y, catWidth, rowHeight);
        _searchBox.Bounds = new Rectangle(margin + catWidth + Theme.S(8), y, Math.Max(Theme.S(120), width - catWidth - Theme.S(8)), rowHeight);
        y += rowHeight + Theme.S(8);

        var actionHeight = Theme.S(28);
        var selectAllW = Theme.S(172);
        var clearAllW = Theme.S(116);
        _selectAllButton.Bounds = new Rectangle(margin, y, selectAllW, actionHeight);
        _clearAllButton.Bounds = new Rectangle(_selectAllButton.Right + Theme.S(8), y, clearAllW, actionHeight);
        y += actionHeight + Theme.S(10);

        var footerHeight = Theme.S(48);
        var listHeight = Math.Max(Theme.S(120), ClientSize.Height - y - footerHeight - margin);
        _list.Bounds = new Rectangle(margin, y, width, listHeight);

        var footerY = ClientSize.Height - margin - Theme.S(36);
        var okW = Theme.S(110);
        var cancelW = Theme.S(100);
        _okButton.Bounds = new Rectangle(ClientSize.Width - margin - okW, footerY, okW, Theme.S(36));
        _cancelButton.Bounds = new Rectangle(_okButton.Left - Theme.S(10) - cancelW, footerY, cancelW, Theme.S(36));
        _countLabel.Bounds = new Rectangle(margin, footerY + Theme.S(8), Math.Max(Theme.S(120), _cancelButton.Left - margin - Theme.S(12)), Theme.S(22));
    }
}
