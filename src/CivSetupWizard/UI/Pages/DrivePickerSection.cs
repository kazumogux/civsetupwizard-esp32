using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.Localization;
using CivSetup.Core.SdCard;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// 「SD準備」「exFATファイル」「Express再配置」の 3 ページで共通利用する
/// ドライブ列挙・安全フィルタリング・OwnerDraw 選択 UI。
/// コンパクト表示モードでは 1 行バー（対象SD＋[ドライブを変更]）に圧縮できる。
/// </summary>
internal sealed class DrivePickerSection
{
    private readonly List<DriveCandidate> _allDrives = new();
    private List<DriveCandidate> _drives = new();
    private int _selectedIndex = -1;
    private bool _showAllDrives;
    private bool _syncingCombo;
    private bool _expanded;
    private Msg? _driveNotice;
    private ComboBox? _combo;

    public static string? SystemRoot => Path.GetPathRoot(Environment.SystemDirectory);

    public DriveCandidate? SelectedDrive =>
        _selectedIndex >= 0 && _selectedIndex < _drives.Count ? _drives[_selectedIndex] : null;

    public bool ShowAllDrives => _showAllDrives;

    public Msg? DriveNotice => _driveNotice;

    public bool HasCandidate => _drives.Any(d =>
        DriveFilter.Classify(d, SystemRoot) == DriveCategory.Candidate);

    /// <summary>
    /// ドライブ列挙と状態読み取り。応答の遅いドライブ（SD リーダー等）で
    /// 長時間ブロックし得るため、UI スレッドから直接呼ばず、
    /// Task.Run の中から呼ぶこと（状態の読み書きだけを行う）。
    /// </summary>
    public void Rescan(string? preferredRootPath = null)
    {
        var previousRoot = preferredRootPath ?? SelectedDrive?.RootPath;
        _allDrives.Clear();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                _allDrives.Add(new DriveCandidate(
                    drive.RootDirectory.FullName,
                    drive.IsReady ? drive.VolumeLabel : string.Empty,
                    drive.DriveType.ToString(),
                    drive.IsReady ? drive.DriveFormat : string.Empty,
                    drive.IsReady ? drive.TotalSize : 0,
                    drive.IsReady ? drive.AvailableFreeSpace : 0,
                    drive.IsReady));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 読めないドライブは候補から外す。
            }
        }

        _driveNotice = null;
        ApplyFilter(previousRoot);
    }

    public void ApplyFilter(string? preserveRootPath)
    {
        _drives = DriveFilter.Filter(_allDrives, SystemRoot, _showAllDrives).ToList();
        _selectedIndex = DriveFilter.ResolveSelection(_drives, SystemRoot, preserveRootPath);
        if (!string.IsNullOrEmpty(preserveRootPath) && _selectedIndex < 0)
        {
            _driveNotice = Msg.Of("sd.drive.selectionCleared");
        }
    }

    /// <summary>
    /// ドライブ選択 UI を積む。compactWhenSelected=true で既にドライブ選択済みなら
    /// 1 行サマリーバー＋「ドライブを変更」ボタンに圧縮する。
    /// </summary>
    public void Build(
        StackLayout stack,
        bool disabled,
        bool compactWhenSelected,
        string infoText,
        Color infoColor,
        Action onDriveChanged,
        Action onRescanRequested,
        Action onRebuildRequested)
    {
        if (compactWhenSelected && SelectedDrive is { } current && !_expanded)
        {
            var barY = stack.Y;
            var bar = new Panel
            {
                BackColor = Theme.Subtle,
            };
            var summary = Theme.Label(
                L.F("sd.drive.compact", DriveText(current)),
                9.2f, FontStyle.Bold, Theme.Ink);
            summary.BackColor = Theme.Subtle;
            summary.AutoEllipsis = true;
            summary.Bounds = new Rectangle(12, 10, stack.Width - 154, 22);
            bar.Controls.Add(summary);

            var changeBtn = Theme.SecondaryButton(L.T("sd.drive.change"));
            changeBtn.Bounds = new Rectangle(stack.Width - 134, 6, 124, 30);
            changeBtn.Enabled = !disabled;
            changeBtn.Click += (_, _) =>
            {
                _expanded = true;
                onRebuildRequested();
            };
            bar.Controls.Add(changeBtn);

            stack.AddAt(bar, new Rectangle(0, barY, stack.Width, 42), 6);

            var compactInfo = Theme.Label(infoText, 8.8f, FontStyle.Regular, infoColor);
            stack.Add(compactInfo, Math.Max(20, StackLayout.Measure(compactInfo.Text, stack.Width, compactInfo.Font)), 8);
            return;
        }

        var rowY = stack.Y;
        var caption = Theme.Label(L.T("sd.drive.label"), 9.2f);
        caption.Bounds = new Rectangle(0, rowY + 7, 86, 22);
        stack.AddAt(caption, caption.Bounds, 0);

        const int rescanWidth = 176;
        var comboLeft = 90;
        var comboWidth = Math.Max(180, stack.Width - comboLeft - rescanWidth - 8);

        _combo = Theme.Combo();
        _combo.DrawMode = DrawMode.OwnerDrawFixed;
        _combo.ItemHeight = 24;
        foreach (var drive in _drives)
        {
            _combo.Items.Add(DriveItemText(drive));
        }

        _syncingCombo = true;
        _combo.SelectedIndex = SelectedDrive is null ? -1 : _selectedIndex;
        _syncingCombo = false;
        _combo.Bounds = new Rectangle(comboLeft, rowY, comboWidth, 28);
        _combo.DrawItem += OnDrawItem;
        _combo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingCombo || _combo is null)
            {
                return;
            }

            var index = _combo.SelectedIndex;
            if (index >= 0 && index < _drives.Count &&
                !DriveFilter.IsSelectable(_drives[index], SystemRoot))
            {
                var drive = _drives[index];
                _driveNotice = Msg.Of(
                    "sd.drive.unselectable",
                    SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
                    L.T(ReasonKey(DriveFilter.Classify(drive, SystemRoot))));
                onRebuildRequested();
                return;
            }

            _selectedIndex = index;
            _driveNotice = null;
            onDriveChanged();
        };
        _combo.Enabled = !disabled;
        stack.AddAt(_combo, _combo.Bounds, 0);

        var rescan = Theme.SecondaryButton(L.T("sd.drive.rescan"));
        rescan.Bounds = new Rectangle(stack.Width - rescanWidth, rowY, rescanWidth, 32);
        rescan.Enabled = !disabled;
        rescan.Click += (_, _) => onRescanRequested();
        stack.AddAt(rescan, rescan.Bounds, 0);
        stack.Space(rowY + 38 - stack.Y);

        var showAllRowY = stack.Y;
        var showAllBox = Theme.CheckBox(L.T("sd.drive.showAll"));
        showAllBox.Checked = _showAllDrives;
        showAllBox.Enabled = !disabled;
        showAllBox.CheckedChanged += (_, _) =>
        {
            _showAllDrives = showAllBox.Checked;
            _driveNotice = null;
            ApplyFilter(SelectedDrive?.RootPath);
            onDriveChanged();
        };
        stack.AddAt(showAllBox, new Rectangle(0, showAllRowY, stack.Width - (compactWhenSelected && _expanded ? 96 : 0), 26), 0);

        if (compactWhenSelected && _expanded && SelectedDrive is not null)
        {
            var doneBtn = Theme.SecondaryButton(L.T("sd.drive.hidePicker"));
            doneBtn.Bounds = new Rectangle(stack.Width - 88, showAllRowY - 2, 88, 28);
            doneBtn.Enabled = !disabled;
            doneBtn.Click += (_, _) =>
            {
                _expanded = false;
                onRebuildRequested();
            };
            stack.AddAt(doneBtn, doneBtn.Bounds, 0);
        }

        stack.Space(showAllRowY + 30 - stack.Y);

        var info = Theme.Label(infoText, 8.9f, FontStyle.Regular, infoColor);
        stack.Add(info, Math.Max(20, StackLayout.Measure(info.Text, stack.Width, info.Font)), 8);
    }

    /// <summary>ドライブ表示の統一表記: E:（容量 64GB / 空き xxGB、FAT32、ラベル）。</summary>
    public static string DriveText(DriveCandidate drive) => L.F(
        "sd.drive.summary",
        SdFormat.DriveLetter(drive.RootPath) ?? drive.RootPath,
        ReleaseSource.FormatBytes(drive.TotalSize),
        ReleaseSource.FormatBytes(drive.FreeSpace),
        string.IsNullOrWhiteSpace(drive.FileSystem) ? "-" : drive.FileSystem,
        string.IsNullOrWhiteSpace(drive.Label) ? "-" : drive.Label);

    public static string DriveItemText(DriveCandidate drive)
    {
        var category = DriveFilter.Classify(drive, SystemRoot);
        return category is DriveCategory.Candidate or DriveCategory.Fixed
            ? DriveText(drive)
            : DriveText(drive) + " — " + L.F("sd.drive.cannotSelect", L.T(ReasonKey(category)));
    }

    public static string ReasonKey(DriveCategory category) => category switch
    {
        DriveCategory.System => "sd.drive.reason.system",
        DriveCategory.Network => "sd.drive.reason.network",
        DriveCategory.NoMedia => "sd.drive.reason.noMedia",
        _ => "sd.drive.reason.other",
    };

    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _drives.Count)
        {
            return;
        }

        var drive = _drives[e.Index];
        var selectable = DriveFilter.IsSelectable(drive, SystemRoot);
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(
            selected ? SystemColors.Highlight : SystemColors.Window);
        e.Graphics.FillRectangle(background, e.Bounds);
        var fore = !selectable
            ? SystemColors.GrayText
            : selected ? SystemColors.HighlightText : Theme.Ink;
        TextRenderer.DrawText(
            e.Graphics,
            DriveItemText(drive),
            _combo?.Font ?? Theme.Body(9.5f),
            new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 4, e.Bounds.Height),
            fore,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }
}
