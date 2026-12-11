using System.Drawing;
using System.Windows.Forms;
using CivSetup.Core;
using CivSetup.Core.ExFat;
using CivSetup.Core.Localization;
using CivSetup.Core.Settings;

namespace CivSetupWizard.UI.Pages;

/// <summary>
/// exFAT 付随ファイル（prod.keys / nx1_fw/ / firmwares/NX2_23_0_1/）の
/// 選択 UI。「6 exFATファイル」（SD 経由の配置）と「9 exFAT」（FTP 経由の送信）で共用する。
/// 選択パスは settings.json に記憶する（prod.keys はパスだけ。
/// 鍵の中身は表示・ログ・設定に保存しない）。
/// NX2 アプリと同じ「ラベル + パス欄 + 参照…」行で選ぶ。
/// パス欄を空にすれば、その種別は配置・送信しない（不足として明示される）。
/// </summary>
internal sealed class ExFatCompanionPicker
{
    private readonly SettingsStore _settings = SettingsStore.CreateDefault();
    private readonly Dictionary<ExFatCompanionKind, string?> _paths = new();
    private readonly Dictionary<ExFatCompanionKind, bool> _included = new();

    public ExFatCompanionPicker()
    {
        _paths[ExFatCompanionKind.ProdKeys] = _settings.LoadProdKeysPath();
        _paths[ExFatCompanionKind.Nx1Firmware] = _settings.LoadNx1FirmwarePath();
        _paths[ExFatCompanionKind.Nx2Firmware] = _settings.LoadNx2FirmwarePath();
        foreach (var kind in ExFatCompanions.All)
        {
            _included[kind] = !string.IsNullOrWhiteSpace(_paths[kind]);
        }
    }

    /// <summary>配置・送信対象の選択（チェック済みかつ選択済みだけ。未対象は null）。</summary>
    public IReadOnlyDictionary<ExFatCompanionKind, string?> Selections =>
        ExFatCompanions.All.ToDictionary(
            kind => kind,
            kind => _included[kind] ? _paths[kind] : null);

    /// <summary>現在の選択から配置計画を作る（不足は MissingKinds に残る）。</summary>
    public ExFatCompanionPlan? TryPlan(out Msg error) =>
        ExFatCompanions.TryPlan(Selections, out error);

    public void Build(StackLayout stack, Control owner, bool disabled, Action onChanged)
    {
        stack.AddSection(L.T("sd.companion.title"), 4);
        stack.AddSmall(L.T("sd.companion.note"), 6);
        foreach (var kind in ExFatCompanions.All)
        {
            BuildRow(stack, owner, disabled, onChanged, kind);
        }

        var plan = TryPlan(out _);
        var included = plan?.IncludedKinds ?? Array.Empty<ExFatCompanionKind>();
        var missing = plan?.MissingKinds ?? ExFatCompanions.All;
        var summary = L.F(
            "sd.companion.summary",
            included.Count == 0
                ? L.T("sd.companion.none")
                : string.Join(", ", included.Select(ExFatCompanions.DisplayName)),
            missing.Count == 0
                ? L.T("sd.companion.none")
                : string.Join(", ", missing.Select(ExFatCompanions.DisplayName)));
        var label = Theme.Label(
            summary, 9f, FontStyle.Bold,
            missing.Count == 0 ? Theme.Accent : Theme.Danger);
        stack.Add(label, Math.Max(20, StackLayout.Measure(summary, stack.Width, label.Font)), 8);
    }

    private void BuildRow(
        StackLayout stack,
        Control owner,
        bool disabled,
        Action onChanged,
        ExFatCompanionKind kind)
    {
        var labelKey = kind switch
        {
            ExFatCompanionKind.ProdKeys => "sd.companion.prodkeys.label",
            ExFatCompanionKind.Nx1Firmware => "sd.companion.nx1.label",
            _ => "sd.companion.nx2.label",
        };
        PathPickerRow.Add(
            stack,
            L.T(labelKey),
            _included[kind] ? _paths[kind] : null,
            disabled,
            () => Pick(owner, kind, onChanged),
            path =>
            {
                if (string.Equals(path, _included[kind] ? _paths[kind] : null,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                _paths[kind] = path;
                _included[kind] = path is not null;
                SavePath(kind, path ?? string.Empty);
                onChanged();
            });

        if (kind == ExFatCompanionKind.ProdKeys)
        {
            var warn = Theme.Label(
                L.T("sd.companion.prodkeys.warn"), 8.6f, FontStyle.Regular, Theme.Danger);
            stack.Add(warn, Math.Max(20, StackLayout.Measure(warn.Text, stack.Width, warn.Font)), 4);
        }

        var check = ExFatCompanions.Check(kind, _included[kind] ? _paths[kind] : null);
        var text = check.Ok
            ? kind == ExFatCompanionKind.Nx2Firmware
                ? L.F(
                    "sd.companion.okNca",
                    Path.GetFileName(_paths[kind]!.TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    check.FileCount,
                    ReleaseSource.FormatBytes(check.TotalBytes),
                    check.NcaCount,
                    check.RelativePath)
                : L.F(
                    "sd.companion.ok",
                    Path.GetFileName(_paths[kind]!.TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                    check.FileCount,
                    ReleaseSource.FormatBytes(check.TotalBytes),
                    check.RelativePath)
            : L.F("sd.companion.missing", ExFatCompanions.DisplayName(kind));
        var status = Theme.Label(
            text, 8.6f, FontStyle.Regular, check.Ok ? Theme.Accent : Theme.Danger);
        stack.Add(status, Math.Max(20, StackLayout.Measure(text, stack.Width, status.Font)), 8);
    }

    private void Pick(Control owner, ExFatCompanionKind kind, Action onChanged)
    {
        string? picked = null;
        if (ExFatCompanions.IsDirectory(kind))
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = ExFatCompanions.DisplayName(kind),
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false,
            };
            if (!string.IsNullOrWhiteSpace(_paths[kind]) && Directory.Exists(_paths[kind]))
            {
                dialog.SelectedPath = _paths[kind]!;
            }

            if (dialog.ShowDialog(owner) == DialogResult.OK)
            {
                picked = dialog.SelectedPath;
            }
        }
        else
        {
            using var dialog = new OpenFileDialog
            {
                Title = "prod.keys",
                Filter = "prod.keys|prod.keys|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false,
            };
            if (dialog.ShowDialog(owner) == DialogResult.OK)
            {
                picked = dialog.FileName;
            }
        }

        if (picked is null)
        {
            return;
        }

        _paths[kind] = picked;
        _included[kind] = true;
        SavePath(kind, picked);
        onChanged();
    }

    private void SavePath(ExFatCompanionKind kind, string path)
    {
        // パスだけを記憶する（prod.keys の中身は保存しない）。
        switch (kind)
        {
            case ExFatCompanionKind.ProdKeys:
                _settings.TrySaveProdKeysPath(path, out _);
                break;
            case ExFatCompanionKind.Nx1Firmware:
                _settings.TrySaveNx1FirmwarePath(path, out _);
                break;
            default:
                _settings.TrySaveNx2FirmwarePath(path, out _);
                break;
        }
    }
}
