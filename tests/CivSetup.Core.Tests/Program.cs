using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using CivSetup.Core;
using CivSetup.Core.Autoloader;
using CivSetup.Core.Esp32;
using CivSetup.Core.Downloads;
using CivSetup.Core.ExFat;
using CivSetup.Core.SdCard;
using CivSetup.Core.Homebrew;
using CivSetup.Core.Localization;
using CivSetup.Core.Placement;
using CivSetup.Core.Settings;
using CivSetupWizard.Services;

namespace CivSetup.Core.Tests;

/// <summary>
/// 依存パッケージを使わない小さなテストランナー。
/// WinForms に依存しないロジック（Core/ と一部 Services）を Linux 上で検証する。
/// </summary>
internal static class Program
{
    private static int _passed;
    private static readonly List<string> _failures = new();

    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        L.SetLanguage(AppLanguage.Japanese);

        Section("LanguageDetector");

        Test("UI 言語 ID 0x0411（ja-JP）は日本語", () =>
        {
            Equal(AppLanguage.Japanese, LanguageDetector.Detect(0x0411, CultureInfo.GetCultureInfo("en-US")), "0x0411");
        });

        Test("UI 言語 ID 0x0409（en-US）は英語", () =>
        {
            Equal(AppLanguage.English, LanguageDetector.Detect(0x0409, CultureInfo.GetCultureInfo("ja-JP")), "0x0409");
        });

        Test("日本語の別サブ言語（0x0411 以外の下位ビット）も日本語", () =>
        {
            // 0x0411 のプライマリ言語 (0x11) を持つ ID
            Equal(AppLanguage.Japanese, LanguageDetector.Detect(0x0411, CultureInfo.InvariantCulture), "ja-JP");
            True(LanguageDetector.IsJapaneseLanguageId(0x0411), "0x0411 is ja");
            True(LanguageDetector.IsJapaneseLanguageId(0x0011), "0x0011 is ja");
            False(LanguageDetector.IsJapaneseLanguageId(0x0409), "0x0409 is not ja");
        });

        Test("取得失敗（null）時は InstalledUICulture で判定する", () =>
        {
            Equal(AppLanguage.Japanese, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("ja-JP")), "ja fallback");
            Equal(AppLanguage.English, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("en-US")), "en fallback");
            Equal(AppLanguage.English, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("de-DE")), "de fallback");
            Equal(AppLanguage.English, LanguageDetector.Detect(null, CultureInfo.InvariantCulture), "invariant fallback");
        });

        Test("保存済みの設定は OS 判定より優先される", () =>
        {
            Equal(AppLanguage.English, LanguageDetector.Resolve(AppLanguage.English, 0x0411, CultureInfo.GetCultureInfo("ja-JP")), "saved en");
            Equal(AppLanguage.Japanese, LanguageDetector.Resolve(AppLanguage.Japanese, 0x0409, CultureInfo.GetCultureInfo("en-US")), "saved ja");
            Equal(AppLanguage.English, LanguageDetector.Resolve(null, 0x0409, CultureInfo.GetCultureInfo("ja-JP")), "no saved");
        });

        Test("P/Invoke 不可の環境でも例外にならず既定言語を返す", () =>
        {
            var language = LanguageDetector.DetectFromOs();
            True(Enum.IsDefined(language), "detected");
        });

        Test("6 言語以外はすべて英語にフォールバックし、0 やカスタムカルチャでも正しく判定する", () =>
        {
            // 非対応言語 ID（仏・独・露・伊・アラビア語など）→ 英語
            Equal(AppLanguage.English, LanguageDetector.Detect(0x040C, CultureInfo.InvariantCulture), "fr-FR id -> en");
            Equal(AppLanguage.English, LanguageDetector.Detect(0x0407, CultureInfo.InvariantCulture), "de-DE id -> en");
            Equal(AppLanguage.English, LanguageDetector.Detect(0x0419, CultureInfo.InvariantCulture), "ru-RU id -> en");
            Equal(AppLanguage.English, LanguageDetector.Detect(0x0410, CultureInfo.InvariantCulture), "it-IT id -> en");

            // UI 言語 ID が 0 のときは CultureInfo フォールバック（カスタム LCID 含む）
            Equal(AppLanguage.Japanese, LanguageDetector.Detect(0, CultureInfo.GetCultureInfo("ja-JP")), "0 -> ja-JP");
            Equal(AppLanguage.Chinese, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("zh-Hans")), "zh-Hans -> zh");
            Equal(AppLanguage.Spanish, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("es-419")), "es-419 -> es");
            Equal(AppLanguage.Portuguese, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("pt-PT")), "pt-PT -> pt");
            Equal(AppLanguage.Korean, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("ko-KR")), "ko-KR -> ko");
            Equal(AppLanguage.English, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("fr-FR")), "fr-FR -> en");
            Equal(AppLanguage.English, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("th-TH")), "th-TH -> en");
        });

        Section("Strings（リソース表）");

        Test("ja と en のキー集合が完全に一致する", () =>
        {
            var ja = Strings.Ja.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            var en = Strings.En.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();

            Equal(ja.Length, en.Length, "key count");
            for (var i = 0; i < ja.Length; i++)
            {
                Equal(ja[i], en[i], $"key #{i}");
            }
        });

        Test("すべてのキーに ja / en 両方の非空文字列がある", () =>
        {
            foreach (var pair in Strings.Ja)
            {
                True(!string.IsNullOrWhiteSpace(pair.Value), $"ja:{pair.Key}");
                True(Strings.En.TryGetValue(pair.Key, out var english), $"en missing: {pair.Key}");
                True(!string.IsNullOrWhiteSpace(english), $"en empty: {pair.Key}");
            }

            foreach (var pair in Strings.En)
            {
                True(!string.IsNullOrWhiteSpace(pair.Value), $"en:{pair.Key}");
                True(Strings.Ja.ContainsKey(pair.Key), $"ja missing: {pair.Key}");
            }
        });

        Test("キー数が想定以上にある（空テーブル検出）", () =>
        {
            True(Strings.Ja.Count >= 100, $"key count = {Strings.Ja.Count}");
        });

        Test("ja / en / es / zh / pt / ko のキー集合が完全に一致し全て非空", () =>
        {
            var tables = new[] { Strings.Ja, Strings.En, Strings.Es, Strings.Zh, Strings.Pt, Strings.Ko };
            var reference = tables[0].Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            foreach (var table in tables)
            {
                var keys = table.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
                Equal(reference.Length, keys.Length, "key count");
                for (var i = 0; i < keys.Length; i++)
                {
                    Equal(reference[i], keys[i], $"key #{i}");
                    True(!string.IsNullOrWhiteSpace(table[keys[i]]), $"empty: {keys[i]}");
                }
            }
        });

        Test("es / zh / pt の言語判定・コード・保存値", () =>
        {
            Equal(AppLanguage.Spanish, LanguageDetector.Detect(0x0C0A, CultureInfo.InvariantCulture), "es-ES id");
            Equal(AppLanguage.Chinese, LanguageDetector.Detect(0x0804, CultureInfo.InvariantCulture), "zh-CN id");
            Equal(AppLanguage.Spanish, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("es-MX")), "es fallback");
            Equal(AppLanguage.Chinese, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("zh-CN")), "zh fallback");
            Equal("es", AppLanguage.Spanish.Code(), "es code");
            Equal("zh", AppLanguage.Chinese.Code(), "zh code");
            Equal(AppLanguage.Spanish, AppLanguageExtensions.ParseCode("es-MX"), "parse es-MX");
            Equal(AppLanguage.Chinese, AppLanguageExtensions.ParseCode("zh-Hans"), "parse zh-Hans");
            Equal(AppLanguage.Spanish, SettingsStore.ParseLanguage("""{ "language": "es" }"""), "saved es");
            Equal(AppLanguage.Chinese, SettingsStore.ParseLanguage("""{ "language": "zh" }"""), "saved zh");
            Equal(AppLanguage.Portuguese, LanguageDetector.Detect(0x0416, CultureInfo.InvariantCulture), "pt-BR id");
            Equal(AppLanguage.Portuguese, LanguageDetector.Detect(0x0816, CultureInfo.InvariantCulture), "pt-PT id");
            Equal(AppLanguage.Portuguese, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("pt-BR")), "pt fallback");
            Equal("pt", AppLanguage.Portuguese.Code(), "pt code");
            Equal("Português", AppLanguage.Portuguese.DisplayName(), "pt display");
            Equal(AppLanguage.Portuguese, AppLanguageExtensions.ParseCode("pt"), "parse pt");
            Equal(AppLanguage.Portuguese, AppLanguageExtensions.ParseCode("pt-BR"), "parse pt-BR");
            Equal(AppLanguage.Portuguese, AppLanguageExtensions.ParseCode("pt-PT"), "parse pt-PT");
            Equal(AppLanguage.Portuguese, SettingsStore.ParseLanguage("""{ "language": "pt" }"""), "saved pt");
            Equal(AppLanguage.Korean, LanguageDetector.Detect(0x0412, CultureInfo.InvariantCulture), "ko-KR id");
            Equal(AppLanguage.Korean, LanguageDetector.Detect(null, CultureInfo.GetCultureInfo("ko-KR")), "ko fallback");
            Equal("ko", AppLanguage.Korean.Code(), "ko code");
            Equal("한국어", AppLanguage.Korean.DisplayName(), "ko display");
            Equal(AppLanguage.Korean, AppLanguageExtensions.ParseCode("ko"), "parse ko");
            Equal(AppLanguage.Korean, AppLanguageExtensions.ParseCode("ko-KR"), "parse ko-KR");
            Equal(AppLanguage.Korean, SettingsStore.ParseLanguage("""{ "language": "ko" }"""), "saved ko");
        });

        Test("表示倍率（許可値・循環・上下限・設定値）", () =>
        {
            Equal(100, UiScale.Normalize(100), "100");
            Equal(200, UiScale.Normalize(200), "200");
            Equal(100, UiScale.Normalize(175), "unknown -> 100");
            Equal(100, UiScale.Parse(null), "null -> 100");
            Equal(150, UiScale.Parse("150%"), "parse 150%");
            Equal(125, UiScale.Next(100), "next 100");
            Equal(100, UiScale.Next(200), "next wraps");
            Equal(200, UiScale.StepUp(200), "step up stops at max");
            Equal(100, UiScale.StepDown(100), "step down stops at min");
            Equal(150, SettingsStore.ParseUiScalePercent("""{ "uiScale": "150" }"""), "saved scale");
            Equal(100, SettingsStore.ParseUiScalePercent("{}"), "no scale -> 100");
        });

        Test("表示倍率（論理サイズで覚えて倍率を戻すと元の大きさ）", () =>
        {
            // 既定 1016x739（枠込み外寸）→ 200% → 100% で正確に戻る。
            var (logicalWidth, logicalHeight) = UiScale.ToLogical(1016, 739, 100);
            Equal((2032, 1478),
                UiScale.ToActual(logicalWidth, logicalHeight, 200, 1520, 1080, 3840, 2160),
                "100 -> 200");
            Equal((1016, 739),
                UiScale.ToActual(logicalWidth, logicalHeight, 100, 760, 540, 1920, 1080),
                "200 -> 100 restores");

            // 200% で作業領域にクランプされても論理サイズは保持され、
            // 100% に戻すとクランプ前の大きさに戻る（比率リサイズだと
            // クランプ分だけ縮んだままになる不具合の回帰テスト）。
            Equal((1920, 1080),
                UiScale.ToActual(logicalWidth, logicalHeight, 200, 1520, 1080, 1920, 1080),
                "200 clamped to working area");
            Equal((1016, 739),
                UiScale.ToActual(logicalWidth, logicalHeight, 100, 760, 540, 1920, 1080),
                "clamp does not shrink logical size");

            // 手動リサイズした大きさはどの倍率でも論理サイズとして保持される。
            var (resizedWidth, resizedHeight) = UiScale.ToLogical(1800, 1200, 150);
            Equal((1200, 800),
                UiScale.ToActual(resizedWidth, resizedHeight, 100, 760, 540, 1920, 1080),
                "manual resize at 150 -> 100");
            Equal((1800, 1200),
                UiScale.ToActual(resizedWidth, resizedHeight, 150, 1140, 810, 2560, 1440),
                "manual resize roundtrip at 150");

            // 最小サイズ（倍率適用済み）より小さくはならない。
            Equal((1520, 1080),
                UiScale.ToActual(760, 540, 200, 1520, 1080, 3840, 2160),
                "minimum size scaled");
        });

        Test("表示倍率（本文は寸法だけでなくフォントも拡大する）", () =>
        {
            // Control.Scale はフォントを拡大しない。本文を寸法だけ拡大すると
            // 文字が 100% のまま相対的に小さく見える（200% で顕著だった）ため、
            // WizardPage は Theme.ScaleBodyControl 経由で拡大し、その中で
            // ツリー全体のフォントと ComboBox.ItemHeight も拡大すること。
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var wizardPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "WizardPage.cs"));
            True(wizardPage.Contains("Theme.ScaleBodyControl(control)", StringComparison.Ordinal),
                "body scaled via ScaleBodyControl");
            False(wizardPage.Contains("control.Scale(", StringComparison.Ordinal),
                "no bare Control.Scale in WizardPage");
            var theme = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Theme.cs"));
            True(theme.Contains("font.Size * factor", StringComparison.Ordinal),
                "font size scaled");
            True(theme.Contains("combo.ItemHeight", StringComparison.Ordinal),
                "combo item height scaled");
        });

        Test("exFAT 選択肢の順番と公開名・バージョン", () =>
        {
            foreach (var table in new[] { Strings.Ja, Strings.En, Strings.Es, Strings.Zh, Strings.Pt, Strings.Ko })
            {
                var body = table["exfat.step3.body"];
                True(body.Contains("[A] Install exFAT / Firmware from SD (100% offline)", StringComparison.Ordinal), "step A");
                True(body.Contains("Transfer OK! Apply now via the official updater?", StringComparison.Ordinal), "confirm");
                True(body.Contains("[A] Confirm", StringComparison.Ordinal), "confirm A");
                True(body.Contains("SUCCESS! BootImagePackageExFat flashed", StringComparison.Ordinal), "success");
                True(body.Contains("[+] Exit", StringComparison.Ordinal), "exit");
                True(table["app.brand"].Contains("CivSetupWizard - ESP32", StringComparison.Ordinal), "brand");
            }

            Equal("v1.1.0", AppVersion.Display, "version display");
        });

        Test("参照元の記事に関する語が文言に残っていない", () =>
        {
            foreach (var table in new[] { Strings.Ja, Strings.En })
            {
                foreach (var pair in table)
                {
                    False(pair.Value.Contains("記事", StringComparison.Ordinal), $"{pair.Key} contains 記事");
                    False(pair.Value.Contains("blogspot", StringComparison.OrdinalIgnoreCase), $"{pair.Key} contains blogspot");
                    False(pair.Value.Contains("元記事", StringComparison.Ordinal), $"{pair.Key} contains 元記事");
                }
            }
        });

        Test("言語切替で文言が切り替わる", () =>
        {
            L.SetLanguage(AppLanguage.Japanese);
            Equal("次へ", L.T("nav.next"), "ja next");
            L.SetLanguage(AppLanguage.English);
            Equal("Next", L.T("nav.next"), "en next");
            L.SetLanguage(AppLanguage.Japanese);
            Equal("次へ", L.T("nav.next"), "back to ja");
        });

        Test("書式付きメッセージを言語ごとに整形できる", () =>
        {
            L.SetLanguage(AppLanguage.Japanese);
            var ja = L.F("s3.detected", 2);
            True(ja.Contains("2", StringComparison.Ordinal), "ja contains number");

            L.SetLanguage(AppLanguage.English);
            var en = L.F("s3.detected", 2);
            True(en.Contains("2", StringComparison.Ordinal), "en contains number");
            True(en.Contains("Found", StringComparison.Ordinal), "en wording");
            L.SetLanguage(AppLanguage.Japanese);
        });

        Test("未知のキーは目立つ形で返す（取りこぼし検出）", () =>
        {
            var text = L.T("no.such.key");
            True(text.Contains("no.such.key", StringComparison.Ordinal), "shows key");
        });

        Section("SettingsStore");

        Test("保存した言語を読み戻せる", () =>
        {
            var path = TempPath();
            var store = new SettingsStore(path);
            True(store.TrySaveLanguage(AppLanguage.English, out var error), error ?? "save");
            Equal(AppLanguage.English, store.LoadLanguage(), "roundtrip");

            True(store.TrySaveLanguage(AppLanguage.Japanese, out error), error ?? "save ja");
            Equal(AppLanguage.Japanese, store.LoadLanguage(), "roundtrip ja");
            Cleanup(path);
        });

        Test("未保存（ファイル無し）なら null", () =>
        {
            var path = TempPath();
            Null(new SettingsStore(path).LoadLanguage(), "missing file");
        });

        Test("壊れた JSON は null（例外を投げない）", () =>
        {
            var path = TempPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{ this is not json");
            Null(new SettingsStore(path).LoadLanguage(), "broken json");
            Cleanup(path);
        });

        Test("未知の言語コードは null", () =>
        {
            Null(SettingsStore.ParseLanguage("""{ "language": "fr" }"""), "unknown code");
            Null(SettingsStore.ParseLanguage("""{ "other": "ja" }"""), "missing property");
            Null(SettingsStore.ParseLanguage(""), "empty");
            Equal(AppLanguage.Japanese, SettingsStore.ParseLanguage("""{ "language": "ja" }"""), "ja");
            Equal(AppLanguage.English, SettingsStore.ParseLanguage("""{ "language": "EN" }"""), "en case insensitive");
        });

        Test("保存すると親ディレクトリも作られる", () =>
        {
            var path = TempPath();
            var nested = Path.Combine(Path.GetDirectoryName(path)!, "nested", "settings.json");
            var store = new SettingsStore(nested);
            True(store.TrySaveLanguage(AppLanguage.English, out var error), error ?? "save");
            True(File.Exists(nested), "file created");
            Cleanup(path);
        });

        Test("prod.keys パスの保存/復元（言語と共存、欠落時 null）", () =>
        {
            var path = TempPath();
            var store = new SettingsStore(path);
            Null(store.LoadProdKeysPath(), "no saved path");
            True(store.TrySaveLanguage(AppLanguage.English, out var error), error ?? "save lang");
            True(store.TrySaveProdKeysPath(@"D:\keys\prod.keys", out error), error ?? "save path");
            Equal(@"D:\keys\prod.keys", store.LoadProdKeysPath(), "path roundtrip");
            Equal(AppLanguage.English, store.LoadLanguage(), "language preserved");
            True(store.TrySaveLanguage(AppLanguage.Japanese, out error), error ?? "save lang ja");
            Equal(@"D:\keys\prod.keys", store.LoadProdKeysPath(), "path preserved");
            // 設定ファイルにパスだけ入り、鍵らしい中身は入らない
            var json = File.ReadAllText(path);
            True(json.Contains("prodKeysPath"), "path key present");
            False(json.Contains("master_key"), "no key material");
            Cleanup(path);
            Null(new SettingsStore(path).LoadProdKeysPath(), "missing file null");
            Null(SettingsStore.ParseProdKeysPath("{ broken"), "broken json null");
            Null(SettingsStore.ParseProdKeysPath("""{ "language": "ja" }"""), "missing property null");
        });

        Test("旧保存先（LOCALAPPDATA）の設定を読み、保存で移行する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var roaming = Path.Combine(dir, "roaming", "settings.json");
            var legacy = Path.Combine(dir, "local", "settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, """{ "language": "en", "prodKeysPath": "D:\\old\\prod.keys" }""");
            try
            {
                var store = new SettingsStore(roaming, legacy);
                Equal(AppLanguage.English, store.LoadLanguage(), "legacy language");
                Equal(@"D:\old\prod.keys", store.LoadProdKeysPath(), "legacy path");
                True(store.TrySaveProdKeysPath(@"E:\new\prod.keys", out var error), error ?? "save");
                True(File.Exists(roaming), "roaming file created");
                Equal(AppLanguage.English, store.LoadLanguage(), "language migrated");
                Equal(@"E:\new\prod.keys", store.LoadProdKeysPath(), "new path wins");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Section("ESP32-S3（SLIP とパケット）");

        Test("SLIP は 0xC0 で囲み、0xC0 / 0xDB をエスケープする", () =>
        {
            var payload = new byte[] { 0x01, 0xC0, 0x02, 0xDB };
            var framed = SlipCodec.Encode(payload);

            Equal(Esp32Protocol.SlipEnd, framed[0], "start");
            Equal(Esp32Protocol.SlipEnd, framed[^1], "end");
            True(framed.Contains((byte)0xDB) && framed.Contains((byte)0xDD), "escape present");
            // 生の 0xC0 は前後の区切りだけ。
            Equal(2, framed.Count(b => b == Esp32Protocol.SlipEnd), "raw delimiters");

            var decoded = SlipCodec.Decode(framed.AsSpan(1, framed.Length - 2));
            True(decoded.SequenceEqual(payload), "roundtrip");
        });

        Test("SlipDecoder は連続した 2 パケットを切り出す", () =>
        {
            var first = SlipCodec.Encode(new byte[] { 0xAA, 0xBB });
            var second = SlipCodec.Encode(new byte[] { 0xCC });
            var decoder = new SlipDecoder();

            foreach (var value in first.Concat(second))
            {
                decoder.Feed(value);
            }

            True(decoder.TryTake()!.SequenceEqual(new byte[] { 0xAA, 0xBB }), "first");
            True(decoder.TryTake()!.SequenceEqual(new byte[] { 0xCC }), "second");
            Null(decoder.TryTake(), "no more");
        });

        Test("要求パケットのヘッダー（方向 / コマンド / 長さ / チェックサム）", () =>
        {
            var data = new byte[] { 0x01, 0x02 };
            var checksum = Esp32Packet.Checksum(data);
            Equal(0xEFu ^ 0x01u ^ 0x02u, checksum, "xor checksum");

            var packet = Esp32Packet.BuildRequest(Esp32Protocol.OpFlashData, data, checksum);
            Equal(Esp32Protocol.DirectionRequest, packet[0], "direction");
            Equal(Esp32Protocol.OpFlashData, packet[1], "op");
            Equal(2, (int)BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(2)), "size");
            Equal(checksum, BinaryPrimitives.ReadUInt32LittleEndian(packet.AsSpan(4)), "checksum");
            Equal(0x01, packet[8], "data0");
        });

        Test("応答パケットを解釈し、ステータス 2 バイトを分離する", () =>
        {
            var body = new byte[] { 0x11, 0x22, 0x00, 0x00 };
            var packet = new byte[8 + body.Length];
            packet[0] = Esp32Protocol.DirectionResponse;
            packet[1] = Esp32Protocol.OpReadReg;
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(2), (ushort)body.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), 0x1234_5678);
            body.CopyTo(packet.AsSpan(8));

            var response = Esp32Packet.ParseResponse(packet);
            NotNull(response, "parsed");
            Equal(0x1234_5678u, response!.Value, "value");
            Equal(4, response.Data.Length, "data length");
            Equal((byte)0x11, response.Data[0], "payload first");
            Equal((byte)0x00, response.Data[^1], "status last");

            Null(Esp32Packet.ParseResponse(packet.AsSpan(0, 6)), "short packet");
            packet[0] = 0x00;
            Null(Esp32Packet.ParseResponse(packet), "request direction");
        });

        Section("ESP32-S3（チップ判定と flash サイズ）");

        Test("GET_SECURITY_INFO の chip ID 9 を ESP32-S3 と判定", () =>
        {
            var bytes = new byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 9);
            var info = Esp32SecurityInfo.Parse(bytes);
            NotNull(info, "parsed");
            Equal(Esp32Chip.Esp32S3, info!.Chip, "chip");
            Null(Esp32SecurityInfo.Parse(new byte[10]), "short payload");
        });

        Test("別チップ（chip ID 5）は ESP32-S3 ではない", () =>
        {
            var bytes = new byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 5);
            Equal(Esp32Chip.Other, Esp32SecurityInfo.Parse(bytes)!.Chip, "chip");
        });

        Test("RDID の capacity から flash 容量を引く", () =>
        {
            // レジスタ値は esptool と同じく下位=manufacturer / 中位=type / 上位=capacity。
            Equal(16L * 1024 * 1024, Esp32FlashId.Parse(0x1840C8)!.SizeBytes, "16MB");
            Equal(8L * 1024 * 1024, Esp32FlashId.Parse(0x1740EF)!.SizeBytes, "8MB");
            Equal("0x1840C8", Esp32FlashId.Parse(0x1840C8)!.Hex, "hex");
            Null(Esp32FlashId.Parse(0x0540C8)!.SizeBytes, "unknown capacity");
            // 実機報告値: 0x184046 は capacity 0x18 = 16MB（manufacturer 0x46）。
            var reported = Esp32FlashId.Parse(0x184046)!;
            Equal(16L * 1024 * 1024, reported.SizeBytes, "reported 16MB");
            Equal((byte)0x46, reported.Manufacturer, "reported manufacturer");
            Equal((byte)0x18, reported.Capacity, "reported capacity");
        });

        Test("flash 表の 16MB は 0x18 / 0x38", () =>
        {
            Equal(16L * 1024 * 1024, Esp32Protocol.FlashSizes[0x18], "0x18");
            Equal(16L * 1024 * 1024, Esp32Protocol.FlashSizes[0x38], "0x38");
        });

        Section("ESP32-S3（書き込み計画）");

        Test("16MB は 16384 ブロック（ROM の 1KB）・消去サイズは実サイズ", () =>
        {
            var plan = Esp32FlashPlan.Create(16L * 1024 * 1024);
            Equal(16384, plan.BlockCount, "blocks");
            Equal(16 * 1024 * 1024, plan.EraseSize, "erase");
            Equal(0x400, plan.BlockSize, "block size");
        });

        Test("端数は esptool ROM 準拠（消去サイズ=実サイズ、最終ブロック 0xFF 埋め）", () =>
        {
            var plan = Esp32FlashPlan.Create(16_385);
            Equal(17, plan.BlockCount, "blocks");
            Equal(16_385, plan.EraseSize, "erase size is image size");
            True(plan.BlockCount * plan.BlockSize >= plan.EraseSize, "blocks cover erase");

            var image = new byte[16_385];
            image[0] = 1;
            var firstBlock = plan.BuildBlock(image, 0);
            Equal(0x400, firstBlock.Length, "block length");
            Equal((byte)1, firstBlock[0], "first");
            Equal((byte)0xFF, plan.BuildBlock(image, 16)[^1], "padded tail");

            var small = Esp32FlashPlan.Create(76, ProdKeys.KeysOffset);
            Equal(1, small.BlockCount, "keys blocks");
            Equal(76, small.EraseSize, "keys erase size");
            var padded = small.BuildBlock(new byte[76], 0);
            Equal(0x400, padded.Length, "small block length");
            Equal((byte)0xFF, padded[100], "padded");
        });

        Test("イメージヘッダー（flash 16MB / chip 9）を確認する", () =>
        {
            var header = new byte[16];
            header[0] = 0xE9;
            header[1] = 3;
            header[2] = 2;
            header[3] = 0x4F; // 16MB / 80MHz
            header[12] = 9;
            Equal(FirmwareImageChecks.HeaderStatus.Ok, FirmwareImageChecks.CheckHeader(header), "ok");

            var badMagic = header.ToArray();
            badMagic[0] = 0x00;
            Equal(FirmwareImageChecks.HeaderStatus.BadMagic, FirmwareImageChecks.CheckHeader(badMagic), "magic");

            var small = header.ToArray();
            small[3] = 0x3F; // 8MB
            Equal(FirmwareImageChecks.HeaderStatus.WrongFlashSize, FirmwareImageChecks.CheckHeader(small), "flash size");

            var otherChip = header.ToArray();
            otherChip[12] = 5;
            Equal(FirmwareImageChecks.HeaderStatus.WrongChip, FirmwareImageChecks.CheckHeader(otherChip), "chip");

            Equal(FirmwareImageChecks.HeaderStatus.TooShort, FirmwareImageChecks.CheckHeader(new byte[8]), "short");
        });

        Section("Civ-Autoloader（prod.keys / keys blob）");

        Test("必要な鍵 4 つから 76 バイトの blob を作り、CRC32 が一致する", () =>
        {
            // 合成ダミー値のみ（実鍵ではない）
            var text = string.Join("\n",
                "aes_kek_generation_source = " + new string('0', 31) + "1",
                "aes_key_generation_source = " + new string('0', 31) + "2",
                "master_key_00 = " + new string('0', 31) + "3",
                "master_key_12 = " + new string('0', 31) + "4",
                "unrelated_key = " + new string('f', 32));
            using var loaded = ProdKeys.Parse(text);
            True(loaded.Ok, "ok");
            Equal(ProdKeys.BlobLength, loaded.Blob!.Length, "blob length");
            Equal("CIVK", Encoding.ASCII.GetString(loaded.Blob, 0, 4), "magic");
            Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(loaded.Blob.AsSpan(4)), "version");
            Equal((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(loaded.Blob.AsSpan(6)), "reserved");
            Equal((byte)1, loaded.Blob[8 + 15], "key1 tail");
            Equal((byte)4, loaded.Blob[8 + 3 * 16 + 15], "key4 tail");
            var crc = BinaryPrimitives.ReadUInt32LittleEndian(loaded.Blob.AsSpan(72));
            Equal(Crc32.Compute(loaded.Blob.AsSpan(0, 72)), crc, "crc32");
            // zlib.crc32(b"123456789") == 0xCBF43926
            Equal(0xCBF43926u, Crc32.Compute("123456789"u8), "crc32 known vector");
        });

        Test("欠落・長さ違いの鍵は名前だけ報告し、値は含めない", () =>
        {
            var secretish = new string('a', 32);
            var text = "master_key_00 = " + secretish + "\nmaster_key_12 = 0011\n";
            using var loaded = ProdKeys.Parse(text);
            False(loaded.Ok, "not ok");
            True(loaded.MissingNames.Contains("aes_kek_generation_source"), "missing kek");
            True(loaded.MissingNames.Contains("master_key_12"), "short master_key_12");
            var rendered = string.Join(",", loaded.MissingNames)
                + string.Join(",", loaded.Statuses.Select(s => $"{s.Name}:{s.Present}:{s.Length}"));
            False(rendered.Contains(secretish, StringComparison.Ordinal), "no key value in status");
        });

        Test("ゼロ化すると blob は消える", () =>
        {
            var text = string.Join("\n", ProdKeys.RequiredKeyNames.Select(
                name => name + " = " + new string('1', 32)));
            var loaded = ProdKeys.Parse(text);
            True(loaded.Ok, "ok");
            loaded.Zeroize();
            Null(loaded.Blob, "zeroized");
        });

        Section("Civ-Autoloader（パッケージ検証）");

        Test("zip パッケージを SHA256SUMS で検証して読み込む", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var zipPath = Path.Combine(dir, "Civ-Autoloader-esp32-1.7.0-beta.zip");
                WriteTestPackage(zipPath);
                var package = AutoloaderPackage.TryLoad(zipPath, out var error);
                NotNull(package, "loaded: " + error.Key);
                Equal("1.7.0-beta", package!.Version, "version");
                Equal(5, package.Images.Count, "images");
                Equal(0x390000L, ProdKeys.KeysOffset, "keys offset");
                True(package.Images.Any(i => i.Name == "blob_tpl.bin" && i.Offset == 0x110000), "blob_tpl offset");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("keys 位置は呼び出し側の指定がパッケージに反映される", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var zipPath = Path.Combine(dir, "Civ-Autoloader-esp32-1.6.1-beta.zip");
                WriteTestPackage(zipPath);
                var package = AutoloaderPackage.TryLoad(zipPath, out var error, 0x510000);
                NotNull(package, "loaded: " + error.Key);
                Equal(0x510000L, package!.KeysOffset, "keys offset from layout");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("SHA 不一致・欠落・トラバーサルは拒否する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var badSha = Path.Combine(dir, "Civ-Autoloader-esp32-9.9.9.zip");
                WriteTestPackage(badSha, corruptSha: true);
                Null(AutoloaderPackage.TryLoad(badSha, out var error), "sha");
                Equal("pkg.shaMismatch", error.Key, "sha key");

                var missing = Path.Combine(dir, "Civ-Autoloader-esp32-9.9.8.zip");
                WriteTestPackage(missing, omit: "blob_apply.bin");
                Null(AutoloaderPackage.TryLoad(missing, out error), "missing");
                Equal("pkg.missingImages", error.Key, "missing key");

                var traversal = Path.Combine(dir, "Civ-Autoloader-esp32-9.9.7.zip");
                WriteTestPackage(traversal, extraEntry: "../bootloader.bin");
                Null(AutoloaderPackage.TryLoad(traversal, out error), "traversal");
                Equal("pkg.unsafePath", error.Key, "traversal key");

                False(AutoloaderPackage.IsSafeEntryName("/abs/bootloader.bin"), "absolute");
                False(AutoloaderPackage.IsSafeEntryName("a/../../b.bin"), "dotdot");
                True(AutoloaderPackage.IsSafeEntryName("pkg/bootloader.bin"), "nested ok");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("展開フォルダからも読み込める", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"),
                "Civ-Autoloader-esp32-1.7.0-beta");
            Directory.CreateDirectory(dir);
            try
            {
                var sums = new List<string>();
                foreach (var (_, name) in AutoloaderPackage.RequiredImages)
                {
                    var data = TestImage(name);
                    File.WriteAllBytes(Path.Combine(dir, name), data);
                    sums.Add($"{FirmwareImageChecks.Sha256Hex(data)}  {name}");
                }

                File.WriteAllText(Path.Combine(dir, "SHA256SUMS"), string.Join("\n", sums));
                var package = AutoloaderPackage.TryLoad(dir, out var error);
                NotNull(package, "loaded: " + error.Key);
                Equal("1.7.0-beta", package!.Version, "version");
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(dir)!, recursive: true);
            }
        });

        Section("ESP32-S3（複数領域の計画）");

        Test("領域の重なり・範囲外・非整列を検出する", () =>
        {
            var ok = new[]
            {
                new Esp32FlashPlan.Region("bootloader.bin", 0x0, 0x6000),
                new Esp32FlashPlan.Region("partition-table.bin", 0x8000, 0xC00),
                new Esp32FlashPlan.Region("keys", ProdKeys.KeysOffset, ProdKeys.BlobLength),
            };
            Null(Esp32FlashPlan.ValidateRegions(ok), "ok");

            var overlap = new[]
            {
                new Esp32FlashPlan.Region("a", 0x0, 0x9000),
                new Esp32FlashPlan.Region("b", 0x8000, 0x1000),
            };
            Equal("esp.regionOverlap", Esp32FlashPlan.ValidateRegions(overlap)!.Value.Key, "overlap");

            var range = new[] { new Esp32FlashPlan.Region("a", 0xFF0000, 0x20000) };
            Equal("esp.regionRange", Esp32FlashPlan.ValidateRegions(range)!.Value.Key, "range");

            var align = new[] { new Esp32FlashPlan.Region("a", 0x100, 0x1000) };
            Equal("esp.regionAlign", Esp32FlashPlan.ValidateRegions(align)!.Value.Key, "align");
        });

        Test("ギャップ消去で使用範囲をカバーし、未使用末尾は触らない", () =>
        {
            var regions = AutoloaderPackage.RequiredImages
                .Select(i => new Esp32FlashPlan.Region(i.Name, i.Offset, 0x1000))
                .Append(new Esp32FlashPlan.Region("keys", ProdKeys.KeysOffset, ProdKeys.BlobLength))
                .ToArray();
            var gaps = Esp32FlashPlan.EraseGaps(regions);
            var covered = regions.Sum(r => r.EraseEnd - r.Offset) + gaps.Sum(g => g.Size);
            Equal(0x390000L + 0x1000, covered, "coverage up to keys sector end");
            False(gaps.Any(g => g.Offset >= 0x390000), "no tail gap after keys");
            // ギャップと領域が重ならない
            foreach (var gap in gaps)
            {
                foreach (var region in regions)
                {
                    True(gap.End <= region.Offset || gap.Offset >= region.EraseEnd,
                        $"gap {gap.Offset:X} overlaps {region.Name}");
                }
            }
        });

        Test("FLASH_BEGIN パラメータは全イメージ+keys で ROM 形式を満たす", () =>
        {
            foreach (var size in new long[] { 1, 76, 0x400, 0x401, 0x1000, 123_457, 0x100000 })
            {
                var plan = Esp32FlashPlan.Create(size, 0x10000);
                Equal(0x400, plan.BlockSize, "rom block size");
                Equal((int)size, plan.EraseSize, "erase size = size");
                Equal((int)((size + 0x3FF) / 0x400), plan.BlockCount, "block count");
                True(plan.BlockCount * plan.BlockSize >= plan.EraseSize, "coverage");
            }
        });

        Test("コマンドエラーは名前と意味と次の一手を含む", () =>
        {
            var msg = Esp32CommandError.Describe(0x02, 0x01, 0x05);
            Equal("esp.statusFailDetail", msg.Key, "key");
            Equal("FLASH_BEGIN", (string)msg.Args[0], "command name");
            var text = L.Format(msg);
            True(text.Contains("FLASH_BEGIN"), "name in text");
            True(text.Contains("0x05"), "raw code in text");
            True(text.Contains("BOOT"), "next step in text");
            Equal("esp.statusFail", Esp32CommandError.Describe(0x02, 0x01, 0x7F).Key, "unknown detail");
        });

        Section("ESP32-S3（ROM クライアント / モック）");

        Test("接続すると ESP32-S3 / 16MB を検出し、SPI を設定する", () =>
        {
            var transport = new FakeRomTransport();
            var client = new Esp32BootloaderClient(transport);

            var device = client.Connect(null, CancellationToken.None);
            Equal(Esp32Chip.Esp32S3, device.Chip, "chip");
            True(device.IsSixteenMegabytes, "16MB");
            True(transport.SpiAttached, "spi attach");
            True(transport.SpiParametersSet, "spi params");
            True(transport.BaudChangeReceived, "baud change");
            True(client.IsFastBaud, "fast baud");
        });

        Test("書き込みは ROM の 1KB ブロックで 0x0 から行い、MD5 で照合できる", () =>
        {
            var transport = new FakeRomTransport();
            var client = new Esp32BootloaderClient(transport);
            client.Connect(null, CancellationToken.None);

            var image = new byte[0x8000];
            for (var i = 0; i < image.Length; i++)
            {
                image[i] = (byte)(i * 7);
            }

            var progress = new SyncProgress<Esp32FlashProgress>();
            client.WriteImage(image, 0, progress, CancellationToken.None);

            True(transport.FlashBeginReceived, "flash begin");
            False(transport.FlashEndReceived, "not rebooted before verification");
            Equal(32, transport.FlashBeginBlocks, "blocks");
            Equal(0x400, transport.FlashBeginBlockSize, "block size");
            Equal(0x8000, transport.FlashBeginEraseSize, "erase size");
            True(transport.Flash.AsSpan(0, image.Length).SequenceEqual(image), "flash content");
            Equal(32, progress.Values.Count, "progress reports");
            Equal(100, progress.Values[^1].Percent, "100%");

            var md5 = Convert.ToHexString(MD5.HashData(image)).ToLowerInvariant();
            True(client.VerifyMd5(0, image.Length, md5, CancellationToken.None), "md5 matches");
            Equal(1, transport.Md5Requests, "md5 requested");

            client.FinishFlashing(CancellationToken.None);
            True(transport.FlashEndReceived, "reboot after verification");
        });

        Test("ギャップ消去は範囲全体を 0xFF で書き込む", () =>
        {
            var transport = new FakeRomTransport();
            var client = new Esp32BootloaderClient(transport);
            client.Connect(null, CancellationToken.None);
            Array.Fill(transport.Flash, (byte)0x00, 0x9000, 0x7000);

            client.EraseRange(0x9000, 0x7000, CancellationToken.None);

            var begin = transport.FlashBegins[^1];
            Equal(0x7000, begin.EraseSize, "erase size");
            Equal(28, begin.Blocks, "blocks");
            Equal(0x400, begin.BlockSize, "block size");
            Equal(0x9000, begin.Offset, "offset");
            True(transport.Flash.AsSpan(0x9000, 0x7000).ToArray().All(b => b == 0xFF),
                "gap filled with 0xFF");
        });

        Test("ESP32-S3 以外のチップは書き込み前に拒否する", () =>
        {
            var transport = new FakeRomTransport(chipId: 5);
            var client = new Esp32BootloaderClient(transport);

            var error = CatchEsp32(() => client.Connect(null, CancellationToken.None));
            Equal("esp.notS3", error.UserMessage.Key, "key");
            False(transport.FlashBeginReceived, "not flashed");
        });

        Test("16MB 以外の flash は書き込み前に拒否する", () =>
        {
            var transport = new FakeRomTransport(flashId: 0x1740EF);
            var client = new Esp32BootloaderClient(transport);

            var error = CatchEsp32(() => client.Connect(null, CancellationToken.None));
            Equal("esp.flashNot16", error.UserMessage.Key, "key");
        });

        Test("flash 容量が不明でも続行し、警告を残す", () =>
        {
            var transport = new FakeRomTransport(flashId: 0x0540C8);
            var logs = new List<Msg>();
            var client = new Esp32BootloaderClient(transport, logs.Add);

            var device = client.Connect(null, CancellationToken.None);
            Null(device.FlashSizeBytes, "unknown size");
            True(logs.Any(m => m.Key == "esp.flashUnknown"), "warning logged");
            True(transport.SpiParametersSet, "still configured");
        });

        Test("高速ボーレートで同期できなければ 115200 に戻す", () =>
        {
            var transport = new FakeRomTransport { FailSyncAtFastBaud = true };
            var client = new Esp32BootloaderClient(transport);

            client.Connect(null, CancellationToken.None);
            False(client.IsFastBaud, "fell back");
            Equal(115200, transport.BaudRate, "baud");
        });

        Test("ROM がエラー状態を返したらステータスエラーとして扱う", () =>
        {
            var transport = new FakeRomTransport { RejectSpiAttach = true };
            var client = new Esp32BootloaderClient(transport);

            var error = CatchEsp32(() => client.Connect(null, CancellationToken.None));
            Equal("esp.statusFail", error.UserMessage.Key, "key");
        });

        Section("COM ポートの並べ替え");

        Test("COM 番号の数値順に並べる（COM10 は COM2 の後）", () =>
        {
            var ordered = SerialPortCatalog.Order(new[] { "COM10", "COM2", "COM1" });
            Equal("COM1", ordered[0], "1");
            Equal("COM2", ordered[1], "2");
            Equal("COM10", ordered[2], "3");
        });

        Test("重複を除き、COM 以外は後ろに回す", () =>
        {
            var ordered = SerialPortCatalog.Order(new[] { "/dev/ttyUSB0", "COM3", "com3" });
            Equal(2, ordered.Count, "count");
            Equal("COM3", ordered[0], "com first");
            Equal("/dev/ttyUSB0", ordered[1], "other");
            Equal(7, SerialPortCatalog.ComNumber("COM7"), "number");
            Null(SerialPortCatalog.ComNumber("/dev/ttyUSB0"), "non com");
            True(SerialPortCatalog.LooksLikeUsbSerial("/dev/ttyUSB0"), "usb serial");
        });

        Test("ポート候補は VID/PID 優先で並ぶ", () =>
        {
            var ranked = SerialPortCatalog.RankCandidates(new[]
            {
                new SerialPortCandidate("COM1"),
                new SerialPortCandidate("COM10", "USB\\VID_1A86&PID_55D3", "USB Serial"),
                new SerialPortCandidate("COM9", "USB\\VID_303A&PID_1001", "USB JTAG/serial debug unit"),
                new SerialPortCandidate("COM3", "USB\\VID_10C4&PID_EA60", "CP210x"),
            });
            Equal("COM9", ranked[0].Name, "native usb first");
            Equal("COM10", ranked[1].Name, "ch343 second");
            Equal("COM3", ranked[2].Name, "cp210x third");
            Equal("COM1", ranked[3].Name, "unknown last");
            True(ranked[0].IsLikelyEsp32Board, "likely board");
            Equal(0, SerialPortCatalog.CandidateScore(null, null), "no info score");
        });

        Test("書き込み失敗時は鍵を保持して再試行できる", () =>
        {
            True(WriteAttemptState.RetainKeysAfterAttempt(success: false), "retain on failure");
            True(!WriteAttemptState.CanAdvancePage(done: false, skipped: false), "flash page waits");
            True(WriteAttemptState.CanAdvancePage(done: true, skipped: false), "flash done advances");
            True(WriteAttemptState.CanAdvancePage(done: false, skipped: true), "flash skip advances");
            True(WriteAttemptState.CanAdvancePage(done: true, skipped: true), "flash done+skip advances");
            True(!WriteAttemptState.RetainKeysAfterAttempt(success: true), "zeroize on success");
            // 全部そろえば開始可能。失敗後（busy 解除・鍵保持）も同じ条件で再試行可能。
            True(WriteAttemptState.CanStartWrite(false, 1, true, true, false, true, false), "can start");
            True(!WriteAttemptState.CanStartWrite(true, 1, true, true, false, true, false), "busy blocks");
        });

        Test("書き込み不足項目の列挙", () =>
        {
            // 全部なし: ポート・パッケージ・鍵（チップはポート不足と重ねない）
            var all = WriteAttemptState.MissingItems(0, false, false, false, false, false);
            Equal(3, all.Count, "all missing count");
            True(all.Contains(WriteMissingItem.Port), "port missing");
            False(all.Contains(WriteMissingItem.Chip), "chip not duplicated");
            True(all.Contains(WriteMissingItem.Package), "package missing");
            True(all.Contains(WriteMissingItem.Keys), "keys missing");

            // ポートあり・チップ未確認
            var chip = WriteAttemptState.MissingItems(1, false, true, false, true, false);
            Equal(1, chip.Count, "chip only");
            Equal(WriteMissingItem.Chip, chip[0], "chip missing");

            // 検証 NG は未選択と区別する
            var invalid = WriteAttemptState.MissingItems(1, true, false, true, false, true);
            True(invalid.Contains(WriteMissingItem.PackageInvalid), "package invalid");
            True(invalid.Contains(WriteMissingItem.KeysInvalid), "keys invalid");
            False(invalid.Contains(WriteMissingItem.Package), "package not plain missing");
            False(invalid.Contains(WriteMissingItem.Keys), "keys not plain missing");

            // prod.keys だけ不足（ユーザーの例）
            var keysOnly = WriteAttemptState.MissingItems(1, true, true, false, false, false);
            Equal(1, keysOnly.Count, "keys only count");
            Equal(WriteMissingItem.Keys, keysOnly[0], "keys only");

            // 全部そろえば不足なし
            Equal(0, WriteAttemptState.MissingItems(1, true, true, false, true, false).Count, "ready");
        });

        Test("スクロール位置のクランプ", () =>
        {
            Equal(0, ScrollPositionMath.Clamp(-10, 1000, 400), "negative");
            Equal(300, ScrollPositionMath.Clamp(300, 1000, 400), "inside");
            Equal(600, ScrollPositionMath.Clamp(9999, 1000, 400), "beyond bottom");
            Equal(0, ScrollPositionMath.Clamp(100, 300, 400), "fits viewport");
            Equal(600, ScrollPositionMath.Bottom(1000, 400), "bottom");
            Equal(0, ScrollPositionMath.Bottom(300, 400), "bottom fits");
        });

        Section("GitHubReleaseParser");

        const string gezineJson = """
        {
          "tag_name": "1.0",
          "html_url": "https://github.com/Gezine/CivSwitch/releases/tag/1.0",
          "assets": [
            { "name": "civ7-pico_v3.zip", "size": 476543,
              "browser_download_url": "https://github.com/Gezine/CivSwitch/releases/download/1.0/civ7-pico_v3.zip" },
            { "name": "source-code.zip", "size": 1234, "browser_download_url": "https://example.com/source-code.zip" }
          ]
        }
        """;

        Test("リリース JSON を解析できる", () =>
        {
            True(GitHubReleaseParser.TryParse(gezineJson, out var release, out var error), error ?? "parse");
            Equal("1.0", release!.TagName, "TagName");
            Equal(2, release.Assets.Count, "Assets");
            Equal(476543L, release.Assets[0].Size, "Size");
        });

        Test("asset を前方一致で探せる", () =>
        {
            GitHubReleaseParser.TryParse(gezineJson, out var release, out _);
            Equal("civ7-pico_v3.zip", release!.FindAssetLoose("civ7-pico")?.Name, "loose");
            Null(release.FindAssetLoose("kaiHEN_Installer.zip"), "missing");
        });

        Test("壊れた JSON は失敗として返す", () =>
        {
            False(GitHubReleaseParser.TryParse("{ not json", out _, out var error), "should fail");
            True(!string.IsNullOrWhiteSpace(error), "error message");
        });

        Test("asset が無いリリースでも解析は成功する", () =>
        {
            True(GitHubReleaseParser.TryParse("""{ "tag_name": "v1" }""", out var release, out _), "parse");
            Equal(0, release!.Assets.Count, "Assets");
        });

        Section("ReleaseCatalog");

        Test("kaiHEN 本体の配布 URL は GitHub の配布ページ", () =>
        {
            Equal("https://github.com/ouncebrew/kaihen/releases", KaihenCatalog.DistributionUrl, "url");
        });


        Section("DownloadVerifier");

        Test("サイズ一致は OK（dl.ok）", () =>
        {
            var result = DownloadVerifier.Verify(489340, 489340);
            True(result.Ok, "ok");
            Equal("dl.ok", result.Message.Key, "key");
        });

        Test("サイズ不一致は dl.mismatch で NG", () =>
        {
            var result = DownloadVerifier.Verify(489340, 1000);
            False(result.Ok, "ok");
            Equal("dl.mismatch", result.Message.Key, "key");
            Equal(2, result.Message.Args.Length, "args");
        });

        Test("0 バイトは dl.empty で NG", () =>
        {
            var result = DownloadVerifier.Verify(0, 0);
            False(result.Ok, "ok");
            Equal("dl.empty", result.Message.Key, "key");
        });

        Test("期待サイズ不明なら検証を省略して OK", () =>
        {
            var result = DownloadVerifier.Verify(0, 12345);
            True(result.Ok, "skip");
            Equal("dl.skip", result.Message.Key, "key");
        });

        Section("EndpointParser");

        Test("正常な IP:ポート を受理する", () =>
        {
            True(EndpointParser.TryParse("192.168.1.19:9026", out var endpoint, out _), "parse");
            Equal("192.168.1.19:9026", endpoint!.Normalized, "normalized");
        });

        Test("空白・http://・末尾スラッシュ・パスを許容", () =>
        {
            EndpointParser.TryParse("  http://192.168.1.19:9026/  ", out var e1, out _);
            Equal("192.168.1.19:9026", e1?.Normalized, "scheme");
            EndpointParser.TryParse("192.168.1.19:9026/index.html", out var e2, out _);
            Equal("192.168.1.19:9026", e2?.Normalized, "path");
        });

        Test("ポート無しは ep.format で NG", () =>
        {
            False(EndpointParser.TryParse("192.168.1.19", out _, out var error), "no port");
            Equal("ep.format", error?.Key, "key");
        });

        Test("範囲外ポートは ep.port で NG", () =>
        {
            False(EndpointParser.TryParse("192.168.1.19:0", out _, out _), "port 0");
            False(EndpointParser.TryParse("192.168.1.19:70000", out _, out _), "port 70000");
            EndpointParser.TryParse("192.168.1.19:abc", out _, out var error);
            Equal("ep.port", error?.Key, "key");
        });

        Test("不正な IPv4 は ep.ip で NG", () =>
        {
            EndpointParser.TryParse("999.1.1.1:80", out _, out var error);
            Equal("ep.ip", error?.Key, "key");
            False(EndpointParser.TryParse("1:9026", out _, out _), "short form");
            False(EndpointParser.TryParse("010.1.1.1:80", out _, out _), "leading zero");
            False(EndpointParser.TryParse("switch.local:9026", out _, out _), "hostname");
        });

        Test("空入力は ep.empty で NG", () =>
        {
            EndpointParser.TryParse("", out _, out var error);
            Equal("ep.empty", error?.Key, "key");
        });

        Section("ConsoleSession（IP 手入力）");

        Test("IPv4 だけを保持し、不正入力で取り消す", () =>
        {
            ConsoleSession.Clear();
            Null(ConsoleSession.Address, "initial");
            True(ConsoleSession.TrySetAddress("192.168.1.19"), "set");
            Equal("192.168.1.19", ConsoleSession.Address, "address");
            False(ConsoleSession.TrySetAddress("192.168.1.19:1337"), "port not allowed");
            Null(ConsoleSession.Address, "cleared on invalid");
            False(ConsoleSession.TrySetAddress(""), "empty");
            True(ConsoleSession.TrySetAddress(" 10.0.0.2 "), "trim");
            ConsoleSession.Clear();
        });

        Section("自作ソフト（カタログ）");

        Test("同梱カタログを解析できる（必須の項目がそろう）", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var path = Path.Combine(root!, "src", "CivSetupWizard", "Resources", "Homebrew", "catalog.json");
            var result = HomebrewCatalogParser.Parse(File.ReadAllText(path));

            True(result.Ok, "catalog parsed");
            True(result.Apps.Count >= 13, $"entries = {result.Apps.Count}");

            foreach (var id in new[]
                     {
                         "ounceshell", "retroarch", "moonlight", "chiaki", "kaiplayer", "pksm", "checkpoint",
                         "nxgallery", "dns90", "sonic3air", "sm64ex", "openrct2", "kaitube",
                     })
            {
                True(result.Apps.Any(app => app.Id == id), $"missing {id}");
            }

            var ftpd = result.Apps.Single(app => app.Id == "ftpd-plugin");
            Equal(HomebrewKind.Plugin, ftpd.Kind, "ftpd kind");

            var moonlight = result.Apps.Single(app => app.Id == "moonlight");
            Equal(HomebrewHost.GitLab, moonlight.Host, "moonlight host");

            var shell = result.Apps.Single(app => app.Id == "ounceshell");
            True(shell.Bundled, "ounceshell bundled");

            foreach (var app in result.Apps)
            {
                True(HomebrewRepoParser.IsValid(app.Repo), $"repo valid: {app.Id}");
                True(app.Name.Length > 0, $"name: {app.Id}");
                True(app.MatchHints().Any(), $"match hint: {app.Id}");
                True(app.CategoryKey is "tool" or "game" or "emu" or "stream" or "media" or "fun" or "other", $"category: {app.Id}");
            }

            Equal(result.Apps.Count, result.Apps.Select(app => app.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "unique ids");
            Equal(result.Apps.Count, result.Apps.Select(app => app.Repo).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "unique repos");
        });

        Test("カタログ JSON が壊れていたら失敗（空）として返す", () =>
        {
            False(HomebrewCatalogParser.Parse("{ not json").Ok, "{ not json");
            False(HomebrewCatalogParser.Parse(string.Empty).Ok, "empty");
            False(HomebrewCatalogParser.Parse("{\"apps\": 3}").Ok, "apps not array");
        });

        Test("名前か repo が欠けた項目は飛ばす", () =>
        {
            var json = """
                       {"apps":[
                         {"id":"ok","name":"Ok","repo":"owner/ok","category":"tool","kind":"app"},
                         {"id":"no-repo","name":"NoRepo"},
                         {"id":"no-name","repo":"owner/x"},
                         {"id":"bad","name":"Bad","repo":"not a repo"}
                       ]}
                       """;
            var result = HomebrewCatalogParser.Parse(json);
            Equal(1, result.Apps.Count, "entries");
            Equal("ok", result.Apps[0].Id, "kept");
        });

        Test("id の重複は最初の 1 件だけ残す", () =>
        {
            var json = """
                       {"apps":[
                         {"id":"dup","name":"First","repo":"a/first","category":"tool","kind":"app"},
                         {"id":"dup","name":"Second","repo":"b/second","category":"game","kind":"app"}
                       ]}
                       """;
            var result = HomebrewCatalogParser.Parse(json);
            Equal(1, result.Apps.Count, "entries");
            Equal("First", result.Apps[0].Name, "kept first");
        });

        Test("カテゴリ表記を短いキーへ正規化する", () =>
        {
            Equal("tool", HomebrewCategories.KeyFor("Tools"), "Tools");
            Equal("game", HomebrewCategories.KeyFor("games"), "games");
            Equal("emu", HomebrewCategories.KeyFor("Emulation"), "Emulation");
            Equal("stream", HomebrewCategories.KeyFor("Streaming"), "Streaming");
            Equal("media", HomebrewCategories.KeyFor("Media"), "Media");
            Equal("fun", HomebrewCategories.KeyFor("Fun"), "Fun");
            Equal("other", HomebrewCategories.KeyFor(""), "empty");
            Equal("other", HomebrewCategories.KeyFor("weird"), "unknown");
        });

        Test("カタログは埋め込みリソースとして登録されている", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var csproj = File.ReadAllText(Path.Combine(root!, "src", "CivSetupWizard", "CivSetupWizard.csproj"));
            True(csproj.Contains("CivSetupWizard.Homebrew.catalog.json", StringComparison.Ordinal), "embedded");
        });

        Section("自作ソフト（hblist の表）");

        const string HbListSample = """
                                    # List
                                    | Name               | Open Source                                                              | Download | Category     | Author                      | Type        |
                                    |--------------------|--------------------------------------------------------------------------|----------|--------------|-----------------------------|-------------|
                                    | OunceShell         | [Yes](https://github.com/kurumuz/ounceshell/)                            | Bundled  | Tools        | kurumuz, TheFl0W            | Application |
                                    | Chiaki-ng/Akira    | [Yes](https://github.com/chiaki-ng/akira-ounce)                          | GitHub   | Streaming    | xlanor, streetpea, kkwong   | Application |
                                    | Moonlight          | [Yes](https://gitlab.com/Azkali/moonlight-nx2)                           | GitLab   | Streaming    | Azkali                      | Application |
                                    | FTPD Plugin        | [Yes](https://github.com/NerdsMcGee/kaihen-ftpd-plugin)                  | GitHub   | Tools        | NerdsMcGee                  | Plugin      |
                                    | **Sonic 3 AIR**    | [Yes](https://github.com/NerdsMcGee/sonic3air-s2)                        | GitHub   | Games        | NerdsMcGee                  | Application |
                                    | Unknown Project    | No                                                                       | GitHub   | Games        | Someone                     | Application |
                                    |--------------------|--------------------------------------------------------------------------|----------|--------------|-----------------------------|-------------|
                                    """;

        Test("実物と同じ形の表を解析できる", () =>
        {
            var apps = HomebrewListParser.Parse(HbListSample);
            Equal(5, apps.Count, "rows");

            var shell = apps.Single(app => app.Name == "OunceShell");
            Equal("kurumuz/ounceshell", shell.Repo, "repo");
            Equal("tool", shell.Category, "category");
            True(shell.Bundled, "bundled");
            Equal(HomebrewHost.GitHub, shell.Host, "host");

            var chiaki = apps.Single(app => app.Name == "Chiaki-ng/Akira");
            Equal("stream", chiaki.Category, "chiaki category");
            Equal(HomebrewKind.App, chiaki.Kind, "chiaki kind");
        });

        Test("GitLab の配布元を GitLab として読む", () =>
        {
            var moonlight = HomebrewListParser.Parse(HbListSample).Single(app => app.Name == "Moonlight");
            Equal(HomebrewHost.GitLab, moonlight.Host, "host");
            Equal("Azkali/moonlight-nx2", moonlight.Repo, "repo");
        });

        Test("Plugin / Bundled の列を読む", () =>
        {
            var apps = HomebrewListParser.Parse(HbListSample);
            Equal(HomebrewKind.Plugin, apps.Single(app => app.Name == "FTPD Plugin").Kind, "plugin");
            False(apps.Single(app => app.Name == "FTPD Plugin").Bundled, "plugin not bundled");
        });

        Test("リンクの無い行は飛ばす", () =>
        {
            var apps = HomebrewListParser.Parse(HbListSample);
            False(apps.Any(app => app.Name.Contains("Unknown", StringComparison.Ordinal)), "no link skipped");
        });

        Test("表が無ければ空を返す", () =>
        {
            Equal(0, HomebrewListParser.Parse("just text").Count, "text");
            Equal(0, HomebrewListParser.Parse(null).Count, "null");
            Equal(0, HomebrewListParser.Parse("# List\n| Name |\n|---|\n| a |").Count, "no category column");
        });

        Test("列の順が変わっても見出しから探す", () =>
        {
            var table = """
                        | Category | Name     | Type        | Open Source                                | Download | Author |
                        |----------|----------|-------------|--------------------------------------------|----------|--------|
                        | Emulation| RetroArch| Application | [Yes](https://github.com/NerdsMcGee/retroarch-s2) | GitHub | NerdsMcGee |
                        """;
            var app = HomebrewListParser.Parse(table).Single();
            Equal("RetroArch", app.Name, "name");
            Equal("emu", app.Category, "category");
            Equal("NerdsMcGee/retroarch-s2", app.Repo, "repo");
        });

        Test("名前の Markdown を落とす", () =>
        {
            var app = HomebrewListParser.Parse(HbListSample).Single(entry => entry.Repo.Contains("sonic3air", StringComparison.Ordinal));
            Equal("Sonic 3 AIR", app.Name, "name");
            Equal("game", app.Category, "category");
        });

        Section("自作ソフト（一覧のマージ）");

        Test("同梱を優先し、無いものだけ後ろに足す", () =>
        {
            var bundled = new[]
            {
                new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App, Match: ["retroarch"]),
            };
            var listed = new[]
            {
                new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App),
                new HomebrewApp("dusklight", "Dusklight", "game", "wowilookgood/dusklight", HomebrewKind.App),
                new HomebrewApp("dusklight-2", "Dusklight copy", "game", "wowilookgood/dusklight", HomebrewKind.App),
            };

            var merged = HomebrewCatalogMerger.Merge(bundled, listed);
            Equal(2, merged.Apps.Count, "entries");
            Equal(1, merged.Added, "added");
            Equal("retroarch", merged.Apps[0].Id, "bundled first");
            True(merged.Apps[0].MatchHints().Contains("retroarch"), "bundled hints kept");
            Equal("dusklight", merged.Apps[1].Id, "new appended");
        });

        Test("共有カタログ: 5は1回・10は開くたび自動更新、結果を全ページで共有", () =>
        {
            HomebrewCatalogSession.ResetForTests();
            try
            {
                var bundled = new[]
                {
                    new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App),
                };
                HomebrewCatalogSession.Initialize(bundled);
                // 2 回目の初期化は無視される
                HomebrewCatalogSession.Initialize(Array.Empty<HomebrewApp>());
                Equal(1, HomebrewCatalogSession.Current.Count, "bundled current");

                // 自動更新はセッションで 1 回だけ（「5 SD準備」入場時）
                True(HomebrewCatalogSession.TryBeginAutoRefresh(), "auto refresh first");
                False(HomebrewCatalogSession.TryBeginAutoRefresh(), "auto refresh only once");
                // 更新中は他の更新を始めない（同時実行ガード）
                False(HomebrewCatalogSession.TryBeginRefresh(), "no concurrent refresh");
                HomebrewCatalogSession.EndRefresh();
                // 「10 Express」は開くたびに更新できる（5 の後でも）
                True(HomebrewCatalogSession.TryBeginRefresh(), "express refresh after sd");
                False(HomebrewCatalogSession.TryBeginRefresh(), "express refresh concurrent guard");
                HomebrewCatalogSession.EndRefresh();
                True(HomebrewCatalogSession.TryBeginRefresh(), "express refresh every entry");
                HomebrewCatalogSession.EndRefresh();

                var merged = HomebrewCatalogSession.ApplyListed(new[]
                {
                    new HomebrewApp("dusklight", "Dusklight", "game", "wowilookgood/dusklight", HomebrewKind.App),
                });
                Equal(1, merged.Added, "added");
                Equal(2, HomebrewCatalogSession.Current.Count, "shared catalog updated");
                Equal(1, HomebrewCatalogSession.Bundled.Count, "bundled kept");
            }
            finally
            {
                HomebrewCatalogSession.ResetForTests();
            }

            // ページ側の配線: 自動更新は「5 SD準備」だけ、「8 アプリ」は手動のみ。
            var root = FindRepoRoot();
            NotNull(root, "repo root");
            var sdPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "SdPreparationPage.cs"));
            True(sdPage.Contains("TryBeginAutoRefresh", StringComparison.Ordinal),
                "sd page auto refreshes catalog");
            True(sdPage.Contains("HomebrewResources.Catalog", StringComparison.Ordinal),
                "sd page uses shared catalog");
            var appsPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "AppsPage.cs"));
            False(appsPage.Contains("TryBeginAutoRefresh", StringComparison.Ordinal),
                "apps page has no auto refresh");
            False(appsPage.Contains("_autoRefreshed", StringComparison.Ordinal),
                "apps page auto refresh removed");
            True(appsPage.Contains("OnRefreshClicked", StringComparison.Ordinal),
                "apps page manual refresh kept");
            True(appsPage.Contains("HomebrewResources.Catalog", StringComparison.Ordinal),
                "apps page uses shared catalog");
            var expressPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "ExpressPage.cs"));
            True(expressPage.Contains("HomebrewResources.Catalog", StringComparison.Ordinal),
                "express page uses shared catalog");
            // 「10 Express」も開いた時に自動更新する（ショートカットで 5 を
            // 飛ばしても最新。配置中・更新中は始めない）。
            True(expressPage.Contains("TryBeginRefresh", StringComparison.Ordinal),
                "express page auto refreshes on entry");
            True(expressPage.Contains("express.apps.autoNote", StringComparison.Ordinal),
                "express page has auto refresh note");
            True(expressPage.Contains("apps.list.refreshing", StringComparison.Ordinal),
                "express page shows refresh status");
            True(Strings.Ja["express.apps.autoNote"].Contains("開くとソフトリストを自動で更新"),
                "ja express auto note");
            // 「10 Express」にもソフトリストがあり、選択は「5 SD準備」と共有、
            // 再配置ボタン 1 回で kaiHEN・exFAT ファイルと一緒に配置される。
            True(expressPage.Contains("express.apps.note", StringComparison.Ordinal),
                "express page has app list note");
            True(expressPage.Contains("PlacementSession.SetSdSelections", StringComparison.Ordinal),
                "express selections sync to session");
            True(expressPage.Contains("foreach (var app in SelectedApps)", StringComparison.Ordinal),
                "express installs selected apps in same action");
            True(sdPage.Contains("UnionWith(PlacementSession.SelectedAppIds)", StringComparison.Ordinal),
                "sd page syncs selections back from express");
            True(Strings.Ja["express.apps.note"].Contains("一緒にまとめて配置"),
                "ja express apps together note");
            // 「10 Express」は kaiHEN＋ソフトだけ。exFAT ファイルの
            // 選択・配置・確認は置かない（有効化済みなら不要）。
            False(expressPage.Contains("ExFatCompanionPicker", StringComparison.Ordinal),
                "express page has no companion picker");
            False(expressPage.Contains("sd.exfat.installer.label", StringComparison.Ordinal),
                "express page has no installer picker");
            False(expressPage.Contains("ExFatFilesInstaller", StringComparison.Ordinal),
                "express page does not verify exfat files");
            True(Strings.Ja["sd.apps.autoNote"].Contains("自動で 1 回更新"), "ja sd auto note");
            True(Strings.Ja["apps.list.autoNote"].Contains("手動更新"), "ja apps manual note");
        });

        Section("自作ソフト（asset の選択）");

        Test(".nro を直接配っていればそれを選ぶ", () =>
        {
            var release = new ReleaseInfo("v1.0", new[]
            {
                new ReleaseAsset("app.nro", 100, "https://example.invalid/app.nro"),
                new ReleaseAsset("app.zip", 200, "https://example.invalid/app.zip"),
            });

            var selection = HomebrewAssetSelector.Select(release, "app");
            NotNull(selection, "selection");
            Equal("app.nro", selection!.Asset.Name, "asset");
            False(selection.IsZip, "not zip");
        });

        Test(".nro が無ければ zip を選ぶ", () =>
        {
            var release = new ReleaseInfo("v1.0", new[]
            {
                new ReleaseAsset("app.zip", 200, "https://example.invalid/app.zip"),
                new ReleaseAsset("SHA256SUMS.txt", 30, "https://example.invalid/SHA256SUMS.txt"),
            });

            var selection = HomebrewAssetSelector.Select(release);
            NotNull(selection, "selection");
            Equal("app.zip", selection!.Asset.Name, "asset");
            True(selection.IsZip, "zip");
        });

        Test("デバッグ記号の zip は選ばない", () =>
        {
            var release = new ReleaseInfo("v1.0", new[]
            {
                new ReleaseAsset("akira-0.3.2-debug-symbols.zip", 100_000, "https://example.invalid/debug.zip"),
                new ReleaseAsset("akira-0.3.2.zip", 9_000, "https://example.invalid/akira.zip"),
            });

            var selection = HomebrewAssetSelector.Select(release, "akira");
            Equal("akira-0.3.2.zip", selection!.Asset.Name, "asset");
        });

        Test("該当する配布物が無ければ null", () =>
        {
            var release = new ReleaseInfo("v1.0", new[]
            {
                new ReleaseAsset("readme.txt", 10, "https://example.invalid/readme.txt"),
            });
            Null(HomebrewAssetSelector.Select(release), "no asset");
            Null(HomebrewAssetSelector.Select(null), "no release");
        });

        Test("zip の中から浅い階層の .nro を選ぶ", () =>
        {
            var entry = HomebrewAssetSelector.PickNroEntry(new[]
            {
                "app/docs/readme.nro",
                "app/retroarch.nro",
                "app/notes.txt",
            });
            Equal("app/retroarch.nro", entry, "entry");

            Equal("top.nro", HomebrewAssetSelector.PickNroEntry(new[] { "deep/dir/top.nro", "top.nro" }), "shallowest");
            Null(HomebrewAssetSelector.PickNroEntry(new[] { "app/readme.txt" }), "no nro");
            Null(HomebrewAssetSelector.PickNroEntry(null), "null");
        });

        Test("送信ファイル名からディレクトリを落とす", () =>
        {
            Equal("app.nro", HomebrewAssetSelector.SanitizeFileName("some/dir/app.nro"), "dir");
            Equal("app.nro", HomebrewAssetSelector.SanitizeFileName("C:\\temp\\app.nro"), "windows dir");
            Null(HomebrewAssetSelector.SanitizeFileName("   "), "blank");
            Null(HomebrewAssetSelector.SanitizeFileName("dir/"), "trailing");
        });

        Section("自作ソフト（FTP の一覧解析）");

        Test("Unix 形式の LIST を読む", () =>
        {
            var entries = FtpListParser.Parse(
                "total 3\r\n" +
                "-rw-r--r--  1 user group 2088960 Jan 01 12:34 retroarch.nro\r\n" +
                "drwxr-xr-x  2 user group       0 Jan 01 12:34 switch\r\n" +
                "-rw-r--r--  1 user group     120 Dec 31  2025 notes.txt\r\n");

            Equal(3, entries.Count, "entries");
            Equal("retroarch.nro", entries[0].Name, "name");
            Equal(2_088_960L, entries[0].Size, "size");
            False(entries[0].IsDirectory, "file");
            True(entries[1].IsDirectory, "dir");
            Equal("switch", entries[1].Name, "dir name");
            Equal("notes.txt", entries[2].Name, "year format");
        });

        Test("DOS 形式の LIST を読む", () =>
        {
            var entries = FtpListParser.Parse(
                "11-25-26  12:34PM       <DIR>          switch\r\n" +
                "11-25-26  12:34PM              1234567 app.nro\r\n");

            Equal(2, entries.Count, "entries");
            True(entries[0].IsDirectory, "dir");
            Equal("switch", entries[0].Name, "dir name");
            Equal("app.nro", entries[1].Name, "name");
            Equal(1_234_567L, entries[1].Size, "size");
        });

        Test("名前に空白があっても保つ", () =>
        {
            var entries = FtpListParser.Parse("-rw-r--r-- 1 u g 10 Jan 01 12:34 My Cool App.nro\r\n");
            Equal("My Cool App.nro", entries.Single().Name, "name");
        });

        Section("ソフト（FTP クライアント）");

        Test("接続して LIST できる", () =>
        {
            using var server = new MockFtpServer();
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 3000)
                .GetAwaiter().GetResult();
            try
            {
                var entries = client.ListAsync("sdcard/switch", CancellationToken.None).GetAwaiter().GetResult();
                Equal(2, entries.Count, "entries");
                Equal("existing.nro", entries[0].Name, "first");
                Equal("sdcard/switch", server.ListedPaths.Single(), "path");
                True(server.Commands.Contains("TYPE I"), "type i");
                True(server.Commands.Contains("USER anonymous"), "user");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("STOR で送った内容がそのまま届く", () =>
        {
            using var server = new MockFtpServer();
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 3000)
                .GetAwaiter().GetResult();
            try
            {
                var payload = Encoding.UTF8.GetBytes(new string('n', 40_000));
                var progress = new SyncProgress<long>();
                using var source = new MemoryStream(payload);

                var written = client.UploadAsync(
                    "sdcard/switch/app.nro",
                    source,
                    expectedSize: payload.Length,
                    progress: progress,
                    cancellationToken: CancellationToken.None).GetAwaiter().GetResult();

                Equal((long)payload.Length, written, "written");
                Equal("sdcard/switch/app.nro", server.StoredPaths.Single(), "remote path");
                True(server.StoredPayloads.Single().SequenceEqual(payload), "payload bytes");
                True(progress.Values.Count >= 2, "progress reported");
                Equal((long)payload.Length, progress.Values[^1], "final progress");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("接続できないときは ftp.connect か ftp.timeout", () =>
        {
            // A closed loopback port normally refuses immediately
            // (ftp.connect), but on some CI runners the SYN is dropped
            // instead and the attempt only ends at the timeout
            // (ftp.timeout). Both mean "could not connect" here.
            var port = FreeTcpPort();
            var ex = FtpThrows(() => FtpClient
                .ConnectAsync("127.0.0.1", port, "anonymous", "", CancellationToken.None, 3000)
                .GetAwaiter().GetResult());
            True(ex.Reason.Key is "ftp.connect" or "ftp.timeout", "reason");
        });

        Test("想定外の挨拶は ftp.greeting", () =>
        {
            using var server = new MockFtpServer { Greeting = "500 go away" };
            var ex = FtpThrows(() => FtpClient
                .ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult());
            Equal("ftp.greeting", ex.Reason.Key, "reason");
            Equal(500, ex.Code, "code");
        });

        Test("ログイン失敗は ftp.login", () =>
        {
            using var server = new MockFtpServer { PassReply = "530 login incorrect" };
            var ex = FtpThrows(() => FtpClient
                .ConnectAsync("127.0.0.1", server.Port, "anonymous", "wrong", CancellationToken.None, 2000)
                .GetAwaiter().GetResult());
            Equal("ftp.login", ex.Reason.Key, "reason");
            Equal(530, ex.Code, "code");
        });

        Test("PASV の応答が読めなければ ftp.pasv", () =>
        {
            using var server = new MockFtpServer { PasvReplyOverride = "227 no numbers here" };
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult();
            try
            {
                var ex = FtpThrows(() => client.ListAsync("sdcard/switch", CancellationToken.None).GetAwaiter().GetResult());
                Equal("ftp.pasv", ex.Reason.Key, "reason");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("LIST が 550 なら ftp.command（コードを保持）", () =>
        {
            using var server = new MockFtpServer();
            server.CommandReplies["LIST"] = "550 no such directory";
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult();
            try
            {
                var ex = FtpThrows(() => client.ListAsync("nope", CancellationToken.None).GetAwaiter().GetResult());
                Equal("ftp.command", ex.Reason.Key, "reason");
                Equal(550, ex.Code, "code");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("226 が来ずに切れたら ftp.closed（成功にしない）", () =>
        {
            using var server = new MockFtpServer { OmitFinalReply = true };
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult();
            try
            {
                var ex = FtpThrows(() => client.ListAsync("sdcard/switch", CancellationToken.None).GetAwaiter().GetResult());
                Equal("ftp.closed", ex.Reason.Key, "reason");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("送信サイズが期待と違えば ftp.size", () =>
        {
            using var server = new MockFtpServer();
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult();
            try
            {
                using var source = new MemoryStream(new byte[10]);
                var ex = FtpThrows(() => client.UploadAsync(
                    "sdcard/switch/app.nro",
                    source,
                    expectedSize: 20,
                    progress: null,
                    cancellationToken: CancellationToken.None).GetAwaiter().GetResult());
                Equal("ftp.size", ex.Reason.Key, "reason");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Test("STOR が 550 ならデータを送らない", () =>
        {
            using var server = new MockFtpServer();
            server.CommandReplies["STOR"] = "550 permission denied";
            var client = FtpClient.ConnectAsync("127.0.0.1", server.Port, "anonymous", "", CancellationToken.None, 2000)
                .GetAwaiter().GetResult();
            try
            {
                using var source = new MemoryStream(new byte[4]);
                var ex = FtpThrows(() => client.UploadAsync(
                    "sdcard/switch/app.nro",
                    source,
                    expectedSize: null,
                    progress: null,
                    cancellationToken: CancellationToken.None).GetAwaiter().GetResult());
                Equal("ftp.command", ex.Reason.Key, "reason");
                Equal(0, server.StoredPayloads.Count, "nothing stored");
            }
            finally
            {
                client.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        });

        Section("ソフト（状態の判定）");

        Test("同梱・プラグイン・GitHub 以外は「入れられない」", () =>
        {
            var bundled = new HomebrewApp("ounceshell", "OunceShell", "tool", "kurumuz/ounceshell", HomebrewKind.App, Bundled: true);
            var plugin = new HomebrewApp("ftpd", "FTPD Plugin", "tool", "NerdsMcGee/kaihen-ftpd-plugin", HomebrewKind.Plugin);
            var foreign = new HomebrewApp("moonlight", "Moonlight", "stream", "Azkali/moonlight-nx2", HomebrewKind.App, HomebrewHost.GitLab);
            var normal = new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App);

            Equal(HomebrewAvailability.Bundled, HomebrewStateResolver.AvailabilityOf(bundled), "bundled");
            Equal(HomebrewAvailability.PluginUnsupported, HomebrewStateResolver.AvailabilityOf(plugin), "plugin");
            Equal(HomebrewAvailability.ForeignHost, HomebrewStateResolver.AvailabilityOf(foreign), "foreign");
            Equal(HomebrewAvailability.Installable, HomebrewStateResolver.AvailabilityOf(normal), "normal");

            True(HomebrewStateResolver.Resolve(bundled, null, null).Installed, "bundled is installed");
            False(HomebrewStateResolver.Resolve(plugin, null, null).CanInstall, "plugin cannot install");
            False(HomebrewStateResolver.Resolve(foreign, new[] { "moonlight.nro" }, null).CanInstall, "foreign cannot install");
        });

        Test("FTP の一覧に .nro があれば導入済み", () =>
        {
            var app = new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App, Match: ["retroarch"]);

            True(HomebrewStateResolver.Resolve(app, new[] { "RetroArch-v0.5.0.nro" }, null).Installed, "case insensitive");
            False(HomebrewStateResolver.Resolve(app, new[] { "retroarch" }, null).Installed, "not .nro");
            False(HomebrewStateResolver.Resolve(app, new[] { "other.nro" }, null).Installed, "other file");
            False(HomebrewStateResolver.Resolve(app, null, null).Installed, "no listing");
        });

        Test("このセッションで送ったものは導入済みになる", () =>
        {
            var app = new HomebrewApp("retroarch", "RetroArch", "emu", "NerdsMcGee/retroarch-s2", HomebrewKind.App);
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "retroarch" };
            True(HomebrewStateResolver.Resolve(app, null, installed).Installed, "session id");
        });

        Test("id ではなく 2 文字の一致では導入済みにしない（誤検知防止）", () =>
        {
            var app = new HomebrewApp("nx", "NX", "tool", "owner/nx", HomebrewKind.App);
            False(HomebrewStateResolver.Resolve(app, new[] { "nxdump.nro" }, null).Installed, "short hint ignored");
        });

        Section("ソフト（置き場所）");

        Test("sdcard/switch と switch の両方を候補にする", () =>
        {
            Equal(2, HomebrewRemotePaths.Candidates.Length, "candidates");
            Equal("sdcard/switch", HomebrewRemotePaths.Candidates[0], "primary");
            Equal("switch", HomebrewRemotePaths.Candidates[1], "fallback");
            Equal("sdcard/switch/app.nro", HomebrewRemotePaths.Combine("sdcard/switch", "app.nro"), "combine");
            Equal("switch/app.nro", HomebrewRemotePaths.Combine("switch/", "app.nro"), "trailing slash");
        });

        Test("FTP のポートは 1〜65535 のみ受け付ける", () =>
        {
            True(HomebrewSession.TrySetPort("1337", out _), "1337 ok");
            Equal(1337, HomebrewSession.Port, "port set");
            False(HomebrewSession.TrySetPort("0", out _), "0 rejected");
            False(HomebrewSession.TrySetPort("70000", out _), "70000 rejected");
            False(HomebrewSession.TrySetPort("abc", out _), "abc rejected");
            Equal(1337, HomebrewSession.Port, "unchanged after reject");
            HomebrewSession.Port = HomebrewSession.DefaultPort;
        });

        Section("exFAT 有効化（インストーラー検証）");

        Test("NRO0 マジックが offset 0x10 にあれば検証を通る", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var path = Path.Combine(dir, ExFatPlan.ExpectedInstallerName);
                var bytes = new byte[4096];
                Encoding.ASCII.GetBytes("NRO0").CopyTo(bytes, ExFatPlan.NroMagicOffset);
                File.WriteAllBytes(path, bytes);

                var check = ExFatPlan.ValidateInstaller(path);
                True(check.Ok, "ok");
                Equal(ExFatPlan.ExpectedInstallerName, check.FileName, "file name");
                Equal(4096L, check.Size, "size");
                False(check.NameMismatch, "name matches");
                Equal(ExFatPlan.ExpectedInstallerName, ExFatPlan.RemoteFileName(path), "remote name");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("マジック不一致・小さすぎる・拡張子違い・欠落は止める", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var badMagic = Path.Combine(dir, ExFatPlan.ExpectedInstallerName);
                File.WriteAllBytes(badMagic, new byte[4096]);
                var magic = ExFatPlan.ValidateInstaller(badMagic);
                False(magic.Ok, "magic ng");
                Equal("exfat.error.magic", magic.Error!.Value.Key, "magic key");

                var small = Path.Combine(dir, "small.nro");
                File.WriteAllBytes(small, new byte[8]);
                Equal("exfat.error.tooSmall", ExFatPlan.ValidateInstaller(small).Error!.Value.Key, "small key");

                var notNro = Path.Combine(dir, "installer.bin");
                File.WriteAllBytes(notNro, new byte[4096]);
                Equal("exfat.error.notNro", ExFatPlan.ValidateInstaller(notNro).Error!.Value.Key, "ext key");

                Equal(
                    "exfat.error.notFound",
                    ExFatPlan.ValidateInstaller(Path.Combine(dir, "missing.nro")).Error!.Value.Key,
                    "missing key");
                Equal("exfat.error.noFile", ExFatPlan.ValidateInstaller(null).Error!.Value.Key, "null key");
                Equal("exfat.error.noFile", ExFatPlan.ValidateInstaller("  ").Error!.Value.Key, "blank key");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("名前が違っても警告のみで検証は通る", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var path = Path.Combine(dir, "renamed-installer.nro");
                var bytes = new byte[1024];
                Encoding.ASCII.GetBytes("NRO0").CopyTo(bytes, ExFatPlan.NroMagicOffset);
                File.WriteAllBytes(path, bytes);

                var check = ExFatPlan.ValidateInstaller(path);
                True(check.Ok, "ok despite name");
                True(check.NameMismatch, "name mismatch flagged");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Section("exFAT 有効化（ローカルフォルダ構成）");

        Test("構成が揃えば OK（件数と合計サイズのみ・鍵の中身は返らない）", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                const string sentinel = "SENTINEL-KEY-CONTENT-DO-NOT-READ";
                File.WriteAllText(Path.Combine(dir, "prod.keys"), sentinel);
                Directory.CreateDirectory(Path.Combine(dir, "nx1_fw", "sub"));
                File.WriteAllBytes(Path.Combine(dir, "nx1_fw", "a.bin"), new byte[100]);
                File.WriteAllBytes(Path.Combine(dir, "nx1_fw", "sub", "b.bin"), new byte[50]);
                Directory.CreateDirectory(Path.Combine(dir, "firmwares", "NX2_23_0_1"));
                File.WriteAllBytes(Path.Combine(dir, "firmwares", "NX2_23_0_1", "fw.nca"), new byte[200]);

                var check = ExFatPlan.CheckLocalFolder(dir);
                True(check.Ok, "folder ok");
                Equal(3, check.Entries.Count, "entries");
                Equal(1, check.Entries[0].FileCount, "prod.keys count");
                Equal((long)sentinel.Length, check.Entries[0].TotalBytes, "prod.keys size only");
                Equal(2, check.Entries[1].FileCount, "nx1_fw count (recursive)");
                Equal(150L, check.Entries[1].TotalBytes, "nx1_fw bytes");
                Equal(1, check.Entries[2].FileCount, "fw count");
                False(check.ToString().Contains(sentinel, StringComparison.Ordinal), "key content not in result");
                False(
                    string.Join("/", check.Entries.Select(entry => entry.ToString()))
                        .Contains(sentinel, StringComparison.Ordinal),
                    "key content not in entries");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("欠落・空フォルダ・存在しないルートは NG", () =>
        {
            var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "nx1_fw")); // 空
                var check = ExFatPlan.CheckLocalFolder(dir);
                False(check.Ok, "incomplete ng");
                False(check.Entries[0].Exists, "prod.keys missing");
                True(check.Entries[1].Exists, "nx1_fw exists");
                False(check.Entries[1].Ok, "nx1_fw empty ng");
                False(check.Entries[2].Exists, "fw missing");

                var missing = ExFatPlan.CheckLocalFolder(Path.Combine(dir, "nope"));
                False(missing.Ok, "missing root ng");
                Equal("exfat.folder.notFound", missing.Error!.Value.Key, "missing root key");

                var none = ExFatPlan.CheckLocalFolder(null);
                False(none.Ok, "null root ng");
                Equal("exfat.folder.none", none.Error!.Value.Key, "null root key");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("送信可否と次へ進める条件（同意・検証・接続先・任意チェック）", () =>
        {
            True(ExFatPlan.CanSend(true, true, true, false, true), "all ready");
            True(ExFatPlan.CanSend(true, true, true, false, true), "folder not chosen counts valid");
            False(ExFatPlan.CanSend(false, true, true, false, true), "no agreement");
            False(ExFatPlan.CanSend(true, false, true, false, true), "installer ng");
            False(ExFatPlan.CanSend(true, true, false, false, true), "no target");
            False(ExFatPlan.CanSend(true, true, true, true, true), "busy");
            False(ExFatPlan.CanSend(true, true, true, false, false), "chosen folder incomplete");

            True(ExFatPlan.CanAdvance(ExFatSendState.Sent, false), "sent advances");
            True(ExFatPlan.CanAdvance(ExFatSendState.Idle, true), "skipped advances");
            False(ExFatPlan.CanAdvance(ExFatSendState.Idle, false), "idle waits");
            False(ExFatPlan.CanAdvance(ExFatSendState.Failed, false), "failed waits");
            False(ExFatPlan.CanAdvance(ExFatSendState.Sending, true), "sending waits even if skipped");
        });

        Test("exFAT 文言キーが ja / en 両方にある", () =>
        {
            foreach (var key in new[]
                     {
                         "chip.exfat", "exfat.title", "exfat.warn.sd", "exfat.warn.ftp", "exfat.done",
                         "exfat.step3.body", "exfat.note.2211", "exfat.skip",
                     })
            {
                True(Strings.Ja.ContainsKey(key), $"ja {key}");
                True(Strings.En.ContainsKey(key), $"en {key}");
            }
        });

        Test("Core/ExFat は鍵ファイルの中身を読む API を使っていない", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var source = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "Core", "ExFat", "ExFatPlan.cs"));
            False(source.Contains("ReadAllBytes", StringComparison.Ordinal), "no ReadAllBytes");
            False(source.Contains("ReadAllText", StringComparison.Ordinal), "no ReadAllText");
            False(source.Contains("ReadAllLines", StringComparison.Ordinal), "no ReadAllLines");
            True(source.Contains("中身は開かない", StringComparison.Ordinal), "policy documented");
        });

        Section("同梱リソース");

        Test("ファームウェア・kaiHEN・旧ブリッジを同梱していない", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var csproj = File.ReadAllText(Path.Combine(root!, "src", "CivSetupWizard", "CivSetupWizard.csproj"));
            False(csproj.Contains("BridgeSeed", StringComparison.Ordinal), "no bridgeseed");
            False(csproj.Contains("firmware\\images", StringComparison.Ordinal), "no bundled firmware");
            True(csproj.Contains("third_party\\Civ-Autoloader", StringComparison.Ordinal), "notices bundled");
            False(Directory.Exists(Path.Combine(root!, "third_party", "firmware")), "old firmware dir gone");
        });

        Test("Civ-Autoloader のライセンスと第三者表記を同梱している", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");
            var dir = Path.Combine(root!, "third_party", "Civ-Autoloader");

            foreach (var name in new[] { "LICENSE-MIT.txt", "LICENSE-AGPL-3.0.txt", "LICENSE-APACHE-2.0.txt", "THIRD_PARTY_NOTICES.md" })
            {
                var path = Path.Combine(dir, name);
                True(File.Exists(path), $"{name} exists");
                True(new FileInfo(path).Length > 500, $"{name} has content");
            }
        });

        Section("ソースの自動チェック（残存物の検出）");

        Test("src と README に特定の名前・語が残っていない", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");

            var banned = new[] { "yyoossk", "blogspot", "記事" };
            var hits = ScanFor(root!, banned);

            True(hits.Count == 0, hits.Count == 0 ? "clean" : string.Join(" / ", hits.Take(5)));
        });

        Test("src に旧方式（Pico / UF2 / ブリッジ / 配列）の経路が残っていない", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");

            var banned = new[] { "Uf2Selector", "Uf2BootInfo", "INFO_UF2", "BOOTSEL", "PicoDriveLocator", "BridgeSeed", "FirmwareLayout", "BundledFirmware" };
            var hits = new List<string>();
            var sourceRoot = Path.Combine(root!, "src");
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root!, file);
                if (relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                    relative.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    foreach (var token in banned)
                    {
                        if (lines[i].Contains(token, StringComparison.Ordinal))
                        {
                            hits.Add($"{Path.GetFileName(file)}:{i + 1}:{token}");
                        }
                    }
                }
            }

            True(hits.Count == 0, hits.Count == 0 ? "clean" : string.Join(" / ", hits.Take(5)));
        });

        Test("チェック対象のファイルが実際に読めている（空振り検出）", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repository root");

            var files = RepoFiles(root!).ToList();
            True(files.Count >= 20, $"scanned files = {files.Count}");
            True(files.Any(f => f.EndsWith("Strings.cs", StringComparison.Ordinal)), "Strings.cs included");
            True(files.Any(f => f.EndsWith("README.md", StringComparison.Ordinal)), "README.md included");
        });

        Section("自動ダウンロード（ピン留め）");

        Test("ピンは固定バージョン・URL・SHA-256 を持つ（latest 追従なし）", () =>
        {
            Equal("1.7.0-beta", PinnedAssets.Esp32Package.Version, "esp32 version");
            Equal("20261219.1", PinnedAssets.Kaihen.Version, "kaihen version");
            Equal(21_005_617, PinnedAssets.Kaihen.Size, "kaihen size");
            Equal("8ca005f6e496b94eed6293eba591dc8fcd667289fcc6f699f90019db43a3cd68",
                PinnedAssets.Kaihen.Sha256, "kaihen sha256");
            foreach (var asset in PinnedAssets.All)
            {
                True(asset.Url.StartsWith("https://github.com/SeanHeuc/", StringComparison.Ordinal), asset.Id + " url");
                False(asset.Url.Contains("latest", StringComparison.OrdinalIgnoreCase), asset.Id + " no latest");
                Equal(64, asset.Sha256.Length, asset.Id + " sha length");
                True(asset.Size > 0, asset.Id + " size");
            }
        });

        Test("バージョンセットは3件で、ピンはセット単位に完結する", () =>
        {
            Equal(3, VersionSets.All.Count, "set count");
            Equal(3, VersionSets.All.Select(set => set.Id).Distinct().Count(), "unique ids");
            True(ReferenceEquals(VersionSets.Recommended, VersionSets.Default), "default is recommended");

            // 推奨セットは従来ピンと同一で、keys は新配置。
            True(ReferenceEquals(PinnedAssets.Esp32Package, VersionSets.Recommended.Esp32Package), "recommended esp32 pin");
            True(ReferenceEquals(PinnedAssets.Kaihen, VersionSets.Recommended.Kaihen), "recommended kaihen pin");
            Equal(0x390000L, VersionSets.Recommended.KeysOffset, "recommended keys offset");
            True(VersionSets.Recommended.Verified, "recommended verified");

            // 最新 beta は未検証で、kaiHEN は推奨と同じ 20261219.1。
            False(VersionSets.LatestBeta.Verified, "latest unverified");
            Equal("1.7.6-beta", VersionSets.LatestBeta.Esp32Package.Version, "latest esp32 version");
            Equal("Civ-Autoloader-esp32-1.7.6-beta.zip", VersionSets.LatestBeta.Esp32Package.FileName, "latest esp32 file");
            Equal(1_812_330, VersionSets.LatestBeta.Esp32Package.Size, "latest esp32 size");
            Equal("b1a151a24189ce1c8c18c21131838e84a2836c4ba508c5f9bd38a8efba51c11c",
                VersionSets.LatestBeta.Esp32Package.Sha256, "latest esp32 sha256");
            Equal(3_166_988, VersionSets.LatestBeta.AutoloaderS2.Size, "latest s2 size");
            Equal("654eac35235d77c0a19e56557e1398fd8c201a4dd7965c26c8d40ab5263ee1ec",
                VersionSets.LatestBeta.AutoloaderS2.Sha256, "latest s2 sha256");
            True(ReferenceEquals(PinnedAssets.Kaihen, VersionSets.LatestBeta.Kaihen), "latest kaihen pin");

            // 旧構成は keys 旧配置 + kaiHEN 20261208.1。
            Equal("1.6.1-beta", VersionSets.Legacy.Esp32Package.Version, "legacy esp32 version");
            Equal(1_756_372, VersionSets.Legacy.Esp32Package.Size, "legacy esp32 size");
            Equal("73a52c688be10c472d372c312f06ff3c22ce318547fa9cd15e4a4ef83cfb6d3b",
                VersionSets.Legacy.Esp32Package.Sha256, "legacy esp32 sha256");
            Equal(3_314_444, VersionSets.Legacy.AutoloaderS2.Size, "legacy s2 size");
            Equal("98ac941e538e35dc15f3adcd59d6ab746d0ce4b82201555019e0674ed5b38bf8",
                VersionSets.Legacy.AutoloaderS2.Sha256, "legacy s2 sha256");
            Equal("20261208.1", VersionSets.Legacy.Kaihen.Version, "legacy kaihen version");
            Equal(20_998_351, VersionSets.Legacy.Kaihen.Size, "legacy kaihen size");
            Equal("7c06c290fd7afda07fcddee1cae7f8ee26493d44a4071608ef05308ddf128e6e",
                VersionSets.Legacy.Kaihen.Sha256, "legacy kaihen sha256");
            Equal(0x510000L, VersionSets.Legacy.KeysOffset, "legacy keys offset");

            foreach (var set in VersionSets.All)
            {
                foreach (var asset in new[] { set.Esp32Package, set.AutoloaderS2, set.Kaihen })
                {
                    True(asset.Url.StartsWith("https://github.com/SeanHeuc/", StringComparison.Ordinal), set.Id + " " + asset.Id + " url");
                    False(asset.Url.Contains("latest", StringComparison.OrdinalIgnoreCase), set.Id + " " + asset.Id + " no latest");
                    Equal(64, asset.Sha256.Length, set.Id + " " + asset.Id + " sha length");
                    True(asset.Size > 0, set.Id + " " + asset.Id + " size");
                }
            }

            True(ReferenceEquals(VersionSets.Legacy, VersionSets.Find("legacy")), "find legacy");
            Null(VersionSets.Find("no-such-set"), "find unknown");
            Null(VersionSets.Find(null), "find null");
        });

        Test("バージョン選択はセッションと設定に残る", () =>
        {
            True(ReferenceEquals(PinnedAssets.Esp32Package, PlacementSession.CurrentSelection.Esp32Package), "default selection");
            var legacy = new VersionSelection(
                VersionSets.Legacy.Esp32Package, VersionSets.Legacy.AutoloaderS2, VersionSets.Legacy.Kaihen);
            PlacementSession.SetSelection(legacy);
            True(ReferenceEquals(legacy, PlacementSession.CurrentSelection), "session selection");
            PlacementSession.SetSelection(VersionSelection.Default);

            var tags = SettingsStore.ParseVersionTags(
                "{ \"autoloaderVersion\": \"1.7.6-beta\", \"kaihenVersion\": \"20261208.1\" }");
            Equal("1.7.6-beta", tags.Autoloader, "tag autoloader");
            Equal("20261208.1", tags.Kaihen, "tag kaihen");

            // 旧形式（セット ID）からはそのセットのバージョンに読み替える。
            var migrated = SettingsStore.ParseVersionTags("{ \"versionSet\": \"legacy\" }");
            Equal("1.6.1-beta", migrated.Autoloader, "migrated autoloader");
            Equal("20261208.1", migrated.Kaihen, "migrated kaihen");
            Equal((string?)null, SettingsStore.ParseVersionTags(null).Autoloader, "null json");
        });

        Test("GitHub リリース一覧を API JSON から組み立てる", () =>
        {
            const string autoloaderJson = """
                [
                  {
                    "tag_name": "v1.7.6-beta",
                    "assets": [
                      { "name": "Civ-Autoloader-esp32-1.7.6-beta.zip", "size": 1812330,
                        "browser_download_url": "https://example.invalid/esp32.zip",
                        "digest": "sha256:b1a151a24189ce1c8c18c21131838e84a2836c4ba508c5f9bd38a8efba51c11c" },
                      { "name": "Civ-Autoloader-S2.nro", "size": 3166988,
                        "browser_download_url": "https://example.invalid/s2.nro",
                        "digest": "sha256:654eac35235d77c0a19e56557e1398fd8c201a4dd7965c26c8d40ab5263ee1ec" },
                      { "name": "no-digest.bin", "size": 10,
                        "browser_download_url": "https://example.invalid/x.bin" }
                    ]
                  },
                  {
                    "tag_name": "v9.9.9",
                    "assets": [
                      { "name": "Civ-Autoloader-esp32-9.9.9.zip", "size": 10,
                        "browser_download_url": "https://example.invalid/only.zip",
                        "digest": "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }
                    ]
                  }
                ]
                """;
            var autoloader = GitHubReleases.ParseAutoloaderReleases(autoloaderJson);
            Equal(1, autoloader.Count, "only complete releases");
            Equal("1.7.6-beta", autoloader[0].Version, "version strips v");
            Equal("b1a151a24189ce1c8c18c21131838e84a2836c4ba508c5f9bd38a8efba51c11c",
                autoloader[0].Esp32Package.Sha256, "digest becomes pin sha");
            Equal(3_166_988, autoloader[0].AutoloaderS2.Size, "s2 size");

            const string kaihenJson = """
                [
                  {
                    "tag_name": "20261219.1",
                    "assets": [
                      { "name": "kaiHEN-20261219.1.zip", "size": 21005617,
                        "browser_download_url": "https://example.invalid/kaihen.zip",
                        "digest": "sha256:8ca005f6e496b94eed6293eba591dc8fcd667289fcc6f699f90019db43a3cd68" }
                    ]
                  }
                ]
                """;
            var kaihen = GitHubReleases.ParseKaihenReleases(kaihenJson);
            Equal(1, kaihen.Count, "kaihen count");
            Equal("20261219.1", kaihen[0].Version, "kaihen version");
            Equal("kaiHEN-20261219.1.zip", kaihen[0].Asset.FileName, "kaihen file");

            // 公式 kaiHEN 1.0.0（アンダースコア命名 kaihen_1_0_0.zip）も拾える。
            const string officialJson = """
                [
                  {
                    "tag_name": "1.0.0",
                    "published_at": "2026-12-29T19:32:01Z",
                    "assets": [
                      { "name": "kaihen_1_0_0.zip", "size": 21482550,
                        "browser_download_url": "https://example.invalid/kaihen100.zip",
                        "digest": "sha256:2b4d5c658fa0eff3858076c1e8fc7012b65b37c5ca6e5a94824433876a552e43" }
                    ]
                  }
                ]
                """;
            var official = GitHubReleases.ParseKaihenReleases(officialJson);
            Equal(1, official.Count, "official kaihen count");
            Equal("1.0.0", official[0].Version, "official kaihen version");
            Equal("kaihen_1_0_0.zip", official[0].Asset.FileName, "official kaihen file");

            // 公式と fork を混ぜると公開日時の新しい順（1.0.0 が先頭）。
            var merged = GitHubReleases.MergeKaihenReleases(official, kaihen);
            Equal(2, merged.Count, "merged kaihen count");
            Equal("1.0.0", merged[0].Version, "merged newest first");
            Equal("20261219.1", merged[1].Version, "merged second");
        });

        Test("書き込み配置は定義 JSON から読め、内蔵分は既知オフセットを持つ", () =>
        {
            const string json = """
                { "autoloader": {
                    "1.7.6-beta": { "keysOffset": "0x390000",
                        "images": [["0x0", "bootloader.bin"], ["0x10000", "Civ-Autoloader-esp32.bin"]] },
                    "broken": { "keysOffset": "zzz", "images": [] }
                } }
                """;
            var parsed = LayoutCatalog.Parse(json);
            Equal(1, parsed.Count, "broken entries skipped");
            Equal(0x390000L, parsed["1.7.6-beta"].KeysOffset, "parsed keys offset");
            Equal(2, parsed["1.7.6-beta"].Images.Count, "parsed images");

            Equal(0x390000L, LayoutCatalog.BuiltIn["1.7.0-beta"].KeysOffset, "builtin 1.7.0 keys");
            Equal(0x510000L, LayoutCatalog.BuiltIn["1.6.1-beta"].KeysOffset, "builtin 1.6.1 keys");
            Equal(5, LayoutCatalog.BuiltIn["1.7.6-beta"].Images.Count, "builtin images");

            // 定義ファイルの "default" 節（既定のバージョン選択）。
            const string withDefault = """
                { "default": { "autoloader": "1.7.7-beta", "kaihen": "1.0.0" },
                  "autoloader": { } }
                """;
            var remoteDefault = LayoutCatalog.ParseDefaultSelection(withDefault);
            Equal("1.7.7-beta", remoteDefault.Autoloader, "remote default autoloader");
            Equal("1.0.0", remoteDefault.Kaihen, "remote default kaihen");
            var noDefault = LayoutCatalog.ParseDefaultSelection("{ \"autoloader\": { } }");
            Equal(null, noDefault.Autoloader, "no default section autoloader");
            Equal(null, noDefault.Kaihen, "no default section kaihen");
        });

        Test("キャッシュ再利用と SHA 不一致での停止", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var payload = Encoding.UTF8.GetBytes("synthetic-payload");
                var asset = new PinnedAsset("t", "t.bin", "0", "https://example.invalid/t.bin",
                    payload.Length, Sha256(payload));
                var calls = 0;
                var cache = new PinnedDownloadCache(dir, (url, path, progress, ct) =>
                {
                    calls++;
                    File.WriteAllBytes(path, payload);
                    progress?.Invoke(payload.Length, payload.Length);
                    return Task.CompletedTask;
                });

                False(cache.TryGetCached(asset, out _), "no cache before download");
                var first = cache.GetAsync(asset, null, null, CancellationToken.None).GetAwaiter().GetResult();
                True(cache.TryGetCached(asset, out var cachedPath), "cached after download");
                Equal(first, cachedPath, "cached path");
                var progressCalls = 0;
                var second = cache.GetAsync(
                    asset, (_, _) => progressCalls++, null, CancellationToken.None)
                    .GetAwaiter().GetResult();
                Equal(first, second, "same cache path");
                Equal(1, calls, "downloaded once");
                Equal(0, progressCalls, "no progress on cache hit");
                // 明示的な再ダウンロードだけ取り直す
                cache.GetAsync(asset, null, null, CancellationToken.None, forceRefresh: true)
                    .GetAwaiter().GetResult();
                Equal(2, calls, "force refresh downloads again");

                var bad = asset with { Sha256 = new string('0', 64), FileName = "bad.bin" };
                var threw = false;
                try
                {
                    cache.GetAsync(bad, null, null, CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (PinnedDownloadException)
                {
                    threw = true;
                }

                True(threw, "sha mismatch stops");
                False(File.Exists(Path.Combine(dir, "bad.bin")), "no bad cache");
                False(File.Exists(Path.Combine(dir, "bad.bin.part")), "no part left");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("旧キャッシュ（LOCALAPPDATA）から移行して再利用する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var legacyDir = Path.Combine(dir, "legacy");
            var cacheDir = Path.Combine(dir, "cache");
            Directory.CreateDirectory(legacyDir);
            try
            {
                var payload = Encoding.UTF8.GetBytes("legacy-payload");
                var asset = new PinnedAsset("t", "t.bin", "0", "https://example.invalid/t.bin",
                    payload.Length, Sha256(payload));
                File.WriteAllBytes(Path.Combine(legacyDir, "t.bin"), payload);
                var calls = 0;
                var cache = new PinnedDownloadCache(
                    cacheDir,
                    (url, path, progress, ct) => { calls++; return Task.CompletedTask; },
                    legacyDir);
                True(cache.TryGetCached(asset, out var migrated), "legacy hit");
                Equal(Path.Combine(cacheDir, "t.bin"), migrated, "migrated path");
                True(File.Exists(migrated), "copied to new cache");
                var got = cache.GetAsync(asset, null, null, CancellationToken.None)
                    .GetAwaiter().GetResult();
                Equal(migrated, got, "reuse migrated");
                Equal(0, calls, "no download");
                // 移行は移動: 旧側に残らないので、新側を消したら復活しない
                False(File.Exists(Path.Combine(legacyDir, "t.bin")), "legacy removed after migration");
                File.Delete(migrated);
                False(cache.TryGetCached(asset, out _), "deleted cache is not cached");
                False(File.Exists(migrated), "deleted cache does not resurrect");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Section("SD カード配置");

        Test("ドライブ安全性: 固定/システムはブロック、exFAT は確認必須", () =>
        {
            DriveCandidate Make(string type, string fs, bool ready = true) =>
                new("E:\\", "SD", type, fs, 32L << 30, 16L << 30, ready);

            Equal(DriveVerdict.Ok, DriveSafety.Evaluate(Make("Removable", "FAT32"), "C:\\"), "fat32 ok");
            Equal(DriveVerdict.NeedsExFatConfirmation,
                DriveSafety.Evaluate(Make("Removable", "exFAT"), "C:\\"), "exfat confirm");
            Equal(DriveVerdict.Blocked, DriveSafety.Evaluate(Make("Fixed", "NTFS"), "C:\\"), "fixed blocked");
            Equal(DriveVerdict.Blocked,
                DriveSafety.Evaluate(Make("Removable", "FAT32") with { RootPath = "C:\\" }, "C:\\"), "system blocked");
            Equal(DriveVerdict.NotReady, DriveSafety.Evaluate(Make("Removable", "FAT32", false), "C:\\"), "not ready");
        });

        Test("FAT32 フォーマット判定・確認入力・コマンド生成", () =>
        {
            DriveCandidate Make(string type, string fs, long size = 32L << 30, bool ready = true) =>
                new("E:\\", "SD", type, fs, size, size / 2, ready);

            Equal(SdFormatVerdict.AlreadyFat32, SdFormat.Evaluate(Make("Removable", "FAT32"), "C:\\"), "already fat32");
            Equal(SdFormatVerdict.Allowed, SdFormat.Evaluate(Make("Removable", "exFAT"), "C:\\"), "exfat allowed");
            Equal(SdFormatVerdict.Allowed, SdFormat.Evaluate(Make("Removable", "NTFS"), "C:\\"), "ntfs allowed");
            Equal(SdFormatVerdict.Blocked, SdFormat.Evaluate(Make("Fixed", "exFAT"), "C:\\"), "fixed blocked");
            Equal(SdFormatVerdict.Blocked,
                SdFormat.Evaluate(Make("Removable", "exFAT") with { RootPath = "C:\\" }, "C:\\"), "system blocked");
            Equal(SdFormatVerdict.NotReady, SdFormat.Evaluate(Make("Removable", "exFAT", ready: false), "C:\\"), "not ready");

            True(SdFormat.ConfirmationMatches("E", "E:\\"), "letter only");
            True(SdFormat.ConfirmationMatches("e:", "E:\\"), "lowercase with colon");
            True(SdFormat.ConfirmationMatches(" E: ", "E:\\"), "trimmed");
            False(SdFormat.ConfirmationMatches("F:", "E:\\"), "wrong letter");
            False(SdFormat.ConfirmationMatches("E:\\", "E:\\"), "path rejected");
            False(SdFormat.ConfirmationMatches("", "E:\\"), "empty rejected");
            False(SdFormat.ConfirmationMatches("E", "not-a-drive"), "bad root rejected");

            var args = SdFormat.FormatArguments("e:\\");
            Equal("E:", args[0], "arg drive");
            True(args.Contains("/FS:FAT32"), "arg fs");
            True(args.Contains("/Q"), "arg quick");
            True(args.Contains("/Y"), "arg yes");

            False(SdFormat.IsLargeCard(Make("Removable", "exFAT", 32L << 30)), "32GiB not large");
            True(SdFormat.IsLargeCard(Make("Removable", "exFAT", 64L << 30)), "64GiB large");
        });

        Test("ドライブ一覧の絞り込み: 既定は SD 候補のみ、表示時は選択不可を区別", () =>
        {
            DriveCandidate Make(string root, string type, long size = 64L << 30, bool ready = true) =>
                new(root, "VOL", type, "NTFS", size, size / 2, ready);

            var drives = new[]
            {
                Make("C:\\", "Fixed"),                       // システム
                Make("D:\\", "Fixed"),                       // 固定
                Make("E:\\", "Removable", 32L << 30),        // SD 候補
                Make("F:\\", "Removable", 0, ready: false),  // メディアなし
                Make("G:\\", "Removable", 0),                // 容量 0
                Make("J:\\", "Network", 50008L << 30),       // NAS
                Make("K:\\", "CDRom"),                       // その他
            };

            Equal(DriveCategory.System, DriveFilter.Classify(drives[0], "C:\\"), "system");
            Equal(DriveCategory.Fixed, DriveFilter.Classify(drives[1], "C:\\"), "fixed");
            Equal(DriveCategory.Candidate, DriveFilter.Classify(drives[2], "C:\\"), "candidate");
            Equal(DriveCategory.NoMedia, DriveFilter.Classify(drives[3], "C:\\"), "no media");
            Equal(DriveCategory.NoMedia, DriveFilter.Classify(drives[4], "C:\\"), "zero size");
            Equal(DriveCategory.Network, DriveFilter.Classify(drives[5], "C:\\"), "network");
            Equal(DriveCategory.Other, DriveFilter.Classify(drives[6], "C:\\"), "cdrom");
            // システムドライブはリムーバブルでもシステム扱い。
            Equal(DriveCategory.System,
                DriveFilter.Classify(Make("C:\\", "Removable"), "C:\\"), "system removable");

            var candidates = DriveFilter.Filter(drives, "C:\\", showAll: false);
            Equal(1, candidates.Count, "default shows candidates only");
            Equal("E:\\", candidates[0].RootPath, "candidate is E:");

            var all = DriveFilter.Filter(drives, "C:\\", showAll: true);
            Equal(drives.Length, all.Count, "show all");
            Equal("E:\\", all[0].RootPath, "candidate first");
            Equal("D:\\", all[1].RootPath, "fixed second");
            Equal("C:\\", all[^1].RootPath, "system last");

            True(DriveFilter.IsSelectable(drives[2], "C:\\"), "candidate selectable");
            True(DriveFilter.IsSelectable(drives[1], "C:\\"), "fixed selectable when shown");
            False(DriveFilter.IsSelectable(drives[0], "C:\\"), "system not selectable");
            False(DriveFilter.IsSelectable(drives[5], "C:\\"), "network not selectable");
            False(DriveFilter.IsSelectable(drives[3], "C:\\"), "no media not selectable");
            False(DriveFilter.IsSelectable(drives[6], "C:\\"), "cdrom not selectable");

            // 固定ドライブは明示表示時のみ配置可。フォーマットは常にリムーバブルのみ。
            var fixedFat = Make("D:\\", "Fixed") with { FileSystem = "FAT32" };
            Equal(DriveVerdict.Blocked, DriveSafety.Evaluate(fixedFat, "C:\\"), "fixed blocked by default");
            Equal(DriveVerdict.Ok,
                DriveSafety.Evaluate(fixedFat, "C:\\", allowFixedDrive: true), "fixed allowed when shown");
            Equal(SdFormatVerdict.Blocked, SdFormat.Evaluate(fixedFat, "C:\\"), "fixed format blocked");
            var network = Make("J:\\", "Network") with { FileSystem = "FAT32" };
            Equal(DriveVerdict.Blocked,
                DriveSafety.Evaluate(network, "C:\\", allowFixedDrive: true), "network always blocked");
        });

        Test("ドライブ選択: トグルで維持・消えたら未選択・固定は自動選択しない", () =>
        {
            DriveCandidate Make(string root, string type, long size = 64L << 30, bool ready = true) =>
                new(root, "VOL", type, "NTFS", size, size / 2, ready);

            var drives = new[]
            {
                Make("C:\\", "Fixed"),                       // システム
                Make("D:\\", "Fixed", 1863L << 30),          // 固定（実機で誤選択された形）
                Make("K:\\", "Removable", 249L << 30),       // SD 候補
                Make("J:\\", "Network", 50008L << 30),       // NAS
            };
            var candidatesOnly = DriveFilter.Filter(drives, "C:\\", showAll: false);
            var all = DriveFilter.Filter(drives, "C:\\", showAll: true);

            // 未選択のときだけ SD 候補を自動選択する。
            Equal(0, DriveFilter.ResolveSelection(candidatesOnly, "C:\\", null),
                "auto-select candidate");
            var allIndex = DriveFilter.ResolveSelection(all, "C:\\", null);
            Equal("K:\\", all[allIndex].RootPath, "auto-select candidate even when showing all");

            // 「すべてのドライブを表示」ON でも選択中（K:）を維持し、D: へ移らない。
            var kept = DriveFilter.ResolveSelection(all, "C:\\", "K:\\");
            Equal("K:\\", all[kept].RootPath, "toggle on keeps selection");
            // OFF に戻しても維持する。
            Equal(0, DriveFilter.ResolveSelection(candidatesOnly, "C:\\", "K:\\"),
                "toggle off keeps selection");
            // 明示表示で固定ドライブを選んでいた場合は、そのまま維持する。
            var fixedKept = DriveFilter.ResolveSelection(all, "C:\\", "D:\\");
            Equal("D:\\", all[fixedKept].RootPath, "explicit fixed selection kept");

            // 選択中が絞り込みで消えたら未選択（別のドライブを勝手に選ばない）。
            Equal(-1, DriveFilter.ResolveSelection(candidatesOnly, "C:\\", "D:\\"),
                "filtered out selection cleared");
            Equal(-1, DriveFilter.ResolveSelection(all, "C:\\", "Z:\\"),
                "removed drive cleared");

            // 候補が無く固定/システム/ネットワークだけなら自動選択しない。
            var noCandidate = DriveFilter.Filter(
                new[] { drives[0], drives[1], drives[3] }, "C:\\", showAll: true);
            Equal(-1, DriveFilter.ResolveSelection(noCandidate, "C:\\", null),
                "never auto-select fixed/system/network");
        });

        Test("文言: 6導入の手順・Wi-Fi/DNS前提・N-Hole説明（ja/en）", () =>
        {
            foreach (var key in new[]
                     {
                         "s6.step1.title", "s6.step2.title", "s6.step3.title", "s6.step4.title",
                         "s6.step5.title", "s6.step6.title", "s6.step7.title",
                         "s6.step1.check", "s6.step2.check", "s6.step3.check", "s6.step4.check",
                         "s6.step5.check", "s6.step6.check", "s6.step7.check",
                         "s6.net.title", "s6.net.body", "s6.fail.title", "s6.fail.body",
                         "s4.nhole.title", "s4.nhole.body",
                         "sd.drive.selectionCleared", "sd.drive.pickOne",
                     })
            {
                True(Strings.Ja.ContainsKey(key), $"ja {key}");
                True(Strings.En.ContainsKey(key), $"en {key}");
            }

            True(Strings.Ja["s6.step2.body"].Contains("家の Wi-Fi"), "ja step2 home wifi");
            True(Strings.Ja["s6.step3.body"].Contains("マルチプレイヤー"), "ja step3 lobby");
            True(Strings.Ja["s6.step3.body"].Contains("ワイヤレス"), "ja step3 wireless");
            True(Strings.Ja["s6.step3.body"].Contains("ロビーをホストする"), "ja step3 host lobby");
            True(!Strings.Ja["s6.step3.body"].Contains("MULTIPLAYER"), "ja step3 no english menu");
            True(Strings.Ja["s6.step5.body"].Contains("Install finished"), "ja step5 finished");
            True(Strings.Ja["s6.step6.body"].Contains("ゲームをロード"), "ja step6 load game");
            True(Strings.Ja["s6.step1.title"].Contains("Switch2 本体"), "ja step1 switch2");
            True(Strings.Ja["s6.step2.body"].Contains("Wi-Fi の電波はオン"), "ja step2 wifi radio on");
            True(Strings.Ja["s6.step2.body"].Contains("機内モード設定で Wi-Fi だけオン"), "ja step2 airplane wifi");
            True(!Strings.Ja["s6.step2.body"].Contains("機内モードなどオフライン"), "ja step2 no misleading airplane");
            True(Strings.Ja["s6.step4.body"].Contains("Wi-Fi 一覧で「N-Hole」"), "ja step4 nhole check");
            True(Strings.Ja["s6.step4.body"].Contains("RST（EN）"), "ja step4 rst");
            True(Strings.Ja["s6.fail.body"].Contains("N-Hole"), "ja fail nhole check");
            True(Strings.Ja["s4.desc"].Contains("Wi-Fi の接続設定が 1 つもない"), "ja s4 desc");
            True(Strings.Ja["s4.step1.title"].Contains("Switch2 本体に Wi-Fi 接続設定がある場合のみ"), "ja s4 step1 title");
            True(!Strings.Ja.ContainsKey("s5.check.inserted"), "ja s5 no duplicate insert check");
            True(!Strings.En.ContainsKey("s5.check.inserted"), "en s5 no duplicate insert check");
            True(Strings.Ja["s6.net.body"].Contains("DNS は Wi-Fi 接続ごと"), "ja dns per connection");
            True(Strings.Ja["s6.net.body"].Contains("インターネットに接続しないなら DNS 設定は不要"), "ja dns not needed offline");
            True(Strings.Ja["s6.fail.body"].Contains("セーブデータを削除"), "ja retry by deleting save");
            True(Strings.Ja["s4.step1.body"].Contains("接続が 1 つも無ければ"), "ja s4 dns premise");
            True(Strings.Ja["s4.nhole.body"].Contains("N-Hole"), "ja s4 nhole");
            True(Strings.Ja["s3.notes.body"].Contains("BOOT"), "ja s3 nhole boot");
            True(Strings.En["s6.net.body"].Contains("DNS is set per Wi-Fi connection"), "en dns premise");
            True(Strings.En["s4.nhole.body"].Contains("N-Hole"), "en s4 nhole");
            True(Strings.En["s6.step3.body"].Contains("MULTIPLAYER"), "en step3 english menu");
            True(Strings.En["s6.step4.body"].Contains("N-Hole"), "en step4 nhole check");
            True(Strings.En["s6.step2.body"].Contains("airplane mode"), "en step2 airplane note");
            True(Strings.Ja.ContainsKey("s3.skip") && Strings.En.ContainsKey("s3.skip"), "s3 skip strings");
            True(Strings.Ja["s3.skip.note"].Contains("未書き込み"), "ja s3 skip warning");
            // micronag: 通常 microSD 挿入時の警告説明（6導入ステップ1・S5・準備、ja/en）
            True(Strings.Ja["s6.step1.body"].Contains("microSD Express メモリーカード以外は使えません"), "ja step1 micronag warning");
            True(Strings.Ja["s6.step1.body"].Contains("故障ではありません"), "ja step1 not a fault");
            True(Strings.Ja["s6.step1.body"].Contains("HOME ボタンを押して"), "ja step1 home dismiss");
            True(Strings.Ja["s6.step1.body"].Contains("本体でフォーマットはしないでください"), "ja step1 do not format");
            True(Strings.Ja["s6.step1.body"].Contains("kaiHEN はこのカードを読み込めます"), "ja step1 kaihen reads card");
            True(Strings.Ja["s6.step1.body"].Contains("microSD Express（exFAT）の場合はこの警告は出ません"), "ja step1 express no warning");
            True(Strings.Ja["s5.note"].Contains("HOME ボタンで閉じてください"), "ja s5 micronag home");
            True(Strings.Ja["s5.note"].Contains("フォーマットはしないでください"), "ja s5 do not format");
            True(Strings.Ja["s2.group2.body"].Contains("HOME ボタンで閉じれば使えます"), "ja s2 micronag home");
            // 準備リスト用途別グループ（ja/en）
            True(Strings.Ja["s2.group1.heading"].Contains("ESP32 書き込み用"), "ja s2 group1");
            True(Strings.Ja["s2.group2.heading"].Contains("SD / kaiHEN 導入用"), "ja s2 group2");
            True(Strings.Ja["s2.group3.heading"].Contains("exFAT 有効化用"), "ja s2 group3");
            True(Strings.Ja["s2.group1.body"].Contains("prod.keys（自分で用意）"), "ja s2 prodkeys self");
            True(Strings.Ja["s2.group1.body"].Contains("自動ダウンロード可"), "ja s2 package auto");
            True(Strings.Ja["s2.group2.body"].Contains("kaiHEN（自動ダウンロード可）"), "ja s2 kaihen auto");
            True(Strings.Ja["s2.group3.body"].Contains("AIO NX2 Local Updater v1.0.1"), "ja s2 aio");
            True(Strings.Ja["s2.group3.body"].Contains("Switch 1 ファームウェアダンプ nx1_fw/（自分で用意）"), "ja s2 nx1 fw");
            True(Strings.Ja["s2.group3.body"].Contains("Switch 2 ファームウェア 23.0.1"), "ja s2 nx2 fw");
            True(Strings.Ja["s2.group3.body"].Contains("同梱・自動ダウンロードはしません"), "ja s2 fw not bundled");
            True(Strings.Ja["s2.group3.body"].Contains("microSD Express"), "ja s2 express");
            True(Strings.En["s2.group1.heading"].Contains("flashing the ESP32"), "en s2 group1");
            True(Strings.En["s2.group3.body"].Contains("Switch 1 firmware dump"), "en s2 nx1 fw");
            True(Strings.En["s2.group3.body"].Contains("Never bundled or auto-downloaded"), "en s2 fw not bundled");
            True(Strings.En["s2.group2.body"].Contains("kaiHEN (auto-downloadable)"), "en s2 kaihen auto");
            True(!Strings.Ja.ContainsKey("s2.item1.title") && !Strings.En.ContainsKey("s2.item1.title"), "s2 old items removed");
            True(Strings.En["s6.step1.body"].Contains("only microSD Express cards can be used"), "en step1 micronag warning");
            True(Strings.En["s6.step1.body"].Contains("press the HOME button"), "en step1 home dismiss");
            True(Strings.En["s6.step1.body"].Contains("Do not format the card on the console"), "en step1 do not format");
            True(Strings.En["s6.step1.body"].Contains("kaiHEN can read this card"), "en step1 kaihen reads card");
            True(Strings.En["s5.note"].Contains("press HOME to dismiss"), "en s5 micronag home");
        });

        Test("6導入: 全ステップチェックか飛ばすで次へ進める", () =>
        {
            Equal(7, AutoloaderStepChecks.StepCount, "step count");
            var none = new bool[7];
            False(AutoloaderStepChecks.CanAdvance(none, skipped: false), "none waits");
            Equal(7, AutoloaderStepChecks.RemainingCount(none, skipped: false), "none remaining");

            var partial = new[] { true, true, true, false, false, false, false };
            False(AutoloaderStepChecks.CanAdvance(partial, skipped: false), "partial waits");
            Equal(4, AutoloaderStepChecks.RemainingCount(partial, skipped: false), "partial remaining");

            var almost = new[] { true, true, true, true, true, true, false };
            False(AutoloaderStepChecks.CanAdvance(almost, skipped: false), "6/7 waits");

            var all = new[] { true, true, true, true, true, true, true };
            True(AutoloaderStepChecks.CanAdvance(all, skipped: false), "all advances");
            Equal(0, AutoloaderStepChecks.RemainingCount(all, skipped: false), "all remaining 0");

            // 飛ばす場合はステップチェック不要。
            True(AutoloaderStepChecks.CanAdvance(none, skipped: true), "skip advances");
            True(AutoloaderStepChecks.CanAdvance(partial, skipped: true), "skip with partial advances");
            Equal(0, AutoloaderStepChecks.RemainingCount(none, skipped: true), "skip remaining 0");

            // ステップ数が合わない配列では進めない（飛ばす場合を除く）。
            False(AutoloaderStepChecks.CanAdvance(new[] { true, true, true }, skipped: false),
                "short array waits");
            True(Strings.Ja["s6.hint.wait"].Contains("全ステップ"), "ja hint all steps");
            True(Strings.En["s6.hint.wait"].Contains("every step"), "en hint every step");
        });

        Test("文言: 「必須4鍵」ではなく「必要な鍵4つを確認済み」", () =>
        {
            Equal("prod.keys（必要な鍵 4 つを確認済み）", Strings.Ja["s3.check.keys"], "ja checklist");
            True(Strings.Ja.Values.All(v =>
                !v.Contains("必須 4 鍵") && !v.Contains("必須4鍵") && !v.Contains("必須鍵")),
                "ja has no 必須鍵 wording");
            Equal("prod.keys (the four needed keys are verified)",
                Strings.En["s3.check.keys"], "en checklist");
            True(Strings.En.Values.All(v => !v.Contains("four required keys")),
                "en has no four required keys wording");
        });

        Test("kaiHEN zip の配置計画（sdcard/ 展開・必須検証・上書き一覧）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(Path.Combine(target, "kaihen"));
            File.WriteAllText(Path.Combine(target, "hbmenu.nro"), "old");
            File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
            var zip = Path.Combine(dir, "kaihen.zip");
            WriteKaihenZip(zip, includeBootstrapInSdcard: true);
            try
            {
                var plan = KaihenPackage.TryPlan(zip, target, out var error);
                NotNull(plan, "plan: " + error.Key);
                True(plan!.Files.Any(f => f.RelativePath == "kaihen/bootstrap.bin"), "bootstrap planned");
                True(plan.OverwritePaths.Contains("hbmenu.nro"), "overwrite listed");
                True(plan.KaihenFolderExists, "kaihen folder exists");

                var s2 = Path.Combine(dir, "Civ-Autoloader-S2.nro");
                File.WriteAllText(s2, "s2");
                var result = SdCardInstaller.Install(
                    zip, plan, target, s2, new DateTime(2026, 12, 9, 9, 45, 0),
                    null, null, CancellationToken.None);
                True(result.Ok, "install ok: " + result.Message.Key);
                Equal("kaihen.bak-20261209-094500", result.BackupFolderName, "backup name");
                True(Directory.Exists(Path.Combine(target, "kaihen.bak-20261209-094500")), "backup exists");
                True(File.Exists(Path.Combine(target, "kaihen", "bootstrap.bin")), "bootstrap installed");
                True(File.Exists(Path.Combine(target, "switch", "Civ-Autoloader-S2.nro")), "s2 installed");
                Equal("keep", File.ReadAllText(Path.Combine(target, "keep.txt")), "unrelated untouched");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("新配布物（bootstrap.bin が kaihen/bin/ 配下）も計画でき、カード確認は新旧どちらの配置でも complete", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(target);
            var zip = Path.Combine(dir, "kaihen.zip");
            WriteKaihenZip(zip, includeBootstrapInSdcard: true, bootstrapInBin: true);
            try
            {
                var plan = KaihenPackage.TryPlan(zip, target, out var error);
                NotNull(plan, "plan: " + error.Key);
                True(plan!.Files.Any(f => f.RelativePath == "kaihen/bin/bootstrap.bin"), "bootstrap in bin planned");

                var s2 = Path.Combine(dir, "Civ-Autoloader-S2.nro");
                File.WriteAllText(s2, "s2");
                var result = SdCardInstaller.Install(
                    zip, plan, target, s2, new DateTime(2026, 12, 22, 15, 0, 0),
                    null, null, CancellationToken.None);
                True(result.Ok, "install ok: " + result.Message.Key);
                True(KaihenCardCheck.CheckCard(target).Complete, "card complete (new layout)");

                // 旧配置だけのカードも complete になる（旧版で導入した利用者向け）。
                File.Delete(Path.Combine(target, "kaihen", "bin", "bootstrap.bin"));
                File.WriteAllText(Path.Combine(target, "kaihen", "bootstrap.bin"), "old");
                True(KaihenCardCheck.CheckCard(target).Complete, "card complete (old layout)");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("旧配布物（bootstrap.bin が zip ルートのみ）も kaihen/ へ寄せる", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var zip = Path.Combine(dir, "kaihen.zip");
            WriteKaihenZip(zip, includeBootstrapInSdcard: false);
            try
            {
                var plan = KaihenPackage.TryPlan(zip, dir, out var error);
                NotNull(plan, "plan: " + error.Key);
                True(plan!.Files.Any(f => f.RelativePath == "kaihen/bootstrap.bin"), "bootstrap remapped");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("トラバーサルと必須不足の zip は停止する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var evil = Path.Combine(dir, "evil.zip");
                using (var archive = ZipFile.Open(evil, ZipArchiveMode.Create))
                {
                    var entry = archive.CreateEntry("sdcard/../evil.txt");
                    using var stream = entry.Open();
                    stream.WriteByte(1);
                }

                Null(KaihenPackage.TryPlan(evil, dir, out var evilError), "traversal rejected");
                Equal("sd.pkg.unsafePath", evilError.Key, "traversal key");

                var empty = Path.Combine(dir, "empty.zip");
                using (var archive = ZipFile.Open(empty, ZipArchiveMode.Create))
                {
                    var entry = archive.CreateEntry("sdcard/readme.txt");
                    using var stream = entry.Open();
                    stream.WriteByte(1);
                }

                Null(KaihenPackage.TryPlan(empty, dir, out var emptyError), "missing required rejected");
                Equal("sd.pkg.missingRequired", emptyError.Key, "missing key");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("バックアップ命名の衝突回避", () =>
        {
            var taken = new HashSet<string> { "kaihen.bak-20261209-094500" };
            var name = SdCardInstaller.BackupName(
                "kaihen", new DateTime(2026, 12, 9, 9, 45, 0), taken.Contains);
            Equal("kaihen.bak-20261209-094500-2", name, "collision suffix");
        });

        Section("配置経路（SD カード経由 / FTP 経由）");

        Test("配置経路の既定は SD 経由、コード往復と不明値", () =>
        {
            Equal(PlacementRoute.SdCard, PlacementRoutes.Default, "default sd");
            Equal("sd", PlacementRoutes.Code(PlacementRoute.SdCard), "sd code");
            Equal("ftp", PlacementRoutes.Code(PlacementRoute.Ftp), "ftp code");
            Equal(PlacementRoute.SdCard, PlacementRoutes.Parse("sd"), "parse sd");
            Equal(PlacementRoute.Ftp, PlacementRoutes.Parse(" FTP "), "parse ftp");
            Null(PlacementRoutes.Parse("usb"), "unknown null");
            Null(PlacementRoutes.Parse(null), "null null");
        });

        Test("配置経路を設定に保存・復元できる（他項目と共存）", () =>
        {
            var path = TempPath();
            try
            {
                var store = new SettingsStore(path);
                Null(store.LoadPlacementRoute(), "unset null");
                True(store.TrySavePlacementRoute(PlacementRoute.Ftp, out _), "save ftp");
                True(store.TrySaveLanguage(AppLanguage.English, out _), "save language");
                var reloaded = new SettingsStore(path);
                Equal(PlacementRoute.Ftp, reloaded.LoadPlacementRoute(), "ftp restored");
                Equal(AppLanguage.English, reloaded.LoadLanguage(), "language kept");
                True(reloaded.TrySavePlacementRoute(PlacementRoute.SdCard, out _), "save sd");
                Equal(PlacementRoute.SdCard, new SettingsStore(path).LoadPlacementRoute(), "sd restored");
            }
            finally
            {
                Cleanup(path);
            }
        });

        Test("ESP32 を抜いてよいのは SD 経由だけ、S8 SD 経由のゲーティング", () =>
        {
            True(PlacementRoutes.CanUnplugEsp32AfterInstall(PlacementRoute.SdCard), "sd unplug ok");
            False(PlacementRoutes.CanUnplugEsp32AfterInstall(PlacementRoute.Ftp), "ftp keep powered");
            True(PlacementRoutes.CanAdvanceExFatSdRoute(installerPlaced: true, skipped: false), "placed advances");
            False(PlacementRoutes.CanAdvanceExFatSdRoute(installerPlaced: false, skipped: false), "not placed waits");
            True(PlacementRoutes.CanAdvanceExFatSdRoute(installerPlaced: false, skipped: true), "enable unchecked advances");
        });

        Test("6 exFATファイル / 5 SD準備のゲーティング（記録だけでは進めない）", () =>
        {
            // 6: 「有効化する」はカード実地確認が揃ったときだけ、
            // 「有効化しない／有効化済み」は配置なしで進める
            True(PlacementRoutes.CanAdvanceExFatFilesPage(ExFatChoice.Activate, cardComplete: true), "card complete advances");
            False(PlacementRoutes.CanAdvanceExFatFilesPage(ExFatChoice.Activate, cardComplete: false), "record only waits");
            True(PlacementRoutes.CanAdvanceExFatFilesPage(ExFatChoice.SkipOrAlreadyActivated, cardComplete: false), "skip-or-already advances");
            // 5: カード確認 or 手動チェック、かつ配置済み or バージョン手動チェック
            True(PlacementRoutes.CanAdvanceSdPreparation(true, false, true, false), "card + installed");
            True(PlacementRoutes.CanAdvanceSdPreparation(true, false, false, true), "card + manual version");
            False(PlacementRoutes.CanAdvanceSdPreparation(true, false, false, false), "card only waits for version");
            True(PlacementRoutes.CanAdvanceSdPreparation(false, true, false, true), "manual both");
            False(PlacementRoutes.CanAdvanceSdPreparation(false, false, true, true), "no placement evidence waits");
            False(PlacementRoutes.CanAdvanceSdPreparation(false, true, false, false), "manual placed only waits");
        });

        Test("kaiHEN カード実地確認（必須ファイルの有無）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var empty = KaihenCardCheck.CheckCard(dir);
                False(empty.Complete, "empty card incomplete");
                Equal(KaihenPackage.RequiredFiles.Count + 1, empty.MissingFiles.Count, "all missing");
                foreach (var relative in KaihenPackage.RequiredFiles)
                {
                    var full = Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.WriteAllText(full, "x");
                }

                File.WriteAllText(
                    Path.Combine(dir, "kaihen", "bin", "bootstrap.bin"), "x");
                True(KaihenCardCheck.CheckCard(dir).Complete, "all present complete");
                File.WriteAllText(Path.Combine(dir, "hbmenu.nro"), string.Empty);
                False(KaihenCardCheck.CheckCard(dir).Complete, "empty file incomplete");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("追加配置計画（.nro のみ・重複と欠落で停止・exFAT 配置先）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var app = Path.Combine(dir, "tool.nro");
                File.WriteAllText(app, "nro");
                var installer = Path.Combine(dir, "nx2-exfat-installer.nro");
                File.WriteAllText(installer, "installer");

                var plan = SdExtraPlan.TryPlan([(app, false), (installer, true)], out var error);
                NotNull(plan, "plan: " + error.Key);
                Equal("switch/tool.nro", plan![0].RelativePath, "app dest");
                Equal("switch/nx2-exfat-installer/nx2-exfat-installer.nro", plan[1].RelativePath, "installer dest");

                var dupDir = Path.Combine(dir, "sub");
                Directory.CreateDirectory(dupDir);
                var dup = Path.Combine(dupDir, "tool.nro");
                File.WriteAllText(dup, "dup");
                Null(SdExtraPlan.TryPlan([(app, false), (dup, false)], out var dupError), "dup rejected");
                Equal("sd.extra.duplicate", dupError.Key, "dup key");

                var text = Path.Combine(dir, "memo.txt");
                File.WriteAllText(text, "x");
                Null(SdExtraPlan.TryPlan([(text, false)], out var textError), "txt rejected");
                Equal("sd.extra.notNro", textError.Key, "txt key");

                Null(SdExtraPlan.TryPlan([(Path.Combine(dir, "missing.nro"), false)], out var missError),
                    "missing rejected");
                Equal("sd.extra.notFound", missError.Key, "missing key");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("SD 配置でソフトと exFAT インストーラーを一緒に置く（既存は退避）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(Path.Combine(target, "switch", "nx2-exfat-installer"));
            File.WriteAllText(Path.Combine(target, "switch", "tool.nro"), "old-tool");
            File.WriteAllText(
                Path.Combine(target, "switch", "nx2-exfat-installer", "nx2-exfat-installer.nro"), "old-installer");
            var zip = Path.Combine(dir, "kaihen.zip");
            WriteKaihenZip(zip, includeBootstrapInSdcard: true);
            try
            {
                var app = Path.Combine(dir, "tool.nro");
                File.WriteAllText(app, "new-tool");
                var installer = Path.Combine(dir, "nx2-exfat-installer.nro");
                File.WriteAllText(installer, "new-installer");
                var extras = SdExtraPlan.TryPlan([(app, false), (installer, true)], out var extraError);
                NotNull(extras, "extras: " + extraError.Key);

                var plan = KaihenPackage.TryPlan(zip, target, out var error);
                NotNull(plan, "plan: " + error.Key);
                var result = SdCardInstaller.Install(
                    zip, plan!, target, null, extras!, null, new DateTime(2026, 12, 10, 0, 45, 0),
                    null, null, CancellationToken.None);
                True(result.Ok, "install ok: " + result.Message.Key);
                Equal("new-tool", File.ReadAllText(Path.Combine(target, "switch", "tool.nro")), "app placed");
                Equal(
                    "new-installer",
                    File.ReadAllText(Path.Combine(
                        target, "switch", "nx2-exfat-installer", "nx2-exfat-installer.nro")),
                    "installer placed in its folder");
                True(
                    Directory.EnumerateFiles(Path.Combine(target, "switch"), "tool.nro.bak-*").Any(),
                    "old app backed up");
                True(
                    Directory.EnumerateFiles(
                        Path.Combine(target, "switch", "nx2-exfat-installer"),
                        "nx2-exfat-installer.nro.bak-*").Any(),
                    "old installer backed up");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("配置記録セッション（重複除去と exFAT 配置済みフラグ）", () =>
        {
            PlacementSession.MarkPlaced(
                ["switch/tool.nro", "switch/tool.nro", "switch/nx2-exfat-installer/nx2-exfat-installer.nro"],
                exFatInstallerPlaced: true);
            Equal(2, PlacementSession.PlacedFiles.Count, "deduped");
            True(PlacementSession.ExFatInstallerPlaced, "installer placed");
            PlacementSession.ClearPlaced();
            Equal(0, PlacementSession.PlacedFiles.Count, "cleared");
            False(PlacementSession.ExFatInstallerPlaced, "flag cleared");
        });

        Test("exFAT インストーラー入手元（手動選択のみ・自動ダウンロードなし）", () =>
        {
            Equal(
                "SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro",
                ExFatInstallerSource.ZipEntryPath, "aio folder path");
            Equal("https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/",
                ExFatInstallerSource.ThreadUrl, "aio thread url");
            True(ExFatInstallerSource.SdLayout.Contains("prod.keys"), "layout prod.keys");
            True(ExFatInstallerSource.SdLayout.Contains("nx1_fw/"), "layout nx1_fw");
            True(ExFatInstallerSource.SdLayout.Contains("firmwares/NX2_23_0_1/"), "layout firmwares");
            // 案内文は「ダウンロード済み AIO フォルダ内のファイルをファイルとして選ぶ」こと。
            True(Strings.Ja["sd.exfat.manualNote"].Contains("自動ダウンロードしません"), "ja manual only");
            True(Strings.Ja["sd.exfat.manualNote"].Contains("ファイルとして選んで"), "ja pick as file");
            True(Strings.En["sd.exfat.manualNote"].Contains("not auto-downloaded"), "en manual only");
            True(Strings.En["sd.exfat.manualNote"].Contains("already-downloaded"), "en already downloaded");
            True(Strings.Ja["sd.exfat.missing.continue"].Contains("kaiHEN の配置自体はこのまま続行"),
                "ja missing continue kaihen");
            True(Strings.En["sd.exfat.missing.continue"].Contains("Placing kaiHEN itself can continue"),
                "en missing continue kaihen");
        });

        Test("文言: 経路・Failed 再試行・遅延・用語", () =>
        {
            True(Strings.Ja["route.sd"].Contains("SD カード経由"), "ja route sd");
            True(Strings.Ja["route.ftp.desc"].Contains("N-Hole"), "ja route ftp nhole");
            True(Strings.Ja["s6.esp.sd"].Contains("USB を抜いて"), "ja esp unplug");
            True(Strings.Ja["s6.esp.ftp"].Contains("電源を入れたまま"), "ja esp keep powered");
            True(Strings.Ja["s6.race.body"].Contains("STATE IS SAFE TO RESTART"), "ja race screen");
            True(Strings.Ja["s6.race.body"].Contains("本体を再起動"), "ja race reboot");
            True(Strings.Ja["s6.slow.body"].Contains("凄く遅く"), "ja slow");
            True(Strings.Ja["apps.list.autoNote"].Contains("IP アドレスは不要"), "ja auto refresh no ip");
            True(Strings.Ja["exfat.source.note"].Contains("SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro"),
                "ja exfat source path");
            Equal("ソフトを入れる", Strings.Ja["apps.title"], "ja apps title");
            // 「自作ソフト」はソフト自体を指す文だけに残す。
            True(Strings.Ja.Values.Count(v => v.Contains("自作ソフト")) == 1, "ja homebrew term only for software itself");
            True(Strings.En["s6.race.body"].Contains("STATE IS SAFE TO RESTART"), "en race screen");
            True(Strings.En["apps.list.autoNote"].Contains("no Switch IP"), "en auto refresh no ip");
            // 1.9.1: ESP32-S3 必須の明示と AIO リンク文言・取得失敗案内
            True(Strings.Ja["app.subtitle"].Contains("ESP32-S3"), "ja subtitle esp32");
            True(Strings.En["app.subtitle"].Contains("ESP32-S3 required"), "en subtitle esp32");
            True(Strings.Ja["s1.note1"].Contains("PC だけで完結するツールではありません"), "ja s1 not pc only");
            True(Strings.Ja["s1.note1"].Contains("16MB flash"), "ja s1 16mb");
            True(Strings.En["s1.note1"].Contains("not a PC-only tool"), "en s1 not pc only");
            True(Strings.Ja["sd.exfat.manualNote"].Contains(Strings.Ja["exfat.source.linkText"]), "ja sd link text in note");
            True(Strings.Ja["exfat.source.note"].Contains(Strings.Ja["exfat.source.linkText"]), "ja s8 link text in note");
            True(Strings.En["sd.exfat.manualNote"].Contains(Strings.En["exfat.source.linkText"]), "en sd link text in note");
            True(Strings.En["exfat.source.note"].Contains(Strings.En["exfat.source.linkText"]), "en s8 link text in note");
            Equal("https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/",
                ExFatInstallerSource.ThreadUrl, "aio thread url");
            True(Strings.Ja["sd.exfat.selected"].StartsWith("✓"), "ja exfat selected check");
            True(Strings.En["sd.exfat.selected"].StartsWith("✓"), "en exfat selected check");
        });

        Section("exFAT ファイル/フォルダ（S5 配置）");

        Test("ファイル/フォルダのチェックと計画（不足明示・.nca 数・配置先）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var keys = Path.Combine(dir, "prod.keys");
                File.WriteAllText(keys, "synthetic-keys");
                var nx1 = Path.Combine(dir, "nx1dump");
                Directory.CreateDirectory(Path.Combine(nx1, "sub"));
                File.WriteAllText(Path.Combine(nx1, "a.nca"), "aaaa");
                File.WriteAllText(Path.Combine(nx1, "sub", "b.txt"), "bb");
                var nx2 = Path.Combine(dir, "sw2_2301");
                Directory.CreateDirectory(nx2);
                File.WriteAllText(Path.Combine(nx2, "x.cnmt.nca"), "xxxxxx");
                File.WriteAllText(Path.Combine(nx2, "y.nca"), "yy");

                var keysCheck = ExFatCompanions.Check(ExFatCompanionKind.ProdKeys, keys);
                True(keysCheck.Ok, "prod.keys ok");
                Equal(1, keysCheck.FileCount, "prod.keys count");
                var nx2Check = ExFatCompanions.Check(ExFatCompanionKind.Nx2Firmware, nx2);
                True(nx2Check.Ok, "nx2 ok");
                Equal(2, nx2Check.NcaCount, "nx2 nca count");
                False(ExFatCompanions.Check(ExFatCompanionKind.Nx1Firmware, null).Ok, "unselected ng");
                False(ExFatCompanions.Check(
                    ExFatCompanionKind.Nx1Firmware, Path.Combine(dir, "missing")).Ok, "missing ng");

                var full = ExFatCompanions.TryPlan(
                    new Dictionary<ExFatCompanionKind, string?>
                    {
                        [ExFatCompanionKind.ProdKeys] = keys,
                        [ExFatCompanionKind.Nx1Firmware] = nx1,
                        [ExFatCompanionKind.Nx2Firmware] = nx2,
                    },
                    out var fullError);
                NotNull(full, "full plan: " + fullError.Key);
                True(full!.Complete, "full complete");
                Equal(3, full.IncludedKinds.Count, "full included");
                True(full.Files.Any(f =>
                    f.RelativePath == "switch/nx2-exfat-installer/prod.keys"), "prod.keys dest");
                True(full.Files.Any(f =>
                    f.RelativePath == "switch/nx2-exfat-installer/nx1_fw/sub/b.txt"), "nx1 dest");
                True(full.Files.Any(f =>
                    f.RelativePath == "switch/nx2-exfat-installer/firmwares/NX2_23_0_1/x.cnmt.nca"),
                    "nx2 dest");
                True(full.TotalBytes > 0, "full bytes");

                // インストーラーだけ（ファイル/フォルダ未選択）も計画でき、不足が残る。
                var none = ExFatCompanions.TryPlan(
                    new Dictionary<ExFatCompanionKind, string?>(), out var noneError);
                NotNull(none, "none plan: " + noneError.Key);
                False(none!.Complete, "none incomplete");
                Equal(3, none.MissingKinds.Count, "none missing all");
                Equal(0, none.Files.Count, "none no files");

                // 選択されているのに読めない種別は止める（黙って欠けない）。
                Null(ExFatCompanions.TryPlan(
                    new Dictionary<ExFatCompanionKind, string?>
                    {
                        [ExFatCompanionKind.Nx1Firmware] = Path.Combine(dir, "missing"),
                    },
                    out var invalidError), "invalid stops");
                Equal("sd.companion.invalid", invalidError.Key, "invalid key");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("ファイル/フォルダのパスと配置記録を設定に保存・復元できる", () =>
        {
            var path = TempPath();
            try
            {
                var store = new SettingsStore(path);
                Null(store.LoadNx1FirmwarePath(), "nx1 unset");
                Null(store.LoadNx2FirmwarePath(), "nx2 unset");
                True(store.TrySaveNx1FirmwarePath(@"D:\dump\2350", out _), "save nx1");
                True(store.TrySaveNx2FirmwarePath(@"D:\dump\sw2_2301", out _), "save nx2");
                True(store.TrySaveProdKeysPath(@"D:\dump\prod.keys", out _), "save keys path");
                var reloaded = new SettingsStore(path);
                Equal(@"D:\dump\2350", reloaded.LoadNx1FirmwarePath(), "nx1 restored");
                Equal(@"D:\dump\sw2_2301", reloaded.LoadNx2FirmwarePath(), "nx2 restored");
                Equal(@"D:\dump\prod.keys", reloaded.LoadProdKeysPath(), "keys path restored");

                True(store.TrySavePlacementRecord(
                    true,
                    [ExFatCompanionKind.ProdKeys, ExFatCompanionKind.Nx2Firmware],
                    ["switch/nx2-exfat-installer/nx2-exfat-installer.nro"],
                    out _), "save record");
                var record = new SettingsStore(path).LoadPlacementRecord();
                True(record.InstallerPlaced, "record installer");
                Equal(2, record.Companions.Count, "record companions");
                Equal(1, record.Files.Count, "record files");
                // パス記憶と共存する。
                Equal(@"D:\dump\2350", new SettingsStore(path).LoadNx1FirmwarePath(), "nx1 kept");

                True(store.TrySavePlacementRecord(false, [], [], out _), "clear record");
                var cleared = new SettingsStore(path).LoadPlacementRecord();
                False(cleared.InstallerPlaced, "record cleared");
                Equal(0, cleared.Companions.Count, "companions cleared");
                Equal(0, SettingsStore.ParseCompanions("bogus,").Count, "bogus companions ignored");
            }
            finally
            {
                Cleanup(path);
            }
        });

        Test("自動ダウンロード失敗→手動選択→配置で記録が残る（ファイル/フォルダ込み・既存退避）", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(Path.Combine(
                target, "switch", "nx2-exfat-installer", "nx1_fw"));
            File.WriteAllText(Path.Combine(
                target, "switch", "nx2-exfat-installer", "prod.keys"), "old-keys");
            File.WriteAllText(Path.Combine(
                target, "switch", "nx2-exfat-installer", "nx1_fw", "old.nca"), "old");
            var zip = Path.Combine(dir, "kaihen.zip");
            WriteKaihenZip(zip, includeBootstrapInSdcard: true);
            var settingsPath = Path.Combine(dir, SettingsStore.FileName);
            try
            {
                // 1) 自動ダウンロード失敗で配置を続行した状態: インストーラー未配置。
                PlacementSession.ClearPlaced();
                PlacementSession.MarkPlaced([], exFatInstallerPlaced: false);
                False(PlacementSession.ExFatInstallerPlaced, "not placed after fetch failure");

                // 2) 手動選択（選択しただけでは記録は付かない）。
                var installer = Path.Combine(dir, "nx2-exfat-installer.nro");
                File.WriteAllText(installer, "manual-installer");
                False(PlacementSession.ExFatInstallerPlaced, "selection alone does not place");

                var keys = Path.Combine(dir, "prod.keys");
                File.WriteAllText(keys, "synthetic-keys");
                var nx1 = Path.Combine(dir, "nx1dump");
                Directory.CreateDirectory(nx1);
                File.WriteAllText(Path.Combine(nx1, "a.nca"), "aaaa");
                var nx2 = Path.Combine(dir, "sw2_2301");
                Directory.CreateDirectory(nx2);
                File.WriteAllText(Path.Combine(nx2, "x.nca"), "xxxx");

                var extras = SdExtraPlan.TryPlan([(installer, true)], out var extraError);
                NotNull(extras, "extras: " + extraError.Key);
                var companions = ExFatCompanions.TryPlan(
                    new Dictionary<ExFatCompanionKind, string?>
                    {
                        [ExFatCompanionKind.ProdKeys] = keys,
                        [ExFatCompanionKind.Nx1Firmware] = nx1,
                        [ExFatCompanionKind.Nx2Firmware] = nx2,
                    },
                    out var companionError);
                NotNull(companions, "companions: " + companionError.Key);

                var plan = KaihenPackage.TryPlan(zip, target, out var error);
                NotNull(plan, "plan: " + error.Key);
                var progress = new List<int>();
                var result = SdCardInstaller.Install(
                    zip, plan!, target, null, extras!, companions,
                    new DateTime(2026, 12, 10, 1, 0, 0),
                    progress.Add, null, CancellationToken.None);
                True(result.Ok, "install ok: " + result.Message.Key);
                True(progress.Count > 0 && progress[^1] == 100, "progress reaches 100");
                Equal(
                    "manual-installer",
                    File.ReadAllText(Path.Combine(
                        target, "switch", "nx2-exfat-installer", "nx2-exfat-installer.nro")),
                    "installer placed");
                Equal(
                    "synthetic-keys",
                    File.ReadAllText(Path.Combine(
                        target, "switch", "nx2-exfat-installer", "prod.keys")),
                    "prod.keys placed");
                True(File.Exists(Path.Combine(
                    target, "switch", "nx2-exfat-installer", "nx1_fw", "a.nca")), "nx1 placed");
                True(File.Exists(Path.Combine(
                    target, "switch", "nx2-exfat-installer", "firmwares", "NX2_23_0_1", "x.nca")),
                    "nx2 placed");
                True(Directory.EnumerateFiles(
                    Path.Combine(target, "switch", "nx2-exfat-installer"),
                    "prod.keys.bak-*").Any(), "old prod.keys moved aside");
                True(Directory.EnumerateDirectories(
                    Path.Combine(target, "switch", "nx2-exfat-installer"),
                    "nx1_fw.bak-*").Any(), "old nx1_fw moved aside");

                // 3) 配置成功時のみ記録し、設定へ永続化して復元できる。
                PlacementSession.MarkPlaced(
                    extras!.Select(f => f.RelativePath),
                    extras.Any(f => f.IsExFatInstaller),
                    companions!.IncludedKinds);
                True(PlacementSession.ExFatInstallerPlaced, "recorded after success");
                True(PlacementSession.CompanionsComplete, "companions complete");
                var store = new SettingsStore(settingsPath);
                True(store.TrySavePlacementRecord(
                    PlacementSession.ExFatInstallerPlaced,
                    PlacementSession.PlacedCompanions,
                    PlacementSession.PlacedFiles,
                    out _), "record saved");
                var record = new SettingsStore(settingsPath).LoadPlacementRecord();
                True(record.InstallerPlaced, "record restored installer");
                Equal(3, record.Companions.Count, "record restored companions");

                // 4) 選択変更で記録を取り消す（選択済み・未配置に戻る）。
                PlacementSession.InvalidatePlaced();
                False(PlacementSession.ExFatInstallerPlaced, "invalidated on selection change");
                Equal(0, PlacementSession.PlacedCompanions.Count, "companions invalidated");
            }
            finally
            {
                PlacementSession.ClearPlaced();
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("文言: ファイル/フォルダ配置・未配置プロンプト・経路別送信文言（ja/en）", () =>
        {
            True(Strings.Ja["sd.companion.note"].Contains("この画面で選んで一緒に配置"), "ja companion at s5");
            True(Strings.Ja["sd.companion.prodkeys.warn"].Contains("平文"), "ja prod.keys plaintext");
            True(Strings.Ja["sd.companion.prodkeys.warn"].Contains("削除してください"), "ja prod.keys delete");
            True(Strings.Ja["sd.exfat.selectedNotPlaced"].Contains("配置を再実行"), "ja selected not placed");
            True(Strings.Ja["sd.exfat.selectedNotPlaced"].Contains("選択しただけでは配置されません"),
                "ja selection alone");
            True(Strings.Ja["exfat.route.sd.notPlaced"].Contains("「参照…」でダウンロード済み AIO フォルダ内の nx2-exfat-installer.nro を選ぶ"),
                "ja s8 manual pick step");
            True(Strings.Ja["exfat.route.sd.notPlaced"].Contains("カード上の状態表示"), "ja s9 card check step");
            True(Strings.Ja["exfat.route.sd.companionMissing"].Contains("6 exFATファイル"), "ja s9 companion back to exfat files");
            // SD 経由の文言に FTP 前提の「送信」を残さない。
            foreach (var key in new[]
                     {
                         "exfat.warn.sd", "exfat.steps.heading.sd", "exfat.step1.body.sd",
                         "exfat.hint.wait.sd", "exfat.route.sd.body",
                     })
            {
                False(Strings.Ja[key].Contains("送信が終わったら"), $"ja {key} no ftp wording");
                False(Strings.Ja[key].Contains("送信完了"), $"ja {key} no sent wording");
                True(Strings.En.ContainsKey(key), $"en {key}");
            }

            Equal("配置後の本体側手順", Strings.Ja["exfat.steps.heading.sd"], "ja heading sd");
            Equal("送信後の本体側手順", Strings.Ja["exfat.steps.heading.ftp"], "ja heading ftp");
            True(Strings.Ja["exfat.step1.body.ftp"].Contains("送信が終わったら"), "ja step1 ftp");
            True(Strings.Ja["exfat.warn.sd"].Contains("配置完了"), "ja warn sd placed");
            True(Strings.Ja["exfat.warn.ftp"].Contains("送信完了"), "ja warn ftp sent");
            True(Strings.En["exfat.steps.heading.sd"].Contains("after placing"), "en heading sd");
            True(Strings.En["exfat.steps.heading.ftp"].Contains("after sending"), "en heading ftp");
            False(Strings.En["exfat.step1.body.sd"].Contains("After sending"), "en step1 sd");
            True(Strings.En["sd.companion.prodkeys.warn"].Contains("plaintext"), "en prod.keys plaintext");
            True(Strings.En["sd.exfat.selectedNotPlaced"].Contains("not placed"), "en selected not placed");
        });


        Section("6 exFATファイル（専用ページの配置・実地確認）");

        Test("カード実地確認: フォルダが無い・二重フォルダは「無い」と判定する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(target);
            try
            {
                // 何も無いカード（Narciso さんの状態: フォルダ自体が無い）。
                var empty = ExFatFilesInstaller.CheckCard(target);
                False(empty.InstallerPresent, "empty installer");
                Equal(3, empty.MissingCompanions.Count, "empty missing all");
                False(empty.Complete, "empty not complete");

                // NX2_23_0_1 が二重フォルダ（直下に .cnmt/.nca が無い）。
                var nested = Path.Combine(
                    target, "switch", "nx2-exfat-installer", "firmwares", "NX2_23_0_1", "NX2_23_0_1");
                Directory.CreateDirectory(nested);
                File.WriteAllText(Path.Combine(nested, "x.cnmt"), "c");
                File.WriteAllText(Path.Combine(nested, "x.nca"), "n");
                var nestedStatus = ExFatFilesInstaller.CheckCard(target);
                True(nestedStatus.MissingCompanions.Contains(ExFatCompanionKind.Nx2Firmware),
                    "nested nx2 folder counts as missing");

                // 正しいレイアウトなら揃っていると判定する。
                var baseDir = Path.Combine(target, "switch", "nx2-exfat-installer");
                File.WriteAllText(Path.Combine(baseDir, "nx2-exfat-installer.nro"), "installer");
                File.WriteAllText(Path.Combine(baseDir, "prod.keys"), "keys");
                Directory.CreateDirectory(Path.Combine(baseDir, "nx1_fw"));
                File.WriteAllText(Path.Combine(baseDir, "nx1_fw", "a.nca"), "a");
                var nx2Dir = Path.Combine(baseDir, "firmwares", "NX2_23_0_1");
                File.WriteAllText(Path.Combine(nx2Dir, "y.cnmt"), "c");
                File.WriteAllText(Path.Combine(nx2Dir, "y.nca"), "n");
                var full = ExFatFilesInstaller.CheckCard(target);
                True(full.InstallerPresent, "full installer");
                Equal(0, full.MissingCompanions.Count, "full missing none");
                True(full.Complete, "full complete");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("exFAT 専用配置: 配置後にカードを読み直して検証し、既存は退避する", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
            var target = Path.Combine(dir, "sd");
            Directory.CreateDirectory(Path.Combine(target, "switch", "nx2-exfat-installer"));
            File.WriteAllText(Path.Combine(
                target, "switch", "nx2-exfat-installer", "nx2-exfat-installer.nro"), "old");
            try
            {
                var installer = Path.Combine(dir, "nx2-exfat-installer.nro");
                File.WriteAllText(installer, "new-installer");
                var keys = Path.Combine(dir, "prod.keys");
                File.WriteAllText(keys, "synthetic-keys");
                var nx1 = Path.Combine(dir, "nx1dump");
                Directory.CreateDirectory(nx1);
                File.WriteAllText(Path.Combine(nx1, "a.nca"), "aaaa");
                var nx2 = Path.Combine(dir, "sw2_2301");
                Directory.CreateDirectory(nx2);
                File.WriteAllText(Path.Combine(nx2, "x.cnmt"), "cccc");
                File.WriteAllText(Path.Combine(nx2, "x.nca"), "xxxx");

                var companions = ExFatCompanions.TryPlan(
                    new Dictionary<ExFatCompanionKind, string?>
                    {
                        [ExFatCompanionKind.ProdKeys] = keys,
                        [ExFatCompanionKind.Nx1Firmware] = nx1,
                        [ExFatCompanionKind.Nx2Firmware] = nx2,
                    },
                    out var companionError);
                NotNull(companions, "companions: " + companionError.Key);

                var progress = new List<int>();
                var result = ExFatFilesInstaller.Install(
                    target, installer, companions!,
                    new DateTime(2026, 12, 11, 8, 0, 0),
                    progress.Add, null, CancellationToken.None);
                True(result.Ok, "exfat files install ok: " + result.Message.Key);
                True(result.StatusAfter.Complete, "verified complete on card");
                True(progress.Count > 0 && progress[^1] == 100, "progress 100");
                Equal(
                    "new-installer",
                    File.ReadAllText(Path.Combine(
                        target, "switch", "nx2-exfat-installer", "nx2-exfat-installer.nro")),
                    "installer replaced");
                True(Directory.EnumerateFiles(
                    Path.Combine(target, "switch", "nx2-exfat-installer"),
                    "nx2-exfat-installer.nro.bak-*").Any(), "old installer moved aside");
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        });

        Test("配置記録: SD 配置と exFAT 配置は互いに消し合わない", () =>
        {
            try
            {
                PlacementSession.ClearPlaced();
                PlacementSession.MarkSdFilesPlaced(["switch/tool.nro"]);
                PlacementSession.MarkExFatPlaced(
                    true, [ExFatCompanionKind.ProdKeys]);
                Equal(1, PlacementSession.PlacedFiles.Count, "sd files kept");
                True(PlacementSession.ExFatInstallerPlaced, "exfat kept");

                // 「5 SD card」の選択変更は exFAT 記録を消さない。
                PlacementSession.InvalidateSdFilesPlaced();
                Equal(0, PlacementSession.PlacedFiles.Count, "sd files cleared");
                True(PlacementSession.ExFatInstallerPlaced, "exfat survives sd invalidate");
                Equal(1, PlacementSession.PlacedCompanions.Count, "companions survive");

                // 「6 exFATファイル」の選択変更は SD 記録を消さない。
                PlacementSession.MarkSdFilesPlaced(["switch/tool.nro"]);
                PlacementSession.InvalidateExFatPlaced();
                False(PlacementSession.ExFatInstallerPlaced, "exfat cleared");
                Equal(1, PlacementSession.PlacedFiles.Count, "sd survives exfat invalidate");
            }
            finally
            {
                PlacementSession.ClearPlaced();
            }
        });

        Test("ページ構成: exFATファイルは SD準備と導入の間、Expressは exFATと完了の間（全11ページ）", () =>
        {
            var root = FindRepoRoot();
            NotNull(root, "repo root");
            var mainForm = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "MainForm.cs"));
            var order = new[]
            {
                "DisclaimerPage", "PreparationPage", "FirmwarePage", "ConsoleSettingsPage",
                "SdPreparationPage", "ExFatFilesPage", "AutoloaderPage", "AppsPage",
                "ExFatPage", "ExpressPage", "FinishPage",
            };
            var lastIndex = -1;
            foreach (var page in order)
            {
                var index = mainForm.IndexOf($"new {page}(", StringComparison.Ordinal);
                True(index > lastIndex, $"page order: {page}");
                lastIndex = index;
            }

            // 「5 SD card」ページに exFAT 選択 UI が残っていない。
            var sdPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "SdPreparationPage.cs"));
            False(sdPage.Contains("ExFatCompanionPicker", StringComparison.Ordinal),
                "sd page has no companion picker");
            False(sdPage.Contains("sd.exfat.check", StringComparison.Ordinal),
                "sd page has no exfat checkbox");
            True(Strings.Ja.ContainsKey("chip.exfatFiles"), "ja chip exfat files");
            True(Strings.En.ContainsKey("exfatfiles.title"), "en exfat files title");

            // 「6 exFATファイル」は上部の二択ラジオで制御する:
            // 「exFATを有効化する」＝選択可・配置完了まで進めない、
            // 「有効化しない／本体はexFAT有効化済み」＝グレーアウト・そのまま進める。
            // 下部の旧スキップ／有効化済み確認チェックは無い。
            var filesPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "ExFatFilesPage.cs"));
            True(filesPage.Contains("exfatfiles.enable", StringComparison.Ordinal),
                "activate radio at top");
            True(filesPage.Contains("exfatfiles.choice.skipOrAlready", StringComparison.Ordinal),
                "skip-or-already radio at top");
            // 上下の順: 上＝有効化しない／有効化済み、下＝有効化する
            // （既定選択は有効化するのまま）。
            True(filesPage.IndexOf("exfatfiles.choice.skipOrAlready", StringComparison.Ordinal)
                    < filesPage.IndexOf("exfatfiles.enable", StringComparison.Ordinal),
                "skip-or-already radio above activate radio");
            True(filesPage.Contains("RadioButton", StringComparison.Ordinal),
                "top choice is radio buttons");
            False(filesPage.Contains("exfatfiles.skip\"", StringComparison.Ordinal),
                "no bottom skip checkbox");
            False(filesPage.Contains("sd.drive.exfatCheck", StringComparison.Ordinal),
                "no lower already-enabled checkbox on exfat files page");
            True(filesPage.Contains("CanAdvanceExFatFilesPage(_choice", StringComparison.Ordinal),
                "skip-or-already advances, activate waits for on-card verification");
            // 判定そのもの（真理値表）: 有効化しない／有効化済みは常に進める、
            // 有効化するはカード実地確認が揃ったときだけ、未決定は進めない。
            True(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.SkipOrAlreadyActivated, cardComplete: false),
                "skip-or-already advances without placement");
            True(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.SkipOrAlreadyActivated, cardComplete: true),
                "skip-or-already advances with card complete");
            False(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.Activate, cardComplete: false),
                "activate waits until card complete");
            True(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.Activate, cardComplete: true),
                "activate advances when card complete");
            False(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.Undecided, cardComplete: false),
                "undecided waits");
            False(PlacementRoutes.CanAdvanceExFatFilesPage(
                    ExFatChoice.Undecided, cardComplete: true),
                "undecided waits even if card complete");
            True(Strings.Ja.ContainsKey("exfatfiles.enable"), "ja enable key");
            True(Strings.Ja.ContainsKey("exfatfiles.choice.skipOrAlready"), "ja skip-or-already key");
            False(Strings.Ja.ContainsKey("exfatfiles.skip"), "ja skip key removed");

            // 「10 Express」: フォーマットボタンは無く、任意ステップ。
            var expressPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "ExpressPage.cs"));
            False(expressPage.Contains("SdFormatter", StringComparison.Ordinal),
                "express page never formats");
            False(expressPage.Contains("sd.format.button", StringComparison.Ordinal),
                "express page has no format button");
            True(expressPage.Contains("ExpressPlacement.CanAdvance(_busy)", StringComparison.Ordinal),
                "express page is optional (skip allowed)");
            // セッション未記録でも配置 UI を隠さない: 確認チェック＋ボタン常時表示、
            // このページは kaiHEN＋ソフトだけ（exFAT ファイルは扱わない）。
            False(expressPage.Contains("express.disabled", StringComparison.Ordinal),
                "express page never hides placement UI");
            True(expressPage.Contains("express.exfatCheck", StringComparison.Ordinal),
                "express page has already-enabled confirmation");
            False(expressPage.Contains("_companions.Build(stack", StringComparison.Ordinal),
                "express page has no companion picker");
            // 1 ページ目のコース選択: 自己責任チェックの下に
            // 通常セットアップ / Express再配置のみのラジオを置き、
            // 自己責任が入るまで押せず、動的ルート計画（WizardFlowPlanner）で
            // 必要なステップだけを表示する。
            var disclaimerPage = File.ReadAllText(Path.Combine(
                root!, "src", "CivSetupWizard", "UI", "Pages", "DisclaimerPage.cs"));
            True(disclaimerPage.IndexOf("s1.agree", StringComparison.Ordinal)
                    < disclaimerPage.IndexOf("s1.expressOnly", StringComparison.Ordinal),
                "express course option below agree checkbox");
            True(disclaimerPage.Contains("_expressOnlyRadio.Enabled = _accepted", StringComparison.Ordinal),
                "course option disabled until agree checked");
            True(disclaimerPage.Contains("WizardFlowPlanner.Plan", StringComparison.Ordinal),
                "disclaimer previews dynamic step count");
            Equal("導入済みでExpressカードにkaiHEN再配置のみ行う",
                Strings.Ja["s1.expressOnly"], "ja express shortcut label");
            True(mainForm.Contains("PlacementSession.SetExFatChoice(ExFatChoice.SkipOrAlreadyActivated)", StringComparison.Ordinal),
                "shortcut records already-activated");
            True(mainForm.Contains("WizardFlowPlanner.Plan", StringComparison.Ordinal),
                "main form uses dynamic step planner");
            True(Strings.Ja.ContainsKey("chip.express"), "ja chip express");
            True(Strings.En.ContainsKey("express.title"), "en express title");
        });

        Test("動的ステップ遷移（WizardFlowPlanner）: コースごとに空画面を省いた最短ステップになる", () =>
        {
            // Express再配置のみ: 3 ステップ
            var expressOnly = WizardFlowPlanner.Plan(
                new WizardCourseConfig(WizardMode.ExpressOnly, false, true, PlacementRoute.SdCard));
            Equal(3, expressOnly.Count, "express only count");
            Equal(WizardStepId.Disclaimer, expressOnly[0], "express only 0");
            Equal(WizardStepId.Express, expressOnly[1], "express only 1");
            Equal(WizardStepId.Finish, expressOnly[2], "express only 2");

            // SD経由・exFATなし・ESP32書込済み: 6 ステップ（空画面なし）
            var sdMinimal = WizardFlowPlanner.Plan(
                new WizardCourseConfig(WizardMode.FullSetup, SkipEsp32Flash: true, IncludeExFat: false, PlacementRoute.SdCard));
            Equal(6, sdMinimal.Count, "sd minimal count");
            False(sdMinimal.Contains(WizardStepId.Firmware), "skip flash");
            False(sdMinimal.Contains(WizardStepId.ExFatFiles), "no exfat files");
            False(sdMinimal.Contains(WizardStepId.Apps), "no empty ftp apps page on sd route");
            False(sdMinimal.Contains(WizardStepId.ExFat), "no exfat page");
            False(sdMinimal.Contains(WizardStepId.Express), "no express page");

            // SD経由・exFATあり・初回: 10 ステップ（Apps 空画面なし）
            var sdFull = WizardFlowPlanner.Plan(
                new WizardCourseConfig(WizardMode.FullSetup, SkipEsp32Flash: false, IncludeExFat: true, PlacementRoute.SdCard));
            Equal(10, sdFull.Count, "sd full count");
            True(sdFull.Contains(WizardStepId.Firmware), "includes firmware");
            True(sdFull.Contains(WizardStepId.ExFatFiles), "includes exfat files");
            False(sdFull.Contains(WizardStepId.Apps), "excludes apps on sd route");
            True(sdFull.Contains(WizardStepId.ExFat), "includes exfat");
            True(sdFull.Contains(WizardStepId.Express), "includes express");

            // FTP経由・exFATあり・初回: 10 ステップ（ExFatFiles 空画面なし・Apps あり）
            var ftpFull = WizardFlowPlanner.Plan(
                new WizardCourseConfig(WizardMode.FullSetup, SkipEsp32Flash: false, IncludeExFat: true, PlacementRoute.Ftp));
            Equal(10, ftpFull.Count, "ftp full count");
            False(ftpFull.Contains(WizardStepId.ExFatFiles), "excludes exfat files on ftp route");
            True(ftpFull.Contains(WizardStepId.Apps), "includes apps on ftp route");
            True(ftpFull.Contains(WizardStepId.ExFat), "includes exfat on ftp route");

            // FTP経由・exFATなし・初回: 8 ステップ
            var ftpNoExFat = WizardFlowPlanner.Plan(
                new WizardCourseConfig(WizardMode.FullSetup, SkipEsp32Flash: false, IncludeExFat: false, PlacementRoute.Ftp));
            Equal(8, ftpNoExFat.Count, "ftp no exfat count");
            True(ftpNoExFat.Contains(WizardStepId.Apps), "includes apps");
            False(ftpNoExFat.Contains(WizardStepId.ExFatFiles), "no exfat files");
            False(ftpNoExFat.Contains(WizardStepId.ExFat), "no exfat");
            False(ftpNoExFat.Contains(WizardStepId.Express), "no express");
        });

        Test("Express再配置: exFATは可、FAT32は確認必須、他形式/固定はブロック、任意で進める", () =>
        {
            DriveCandidate Make(string type, string fs, bool ready = true) =>
                new("E:\\", "SD", type, fs, 256L << 30, 200L << 30, ready);

            Equal(ExpressDriveVerdict.OkExFat,
                ExpressPlacement.Evaluate(Make("Removable", "exFAT"), "C:\\"), "exfat ok");
            Equal(ExpressDriveVerdict.WarnFat32,
                ExpressPlacement.Evaluate(Make("Removable", "FAT32"), "C:\\"), "fat32 warn");
            Equal(ExpressDriveVerdict.BlockedOtherFs,
                ExpressPlacement.Evaluate(Make("Removable", "NTFS"), "C:\\"), "ntfs blocked");
            Equal(ExpressDriveVerdict.Blocked,
                ExpressPlacement.Evaluate(Make("Fixed", "exFAT"), "C:\\"), "fixed blocked");
            Equal(ExpressDriveVerdict.OkExFat,
                ExpressPlacement.Evaluate(Make("Fixed", "exFAT"), "C:\\", allowFixedDrive: true),
                "fixed allowed only when explicitly shown");
            Equal(ExpressDriveVerdict.Blocked,
                ExpressPlacement.Evaluate(
                    Make("Removable", "exFAT") with { RootPath = "C:\\" }, "C:\\"),
                "system blocked");
            Equal(ExpressDriveVerdict.NotReady,
                ExpressPlacement.Evaluate(Make("Removable", "exFAT", false), "C:\\"), "not ready");

            // 配置可否: 「6 exFATファイル」の二択どちらでも確認不要
            // （「有効化しない／有効化済み」は有効化済みとして記録される）。
            // 未決定（途中から開いた場合）だけ確認する。FAT32は確認チェック必須。
            False(ExpressPlacement.NeedsExFatConfirmation(ExFatChoice.Activate),
                "activate choice needs no confirmation");
            False(ExpressPlacement.NeedsExFatConfirmation(ExFatChoice.SkipOrAlreadyActivated),
                "skip-or-already choice needs no confirmation");
            True(ExpressPlacement.NeedsExFatConfirmation(ExFatChoice.Undecided),
                "undecided asks confirmation instead of hiding UI");
            True(ExpressPlacement.CanPlace(true, false, true, ExpressDriveVerdict.OkExFat, false),
                "recorded or confirmed exfat placeable");
            False(ExpressPlacement.CanPlace(false, false, true, ExpressDriveVerdict.OkExFat, false),
                "unconfirmed exfat blocks placement only");
            False(ExpressPlacement.CanPlace(true, false, true, ExpressDriveVerdict.WarnFat32, false),
                "fat32 needs confirmation");
            True(ExpressPlacement.CanPlace(true, false, true, ExpressDriveVerdict.WarnFat32, true),
                "fat32 confirmed placeable");
            False(ExpressPlacement.CanPlace(true, true, true, ExpressDriveVerdict.OkExFat, false),
                "busy blocks");
            False(ExpressPlacement.CanPlace(true, false, false, ExpressDriveVerdict.OkExFat, false),
                "no drive blocks");
            False(ExpressPlacement.CanPlace(true, false, true, ExpressDriveVerdict.BlockedOtherFs, true),
                "other fs never placeable");

            // 任意ステップ: 配置しなくても進める（配置中だけ止まる）。
            True(ExpressPlacement.CanAdvance(busy: false), "skip allowed");
            False(ExpressPlacement.CanAdvance(busy: true), "busy waits");

            True(ExpressPlacement.IsComplete(true, true), "complete");
            False(ExpressPlacement.IsComplete(false, true), "kaihen missing");
            False(ExpressPlacement.IsComplete(true, false), "app missing");

            // 引き継ぎセッション: 選択内容が保持され、リセットで戻る。
            try
            {
                PlacementSession.ResetExpressSources();
                Equal(ExFatChoice.Undecided, PlacementSession.ExFatChoice, "default undecided");
                PlacementSession.SetExFatChoice(ExFatChoice.SkipOrAlreadyActivated);
                Equal(ExFatChoice.SkipOrAlreadyActivated, PlacementSession.ExFatChoice,
                    "skip-or-already recorded");
                PlacementSession.SetExFatInstallerPath("C:\\nx2-exfat-installer.nro");
                PlacementSession.SetSdSelections(["app1", "app1", "app2"], "C:\\tool.nro", false);
                Equal(2, PlacementSession.SelectedAppIds.Count, "app ids deduped");
                Equal("C:\\tool.nro", PlacementSession.LocalNroPath, "local nro kept");
                False(PlacementSession.IncludeS2, "s2 off kept");
            }
            finally
            {
                PlacementSession.ResetExpressSources();
            }
        });

        return Summarize();
    }

    /// <summary>リポジトリ直下（src/CivSetupWizard がある階層）を探す。</summary>
    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var probe = Path.Combine(dir.FullName, "src", "CivSetupWizard", "CivSetupWizard.csproj");
            if (File.Exists(probe))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private static IEnumerable<string> RepoFiles(string root)
    {
        var sourceRoot = Path.Combine(root, "src");
        if (Directory.Exists(sourceRoot))
        {
            foreach (var file in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file);
                if (relative.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
                    relative.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                var extension = Path.GetExtension(file);
                if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase) ||
                    extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }
        }

        var readme = Path.Combine(root, "README.md");
        if (File.Exists(readme))
        {
            yield return readme;
        }
    }

    private static List<string> ScanFor(string root, IEnumerable<string> tokens)
    {
        var banned = tokens.ToArray();
        var hits = new List<string>();

        foreach (var file in RepoFiles(root))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                foreach (var token in banned)
                {
                    if (lines[i].Contains(token, StringComparison.OrdinalIgnoreCase))
                    {
                        hits.Add($"{Path.GetFileName(file)}:{i + 1}:{token}");
                    }
                }
            }
        }

        return hits;
    }

    private static FtpException FtpThrows(Action body)
    {
        try
        {
            body();
        }
        catch (FtpException ex)
        {
            return ex;
        }

        throw new InvalidOperationException("expected FtpException");
    }

    /// <summary>誰も待ち受けていないポート（接続拒否の検証用）。</summary>
    private static int FreeTcpPort()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>Progress&lt;T&gt; は SynchronizationContext に投げるので、テストでは同期実装を使う。</summary>
    private sealed class SyncProgress<T> : IProgress<T>
    {
        public List<T> Values { get; } = new();

        public void Report(T value) => Values.Add(value);
    }

    /// <summary>テスト用パッケージのイメージ（合成データ）。</summary>
    private static byte[] TestImage(string name)
    {
        var data = new byte[0x2000];
        if (name is "bootloader.bin" or "Civ-Autoloader-esp32.bin")
        {
            data[0] = 0xE9;
            data[3] = 0x4F;
            data[12] = 9;
        }

        for (var i = 16; i < data.Length; i++)
        {
            data[i] = (byte)(name.Length + i % 251);
        }

        return data;
    }


    /// <summary>テスト用 kaiHEN zip（合成データ。実物は使わない）。</summary>
    private static void WriteKaihenZip(string zipPath, bool includeBootstrapInSdcard, bool bootstrapInBin = false)
    {
        using var stream = File.Create(zipPath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var names = new List<string>
        {
            "sdcard/hbmenu.nro",
            "sdcard/kaihen/bin/hen/main",
            "sdcard/kaihen/bin/ro/main",
            "sdcard/kaihen/bin/game/main",
            "sdcard/kaihen/system.json",
        };
        names.Add(bootstrapInBin
            ? "sdcard/kaihen/bin/bootstrap.bin"
            : includeBootstrapInSdcard ? "sdcard/kaihen/bootstrap.bin" : "bootstrap.bin");
        foreach (var name in names)
        {
            var entry = archive.CreateEntry(name);
            using var entryStream = entry.Open();
            var data = Encoding.UTF8.GetBytes("synthetic:" + name);
            entryStream.Write(data, 0, data.Length);
        }
    }

    private static void WriteTestPackage(
        string zipPath,
        bool corruptSha = false,
        string? omit = null,
        string? extraEntry = null)
    {
        using var stream = File.Create(zipPath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var sums = new List<string>();
        foreach (var (_, name) in AutoloaderPackage.RequiredImages)
        {
            if (name == omit)
            {
                continue;
            }

            var data = TestImage(name);
            var entry = archive.CreateEntry(name);
            using (var entryStream = entry.Open())
            {
                entryStream.Write(data, 0, data.Length);
            }

            var sha = corruptSha && name == "bootloader.bin"
                ? new string('0', 64)
                : FirmwareImageChecks.Sha256Hex(data);
            sums.Add($"{sha}  {name}");
        }

        if (extraEntry is not null)
        {
            var entry = archive.CreateEntry(extraEntry);
            using var entryStream = entry.Open();
            entryStream.WriteByte(0xE9);
        }

        var sumsEntry = archive.CreateEntry("SHA256SUMS");
        using var sumsStream = sumsEntry.Open();
        var sumsBytes = Encoding.UTF8.GetBytes(string.Join("\n", sums));
        sumsStream.Write(sumsBytes, 0, sumsBytes.Length);
    }

    private static string TempPath()
    {
        var dir = Path.Combine(Path.GetTempPath(), "civsetup-tests", Guid.NewGuid().ToString("N"));
        return Path.Combine(dir, SettingsStore.FileName);
    }

    private static void Cleanup(string filePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (dir is not null && Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch (Exception)
        {
            // テストの後始末失敗は無視する
        }
    }

    private static void Section(string name)
    {
        Console.WriteLine();
        Console.WriteLine($"## {name}");
    }

    private static void Test(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine($"  PASS  {name}");
        }
        catch (Exception ex)
        {
            _failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"  FAIL  {name}");
            Console.WriteLine($"        {ex.Message}");
        }
    }

    private static int Summarize()
    {
        Console.WriteLine();
        Console.WriteLine(new string('-', 60));
        Console.WriteLine($"PASS {_passed} / FAIL {_failures.Count} (total {_passed + _failures.Count})");

        foreach (var failure in _failures)
        {
            Console.WriteLine($"  FAILED: {failure}");
        }

        return _failures.Count == 0 ? 0 : 1;
    }

    private static void Equal<T>(T expected, T actual, string label)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{label}: expected <{expected}>, actual <{actual}>");
        }
    }

    private static void True(bool condition, string label)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{label}: expected true");
        }
    }

    private static void False(bool condition, string label)
    {
        if (condition)
        {
            throw new InvalidOperationException($"{label}: expected false");
        }
    }

    private static Esp32Exception CatchEsp32(Action body)
    {
        try
        {
            body();
        }
        catch (Esp32Exception ex)
        {
            return ex;
        }

        throw new InvalidOperationException("expected Esp32Exception");
    }

    private static string Sha256(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static void Null(object? value, string label)
    {
        if (value is not null)
        {
            throw new InvalidOperationException($"{label}: expected null, actual <{value}>");
        }
    }

    private static void NotNull(object? value, string label)
    {
        if (value is null)
        {
            throw new InvalidOperationException($"{label}: expected non-null");
        }
    }
}
