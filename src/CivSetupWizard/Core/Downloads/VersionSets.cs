namespace CivSetup.Core.Downloads;

/// <summary>
/// 選択できる「検証済みセット」1 件分。Civ-Autoloader と kaiHEN は
/// 組み合わせで初めて動くことが実機検証で分かっているため
/// （例: kaiHEN 20261219.1 は Autoloader 1.6.1-beta では起動せず、
/// 1.7.0-beta とのセットで初めて動いた）、単体バージョンではなく
/// セット単位でのみ選ばせる。
/// セットごとに、ダウンロードのピン（URL・サイズ・SHA-256）と
/// keys blob の書き込み先オフセットまで含めて定義する。
/// </summary>
public sealed record VersionSet(
    string Id,
    PinnedAsset Esp32Package,
    PinnedAsset AutoloaderS2,
    PinnedAsset Kaihen,
    long KeysOffset,
    bool Verified)
{
    /// <summary>画面表示用の組み合わせ名（例: "1.7.0-beta + kaiHEN 20261219.1"）。</summary>
    public string DisplayName => $"{Esp32Package.Version} + kaiHEN {Kaihen.Version}";
}

/// <summary>選択可能なバージョンセットの一覧。先頭が推奨（既定）。</summary>
public static class VersionSets
{
    /// <summary>
    /// 推奨セット: Civ-Autoloader v1.7.0-beta + kaiHEN 20261219.1。
    /// 2026-12-22 に実機検証済み（10 回中 6 回成功、成功時 13.80〜14 秒）。
    /// ピン実体は <see cref="PinnedAssets"/> の従来ピンと同一。
    /// </summary>
    public static readonly VersionSet Recommended = new(
        "recommended",
        PinnedAssets.Esp32Package,
        PinnedAssets.AutoloaderS2,
        PinnedAssets.Kaihen,
        0x390000,
        Verified: true);

    /// <summary>
    /// 最新 beta セット: Civ-Autoloader v1.7.6-beta（2026-12-29 公開）+ kaiHEN 20261219.1。
    /// 実機未検証。ピンは GitHub API の digest で確認済み。
    /// KeysOffset 0x390000 は 2026-12-29 に公式 zip（SHA-256 がピンと一致）内の
    /// flash_prebuilt.py（KEYS_OFFSET = "0x390000"）で実物確認済み。
    /// 同スクリプトのイメージ配置（0x0 / 0x8000 / 0x10000 / 0x110000 / 0x290000）も
    /// AutoloaderPackage の配置と一致。
    /// </summary>
    public static readonly VersionSet LatestBeta = new(
        "latest-beta",
        new PinnedAsset(
            "esp32-package-1.7.6-beta",
            "Civ-Autoloader-esp32-1.7.6-beta.zip",
            "1.7.6-beta",
            "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.6-beta/Civ-Autoloader-esp32-1.7.6-beta.zip",
            1_812_330,
            "b1a151a24189ce1c8c18c21131838e84a2836c4ba508c5f9bd38a8efba51c11c"),
        new PinnedAsset(
            "autoloader-s2-1.7.6-beta",
            "Civ-Autoloader-S2.nro",
            "1.7.6-beta",
            "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.6-beta/Civ-Autoloader-S2.nro",
            3_166_988,
            "654eac35235d77c0a19e56557e1398fd8c201a4dd7965c26c8d40ab5263ee1ec"),
        PinnedAssets.Kaihen,
        0x390000,
        Verified: false);

    /// <summary>
    /// 旧構成セット: Civ-Autoloader v1.6.1-beta + kaiHEN 20261208.1。
    /// v0.2.2 までの固定構成で、外部ユーザー（Narciso 等）の利用実績あり。
    /// keys blob は旧配置 0x510000、bootstrap は旧配置 kaihen/bootstrap.bin。
    /// </summary>
    public static readonly VersionSet Legacy = new(
        "legacy",
        new PinnedAsset(
            "esp32-package-1.6.1-beta",
            "Civ-Autoloader-esp32-1.6.1-beta.zip",
            "1.6.1-beta",
            "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.6.1-beta/Civ-Autoloader-esp32-1.6.1-beta.zip",
            1_756_372,
            "73a52c688be10c472d372c312f06ff3c22ce318547fa9cd15e4a4ef83cfb6d3b"),
        new PinnedAsset(
            "autoloader-s2-1.6.1-beta",
            "Civ-Autoloader-S2.nro",
            "1.6.1-beta",
            "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.6.1-beta/Civ-Autoloader-S2.nro",
            3_314_444,
            "98ac941e538e35dc15f3adcd59d6ab746d0ce4b82201555019e0674ed5b38bf8"),
        new PinnedAsset(
            "kaihen-20261208.1",
            "kaiHEN-20261208.1.zip",
            "20261208.1",
            "https://github.com/SeanHeuc/kaihen/releases/download/20261208.1/kaiHEN-20261208.1.zip",
            20_998_351,
            "7c06c290fd7afda07fcddee1cae7f8ee26493d44a4071608ef05308ddf128e6e"),
        0x510000,
        Verified: true);

    public static readonly IReadOnlyList<VersionSet> All = [Recommended, LatestBeta, Legacy];

    /// <summary>既定のセット（推奨）。</summary>
    public static VersionSet Default => Recommended;

    /// <summary>設定保存用の ID からセットを引く。不明・未指定なら null。</summary>
    public static VersionSet? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(set => set.Id == id);

    /// <summary>
    /// アプリ内蔵の既知 Civ-Autoloader リリース（新しい順）。
    /// GitHub へ繋がらないときの選択肢と、起動直後の初期表示に使う。
    /// </summary>
    public static readonly IReadOnlyList<AutoloaderRelease> KnownAutoloader =
    [
        new("1.7.8-beta",
            new PinnedAsset(
                "esp32-package-1.7.8-beta",
                "Civ-Autoloader-esp32-1.7.8-beta.zip",
                "1.7.8-beta",
                "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.8-beta/Civ-Autoloader-esp32-1.7.8-beta.zip",
                1_814_716,
                "3d635db77abbd4981688500a7c877b746dcf1ce908c744cb29ee3b91adc1e443"),
            new PinnedAsset(
                "autoloader-s2-1.7.8-beta",
                "Civ-Autoloader-S2.nro",
                "1.7.8-beta",
                "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.8-beta/Civ-Autoloader-S2.nro",
                3_166_988,
                "fa73ffe76b7bb349f2a5a0fa13a50a21a2eb24fbc0a1b1e3435b9f83f6ebbc44")),
        new("1.7.7-beta",
            new PinnedAsset(
                "esp32-package-1.7.7-beta",
                "Civ-Autoloader-esp32-1.7.7-beta.zip",
                "1.7.7-beta",
                "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.7-beta/Civ-Autoloader-esp32-1.7.7-beta.zip",
                1_813_256,
                "c698d8887d79edfa899532835a531ba0adb4979e126e8f93205db7931c78853c"),
            new PinnedAsset(
                "autoloader-s2-1.7.7-beta",
                "Civ-Autoloader-S2.nro",
                "1.7.7-beta",
                "https://github.com/SeanHeuc/Civ-Autoloader/releases/download/v1.7.7-beta/Civ-Autoloader-S2.nro",
                3_166_988,
                "e88ec5fb5fa5f7bc35862fb73ea86066a7e789ef80289cca32e45a798d366d98")),
        new(LatestBeta.Esp32Package.Version, LatestBeta.Esp32Package, LatestBeta.AutoloaderS2),
        new(Recommended.Esp32Package.Version, Recommended.Esp32Package, Recommended.AutoloaderS2),
        new(Legacy.Esp32Package.Version, Legacy.Esp32Package, Legacy.AutoloaderS2),
    ];

    /// <summary>アプリ内蔵の既知 kaiHEN リリース（新しい順）。
    /// 先頭は公式 1.0.0（ouncebrew、2026-12-30 公開）。zip 構造は
    /// 2026-12-30 に実物で確認済み: sdcard/ 配下に hbmenu.nro と
    /// kaihen/bin/{hen,ro,game}/main、bootstrap.bin は zip ルート
    /// （配置時に kaihen/ へ寄せる既存処理で対応）。SHA-256 は
    /// GitHub API の digest とダウンロード実物が一致。</summary>
    public static readonly IReadOnlyList<KaihenRelease> KnownKaihen =
    [
        new("1.0.0",
            new PinnedAsset(
                "kaihen-1.0.0",
                "kaihen_1_0_0.zip",
                "1.0.0",
                "https://github.com/ouncebrew/kaihen/releases/download/1.0.0/kaihen_1_0_0.zip",
                21_482_550,
                "2b4d5c658fa0eff3858076c1e8fc7012b65b37c5ca6e5a94824433876a552e43"),
            new DateTimeOffset(2026, 12, 29, 19, 32, 1, TimeSpan.Zero)),
        new(Recommended.Kaihen.Version, Recommended.Kaihen,
            new DateTimeOffset(2026, 12, 19, 0, 0, 0, TimeSpan.Zero)),
        new(Legacy.Kaihen.Version, Legacy.Kaihen,
            new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero)),
    ];
}

/// <summary>
/// 現在のバージョン選択。Civ-Autoloader と kaiHEN はそれぞれ
/// 独立に選べる（組み合わせは利用者が決める）。アセットは
/// GitHub リリースから取得したもの、または内蔵の既知ピン。
/// </summary>
public sealed record VersionSelection(
    PinnedAsset Esp32Package,
    PinnedAsset AutoloaderS2,
    PinnedAsset Kaihen)
{
    /// <summary>
    /// 既定の選択（内蔵の既知一覧の先頭 = 最新）。オンラインでは
    /// 取得した一覧の先頭が常に選ばれる（問答無用で最新）。
    /// </summary>
    public static VersionSelection Default => new(
        VersionSets.KnownAutoloader[0].Esp32Package,
        VersionSets.KnownAutoloader[0].AutoloaderS2,
        VersionSets.KnownKaihen[0].Asset);
}
