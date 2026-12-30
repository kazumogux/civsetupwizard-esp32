# CivSetupWizard - ESP32

[English](README.md) | 日本語 | [Español](README.es.md) | [中文](README.zh.md) | [Português](README.pt.md) | [한국어](README.ko.md)

**バージョン v1.1.1**

CivSetupWizard - ESP32 は、Switch 2（FW 23.0.1）で Civ VII を使って kaiHEN を導入するための Windows 用セットアップウィザードです。ESP32-S3 ボードと microSD カードが必要です。PCだけで完結するツールではありません。

> ESP32 が Civ VII のワイヤレスロビーに参加してオートローダーセーブを入れます。
ESP32-S3 N16R8 への Civ-Autoloader 書き込み（COM ポート経由）から本体設定、SD カード準備、
オートローダーセーブの導入（ESP32 が Civ VII のワイヤレスロビーに参加する方式）、ソフト（.nro）の導入、そして任意の exFAT 有効化（nx2-exfat-installer.nro の配置/送信と本体側手順の案内）までを画面の案内で進められます。

- 対応 OS: Windows 10 / 11（64bit）
- 表示言語: **日本語 / English / Español / 中文 / Português / 한국어**（OS の表示言語に自動で合わせ、画面から切り替え可能）

---

## スクリーンショット

<img src="docs/screenshots/ja-1.png" alt="注意事項" width="49%"> <img src="docs/screenshots/ja-3.png" alt="書き込み" width="49%">

<img src="docs/screenshots/ja-5.png" alt="SD準備" width="49%"> <img src="docs/screenshots/ja-10.png" alt="Express" width="49%">

## ⚠️ 必ずお読みください

- 本ツールは **Nintendo Switch 2 本体バージョン 23.0.1 専用** です。他のバージョンでは動作しません。
- 本体の改造やソフトの導入は、任天堂の利用規約に違反する可能性があります。**本体やアカウントが BAN（利用停止）されるリスク**があります。
- 作業中も作業後も、**Switch をインターネットに接続しないでください**（eショップ、オンラインプレイ、本体更新を含む）。
- **すべて自己責任**で行ってください。失敗による本体の故障やデータ消失について、本ツールは責任を負いません。
- 本ツールは **exploit や payload を自作しません**。書き込むのは `SeanHeuc/Civ-Autoloader` の
  ESP32 パッケージです。バージョン一覧は最初のページで GitHub から新しい順に取得し、
  常に最新の組み合わせが自動で選ばれます（その回だけ手で変えることもできますが保存されず、
  次回起動時はまた最新に戻ります）。最初のページには前回導入したバージョンも表示されます。
  ダウンロードは GitHub API の SHA-256 digest と zip 内 `SHA256SUMS` で
  検証します（手動選択も可）。
  ファームウェアは本ツールに同梱しません（ESP32 LDN 転送部は GPL-3.0-only/AGPL-3.0 のため）。
  キーボード入力は無いので、JIS/US 配列や日本国内限定モデルかどうかは関係ありません。
- 「導入」ページは **本体のセーブを上書きします**。自動バックアップはありません。進行データの無い別ユーザーでの導入を推奨します。
  セーブを削除すれば通常の状態に戻り、何度でも再導入できます。
- **kaiHEN 本体は同梱しませんが、自動ダウンロードと SD 配置に対応します。**
  公式（ouncebrew）と SeanHeuc/kaihen fork のリリースを新しい順に混ぜて表示し、選んだバージョンを
  GitHub API の SHA-256 digest で検証してから
  リムーバブルドライブへ配置します。既存の `kaihen/` はタイムスタンプ付きで退避し、
  システム/ネットワークドライブには書きません（固定ドライブは明示表示時のみ配置可、フォーマットはリムーバブルのみ）。SD の FAT32 フォーマットは「SD準備」で明示確認付きで実行できます（下記警告）。
- **prod.keys はユーザー自身のものを使います。** LDN 参加に必要な 4 鍵だけを読み、ESP32 の keys パーティションへ書きます。
  鍵の値は画面・ログ・ファイルに出しませんが、**ESP32 内には平文で保存されます**。ボードを他人に渡す場合はフル消去してください。
- **海賊版・ゲームバックアップ・NAND ダンプ・チケット関連の機能はありません**（意図的に実装していません）。
- ダウンロードしたファイルの中身は改変しません（GitHub API の SHA-256 digest で検証します）。
- 公式パッケージは zip 内 `SHA256SUMS` と照合し、不一致・欠落があれば書き込みません。ライセンス表記は `third_party/Civ-Autoloader/` に同梱しています。
- 「exFAT」ページ（exFAT 有効化）のインストーラーは同梱・再配布しません。自動ダウンロードもしません。[AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/) の GBAtemp 添付を自分でダウンロード・展開し、そのフォルダ内の `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro` を「ファイルを選ぶ」でファイルとして選んでください。インストーラーが未選択でも kaiHEN の配置自体は続行でき、インストーラーだけ後から手動配置できます。Nintendo ファームウェアと prod.keys は同梱・ダウンロード・復号しません。「exFAT」ページの任意の構成チェックでは prod.keys の存在とサイズのみ確認します（「書き込み」ページの鍵読み取りとは別です）。
- **実機確認済み（2026-12-09〜10、開発者の Switch 2 / 23.0.1）**: ESP32 書き込み、SD 配置（FAT32 フォーマット含む）、セーブ導入、kaiHEN 起動（FS レース 4 回失敗→本体再起動→5 回目成功）。Civ-Autoloader は beta 版で成功率は低めです。exFAT 有効化も実機で成功を確認済みです（下記）。

---

## 何を自動化して、何を自動化しないか

| 工程 | このツール | 理由 |
| --- | --- | --- |
| COM ポート列挙・チップ判定（ESP32-S3 / flash 16MB）・書き込み | **自動**（公式パッケージを SHA256SUMS 検証し、使用範囲の消去＋複数イメージ＋鍵 blob を書き込み、MD5 照合） | 手作業で間違えやすい部分 |
| 本体設定（90DNS・自動更新・エラー送信） | 手順を表示（値はコピー可） | 本体側の設定は画面を見ながら行う必要がある |
| SD カード準備（kaiHEN ファイル配置） | **自動**（選んだ版をダウンロードし、リムーバブルドライブへ配置・検証。S2.nro も任意） | 同梱はしない。システム/ネットワークはブロック、既存 kaihen/ は退避 |
| オートローダーの導入 | ESP32 が実行（「導入」ページは手順案内＋自己申告チェック） | ロビー参加とセーブ送信は ESP32 側の仕事で、PC から進捗は見えない |
| ソフト（.nro）の導入 | **自動**（配置方法を選択可: SD カード経由は「SD準備」で kaiHEN と一緒に /switch/ へ配置、FTP 経由は「アプリ」ページで送信） | 配布元の GitHub リリースをそのまま使うだけ。バイナリは同梱しない。取得物はキャッシュして再利用 |
| exFAT 有効化（任意） | **自動**（インストーラーとファイル/フォルダは自分で用意して手動選択し、SD 経由は「exFATファイル」で配置、FTP 経由は「exFAT」ページで送信） | 同梱・再配布・自動ダウンロードはしない。公式チェックサム未公表のため、選択ファイルの NRO 検証とカード上の ○/× 実地確認を行う。本体側実行は案内のみで、適用成功は断定しない |

---

## 動作環境

| 項目 | 内容 |
| --- | --- |
| OS | Windows 10 / 11（64bit） |
| ランタイム | .NET 8 **Desktop** Runtime（軽量版を使う場合） |
| ネット接続 | 任意（公式パッケージと kaiHEN の取得、「アプリ」ページの .nro 取得には必要） |
| その他 | 下記「準備するもの（用途別）」を参照 |

### 準備するもの（用途別）

「自動ダウンロード可」以外は自分で用意してください。prod.keys と Switch 1/2 のファームウェア類は同梱・自動ダウンロードしません。

**① ESP32 書き込み用（「書き込み」ページ）**

- Windows PC（自分で用意）
- ESP32-S3 **N16R8** ボード（16MB flash / 8MB OPI PSRAM、USB と USB-UART の 2 口、自分で用意）とデータ転送対応 USB ケーブル
- prod.keys（自分で用意）: 自分の Switch 1 からダンプしたもの。③ exFAT 有効化でも同じものを使います
- 公式 Civ-Autoloader ESP32 パッケージ zip（自動ダウンロード可。手動選択も可）

**② SD / kaiHEN 導入用（「SD準備」「導入」ページ）**

- Switch 2 本体（本体バージョン 23.0.1、自分で用意）
- Civ VII カートリッジ（初代 Switch 版・物理 1.0.0、自分で用意）
- microSD カード（自分で用意。exFAT 未有効化なら FAT32 の通常 microSD）
- kaiHEN（自動ダウンロード可。「SD準備」で SD へ配置）

**③ exFAT 有効化用（任意。「exFATファイル」ページで配置、「exFAT」ページで実行）**

- AIO NX2 Local Updater v1.0.1 内の `nx2-exfat-installer.nro`（自分で用意。ダウンロード済み AIO フォルダ内から「ファイルを選ぶ」で選択。同梱・再配布・自動ダウンロードなし）
- prod.keys（自分で用意。①と同じもの）
- Switch 1 ファームウェアダンプ `nx1_fw/`（自分で用意。同梱・自動ダウンロードなし）
- Switch 2 ファームウェア 23.0.1 `firmwares/NX2_23_0_1/`（自分で用意。本体のバージョンとは別にファイルとして用意。同梱・自動ダウンロードなし）
- microSD Express カード（自分で用意）
| シリアルドライバ | COM 側の USB-UART チップ（CH343 など）のドライバーが必要な場合があります |

配布 zip は 2 種類あります。

| 種類 | ファイル | サイズ | 必要なもの |
| --- | --- | --- | --- |
| 軽量版（framework-dependent） | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip` | 約 0.6 MB | .NET 8 Desktop Runtime |
| 自己完結版（self-contained） | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip` | 約 63 MB | なし（ランタイム同梱） |

どちらの zip にも `third_party/Civ-Autoloader/`（ライセンスと第三者表記）が入ります。
ファームウェアと kaiHEN は入っていません。「書き込み」/「SD準備」で選んだバージョンを自動ダウンロードするか、手動で用意してください。

ランタイムが入っていない PC では、軽量版の起動時に案内ダイアログが出ます。
`https://dotnet.microsoft.com/download/dotnet/8.0` の「.NET Desktop Runtime 8.x」を導入するか、自己完結版を使ってください。

---

## 使い方

zip を解凍し、`CivSetupWizard.exe` をダブルクリックします。最初のページでコースを選びます（フルセットアップ／Express 再配置のみ。あわせて ESP32 書き込み済み・exFAT 有効化の有無・配置方法（SD／FTP）を指定）。選んだコースに必要なページだけが 3〜10 ステップで表示され、画面上の番号もコースに合わせて振られます。通過だけの空ページはありません。条件のあるページでは、上部のバーに「次に進むために不足しているもの」が常時表示されます。全ページを出現順に並べると次の通りです。

1. **注意事項（コース選択）** — 先にツールの説明、後に BAN リスク・オンライン接続禁止・自己責任・23.0.1 限定の警告を確認し、同意にチェックを入れると先へ進めます。フルセットアップの場合は、この画面でコースの選択も行います（ESP32 書き込み済みなら「書き込み」をスキップ、exFAT 有効化の有無、配置方法 SD カード経由／FTP 経由は折りたたみ詳細の中）。導入済みで Express カードへの kaiHEN 再配置だけ行う場合は、同意後に押せるようになる「導入済みでExpressカードにkaiHEN再配置のみ行う」にチェックすると、「次へ」で「Express」へ直接進みます。
2. **準備** — 必要なものを用途別（①ESP32書き込み用 ②SD/kaiHEN導入用 ③exFAT有効化用・任意）に表示します。自動ダウンロード可／自分で用意するものの区別と、本体バージョンの確認方法もここにあります。
3. **書き込み** — COM ポート、公式パッケージ（zip または展開フォルダ）、prod.keys を選びます。
   パッケージは SHA256SUMS、prod.keys は必要な鍵 4 つの有無を検証します（鍵の値は表示しません）。
   書き込み準備チェックリストで不足項目が分かります。「書き込みを開始」は不足があると
   不足項目を列挙して警告し、開始しません。全部そろえばボード全体を消去し、イメージと鍵 blob を書いて MD5 照合します。
   書き込みモードに入れるときは **BOOT を押したまま RST → BOOT を離す**。ログは「詳細を表示」で開けます。
   既に書き込み済みの ESP32 がある場合は「書き込み済みのためスキップする」で先へ進めます（未書き込みのボードでは導入できません）。
4. **本体設定** — 自動更新 OFF、エラー情報送信 OFF の手順と、Switch2 本体に Wi-Fi 接続設定がある場合のみ必要な 90DNS の設定値（コピーボタン付き）。DNS は接続ごとに設定するもので、Wi-Fi の接続設定が 1 つもなければ不要。ESP32 の N-Hole（オフライン用アクセスポイント）の説明もここにあります。
5. **SD準備** — kaiHEN を自動ダウンロードして SD へ配置します。必要なら FAT32 フォーマットもできます（全データ消去・明示確認付き）。
   配置方法（SD カード経由／FTP 経由）は最初のページのコース選択で決まります。
   **SD カード経由**（既定・おすすめ）では、選択ダイアログ（検索・カテゴリ絞り込み・全選択／全解除）で選んだソフトを kaiHEN と一緒に配置し、exFAT ファイルは次の「exFATファイル」で配置します。
   **FTP 経由**では「アプリ」/「exFAT」ページで送信します（本体と PC の両方を N-Hole に接続するか、家の LAN＋90DNS が前提）。
6. **exFATファイル（任意）** — SD カード経由では、上部で「exFATを有効化する」を選ぶと、exFAT インストーラーとファイル/フォルダ
   （`prod.keys` / `nx1_fw/` / `firmwares/NX2_23_0_1/`）を SD カードへ配置できます。ドライブは「SD準備」で選んだものが引き継がれます。各項目はラベル＋パス＋「参照…」の行で選びます
   （インストーラーはダウンロード済み AIO フォルダ内から手動選択。自動ダウンロードはしません。パスは設定に記憶）。
   配置前・配置後ともカードの中身を実際に読み直し、項目ごとに ○（カード上にある）/ ×（無い）を表示します。
   選択しただけでは配置されません。「exFATファイルをSDカードに配置」を押してください。ファイル/フォルダが不足したまま配置することもできますが、不足が明示され、そのままでは実行できません。
   上部で「有効化しない／本体はexFAT有効化済み」を選ぶと選択欄がグレーアウトし、配置なしでそのまま次へ進めます（有効化済みの本体では「Express」で再配置できます）。
   FTP 経由でも上部の二択は同じで、「exFATを有効化する」場合はここでは配置せず案内だけを表示し、選択・送信は kaiHEN 起動後の「exFAT」ページで行います。
7. **導入（オートローダー）** — 手順形式の案内です。kaiHEN 配置済み SD を Switch2 本体へ入れます（通常の microSD では「microSD Express 以外は使えません」という警告が出ますが故障ではなく、HOME ボタンで閉じてください。本体でフォーマットすると kaiHEN が消えます。microSD Express では警告は出ません）。本体はインターネットに接続せず（Wi-Fi の電波はオンのまま、家の Wi-Fi には接続しない）Civ VII で「マルチプレイヤー」→「ワイヤレス」→「マルチプレイヤーゲームを作成」→「＋ ロビーをホストする」でロビーを開きます。オフラインでは Civ VII 自体の動作が凄く遅くなりますが正常です（インターネットには接続せず、そのまま進めてください）。BOOT を押す前にスマホや PC の Wi-Fi 一覧で「N-Hole」が出ているか確認し（出ていなければ USB 挿し直し／RST）、ESP32 の BOOT を 1 回押します。
   本体に `Install finished` が出たら Civ VII を完全終了し、再起動して「ゲームをロード」で kaiHEN 起動を確認します。「ゲームをロード」後の赤い Failed 画面（STATE IS SAFE TO RESTART）は故障ではなく、Civ VII を完全終了→再起動→「ゲームをロード」の繰り返しで通ります（数回かかることがあり、本体再起動も有効）。
   導入はローカル無線でインターネット不要です。Wi-Fi/DNS の前提と、失敗時（セーブ削除で再試行可）の対処も画面に書いてあります。
   確認チェックは各ステップの直下にあり、自己申告です。全ステップにチェックするか、「この工程を飛ばす」を選ぶと次へ進めます。
   「Install finished」後の ESP32 の扱いは配置方法で変わります（SD 経由は USB を抜いて可、FTP 経由で N-Hole を使う間は電源を入れたまま）。
8. **アプリ** — このページは FTP 経由のときだけ表示されます（SD カード経由では「SD準備」で配置済み）。
   FTP 経由ではソフトの一覧（名前つきのカード）から入れたいものを選び、「入れる」を押すだけです。
   一覧は「SD準備」または「Express」を開いたときに自動更新されます（ここでは「リストを更新」で手動更新のみ。一覧取得は PC のネット接続のみで、Switch の IP は不要）。
   接続先の Switch IP は手入力します（ounceshell / hbmenu の画面で確認）。
   配布元の最新リリースから `.nro` を取得してキャッシュし、ounceshell の内蔵 FTP で `sdcard/switch` へ送ります。
   カテゴリ絞り込み・名前検索、「リストを更新」（hblist の表を取り込み）、
   手元の `.nro` を選んで送る導線もあります。
9. **exFAT（任意）** — SD カード経由では配置済み一覧（インストーラー＋ファイル/フォルダの有無）と「配置後の本体側手順」だけを表示します。
   配置記録が無い場合は、「exFATファイル」に戻って配置する具体的手順を案内します。配置記録は配置成功時のみ保存され、アプリを閉じても残ります（選択を変更すると取り消されます）。
   FTP 経由では `nx2-exfat-installer.nro`（ダウンロード済み AIO フォルダ内から「インストーラーを選ぶ」で選択）とファイル/フォルダを検証（存在・サイズ・NRO マジック／件数・合計サイズ）して ounceshell FTP で `sdcard/switch/nx2-exfat-installer/` へ一緒に送ります。接続先 IP は「アプリ」と共有の手入力です。
   同意チェックなしでは送信できず、「この工程を飛ばす」導線もあります。完了表示は経路に応じて「**配置完了**」／「**送信完了（exFAT の適用は未検証）**」までで、成功は断定しません。
   配置後／送信後は機内モードにしてインストーラーを起動し、次の順番で選択します（2211-0525 等の注意付き）。
   ① Available actions で **[A] Install exFAT / Firmware from SD (100% offline)**（[X] LAN は選ばない）
   ②「Transfer OK! Apply now via the official updater?」で **[A] Confirm**（[B] Cancel は選ばない）
   ③「SUCCESS! BootImagePackageExFat flashed... Reboot Switch 2 to enable exFAT!」が出たら **[+] Exit** して本体再起動。
   メニューに戻ってもう一度 [A] を押さないでください（赤字の Receive failed が出て混乱します）。
   再起動後にオフラインで microSD Express の認識を確認します。
   **注意**: exFAT 有効化後に microSD Express へ切り替える場合は、セットアップに使った microSD の中身をまるごと（`kaihen/`、`switch/`、`hbmenu.nro` などすべて）Express カードへコピーしてください。Express カードが空のままだと kaiHEN は起動しません。また、Civ VII は起動からメニュー操作まで時間がかかることがあります（正常です。機内モードで少し速くなることがあります）。
10. **Express（任意）** — exFAT 有効化後、kaiHEN 一式と選んだソフトだけを microSD Express（exFAT、フォーマットなし）へ再配置し、カードの中身を○/×で確認します。ソフトは「SD準備」と同じ選択ダイアログ（同じ一覧・同じ選択、開いたときに自動更新）で選び、選んだソフトも再配置ボタン 1 回で一緒に配置されます。Express カードが空のままだと kaiHEN は起動しません（microSD の中身をまるごと手動コピーしても同じです）。
11. **完了** — 以後の起動方法（Civ VII で Load Game → kaiHEN → R 押しで hbmenu。戻すときはセーブ削除）。

### 表示言語

- 起動時に OS の表示言語を判定し、日本語・スペイン語・中国語・ポルトガル語・韓国語ならその言語、それ以外は英語で表示します。
  Windows では `GetUserDefaultUILanguage` のプライマリ言語 ID（日本語 0x11 / スペイン語 0x0A / 中国語 0x04 / ポルトガル語 0x16 / 韓国語 0x12）で判定し、
  取得できない場合は `CultureInfo.InstalledUICulture` にフォールバックします。
- 上部の言語ドロップダウンでいつでも切り替えられます（全ページ・ボタン・ヒント・ダイアログ・ログに即時反映）。
- 選んだ言語は `%APPDATA%\CivSetupWizard\settings.json` に保存され、次回起動時はこれが優先されます。

### 保存先

- `%APPDATA%\CivSetupWizard\settings.json` — 表示言語、prod.keys のパス（鍵の中身は保存しません）、ソフト/インストーラーの配置方法
- `%APPDATA%\CivSetupWizard\cache\` — ダウンロード済みデータ（公式パッケージ、kaiHEN、S2.nro、ソフト）

保存先は `%APPDATA%\CivSetupWizard\` 配下に統一しています（nx2-esp32-updater と同じ Roaming 方式）。
旧 `%LOCALAPPDATA%\CivSetupWizard\` 側の設定・キャッシュがあれば、読み込み時に移行して再利用します。

削除しても本体側の設定や書き込み済みボードには影響しません。

### 公式パッケージと鍵 blob（「書き込み」ページ）について

書き込むのは、最初のページで選んだバージョンの公式 Civ-Autoloader ESP32 パッケージです
（選択は常に最新が自動で選ばれます。書き込み配置は GitHub 上の `layouts.json` で配布し、
アプリ更新なしで追加できます）。「書き込み」の自動ダウンロード
（GitHub API の SHA-256 digest で検証、キャッシュは `%APPDATA%\CivSetupWizard\cache`）か、
手動で用意した zip / 展開フォルダの選択が使えます。同梱はしません。
書き込み配置が未登録のバージョンは、選択とダウンロードはできても書き込みはできません
（配置が登録されるとアプリ更新なしで書き込めるようになります）。

- 検証: zip 内 `SHA256SUMS` と必須 5 イメージ
  （`bootloader.bin` / `partition-table.bin` / `Civ-Autoloader-esp32.bin` /
  `blob_tpl.bin` / `blob_apply.bin`）の SHA-256 照合、サイズ上限、
  パストラバーサル・重複エントリの拒否。展開はメモリ上のみです。
- 配置: `0x0` / `0x8000` / `0x10000` / `0x110000` / `0x290000`、鍵 blob は `0x390000`
  （上流 `flash_prebuilt.py` と同一）。
- 消去: パーティション表の使用範囲内（イメージ間ギャップ含む）を全て消去・上書きしてから書きます。パーティション表より後ろの未使用末尾は参照されないため触りません（上流のフル消去との差異）。
- 鍵 blob: 自分の prod.keys から `aes_kek_generation_source` /
  `aes_key_generation_source` / `master_key_00` / `master_key_12` の 4 鍵だけを読み、
  `CIVK` ヘッダー + CRC32 の 76 バイト blob をメモリ上で生成します。
  鍵の値は画面・ログ・ファイルに出さず、書き込み後にゼロ化します。
  ただし ESP32 の keys パーティション内には平文で保存されます。
- 出典: `SeanHeuc/Civ-Autoloader`（配置は各バージョンの公式 `flash_prebuilt.py` で確認して登録）。
  https://github.com/SeanHeuc/Civ-Autoloader/releases
- ライセンス: 本体 MIT、ESP32 LDN 転送 GPL-3.0-only/AGPL-3.0、JS ペイロード MIT、
  ESP-IDF Apache-2.0。原文と第三者表記は `third_party/Civ-Autoloader/` に同梱しています。
  ファームウェアを同梱しないため、配布物に GPL/AGPL コードは含まれません。

### kaiHEN 本体について

kaiHEN 本体は同梱しません。最初のページで選ばれたバージョン（常に最新が自動選択。公式と fork で同名の版がある場合は公式を優先します。
一覧は公式 ouncebrew と SeanHeuc/kaihen fork のリリースを新しい順に混ぜて表示）を
「SD準備」で自動ダウンロードし、GitHub API の SHA-256 digest で検証してから SD へ配置します。
作者の実機テストでは Civ-Autoloader 1.7.7-beta + kaiHEN 1.0.0 が 3 回中 2 回起動しました
（本体や SD カードによって結果は変わります）。
ドライブ一覧は既定で SD カード候補（リムーバブル・メディアあり）のみを表示します。
SD リーダーが固定ドライブとして見える環境では「すべてのドライブを表示」を入れると
固定ドライブも選んで配置できますが、システム/ネットワーク/メディアなしのドライブは
グレーアウト表示で選択できません。フォーマットは誤消去防止のためリムーバブルのみです。
既存の `kaihen/` は `kaihen.bak-YYYYMMDD-HHmmss` へ退避し、無関係なファイルは触りません。
配置後は `kaihen/bin/bootstrap.bin`（旧配置 `kaihen/bootstrap.bin` でも可）、`kaihen/bin/{hen,ro,game}/main`、`hbmenu.nro` の存在を検証します。
ダウンロード済みデータは `%APPDATA%\CivSetupWizard\cache` に保存され、SHA-256 一致時は
再ダウンロードせず再利用します（「書き込み」/「SD準備」にキャッシュ状態と保存先を表示、フォルダを開くリンク付き）。
prod.keys は選択したパスだけを設定ファイルに記憶し、次回起動時に自動で読み込みます
（鍵の中身は設定ファイルに書きません。ファイルが移動・削除されていたら再選択を促します）。
任意で `Civ-Autoloader-S2.nro`（SHA-256 ピン `98ac941e…`）も `/switch/` へ配置できます。
exFAT カードは本体の exFAT 有効化確認チェックが必須です。exFAT 未有効化の本体向けには、
「SD準備」の「FAT32 にフォーマット」でその場で FAT32 化できます。**破壊的操作です: 対象カードの
全データが消え、元に戻せません。** リムーバブルドライブのみ対象で、ドライブ文字・容量・
現在のファイルシステムを表示し、ドライブ文字の入力による明示確認を取ってから Windows 標準の
format.com でクイックフォーマットします。管理者権限が必要な場合があります（勝手に昇格はしません）。
32GB 超カードは Windows の版によって FAT32 フォーマットが拒否されることがあります
（Windows 更新、Rufus 等の別ツール、32GB 以下カードを検討）。既に FAT32 の場合は不要と表示します。
ドライブ表示は一覧・確認ダイアログとも「E:（容量 64GB / 空き xxGB、FAT32、ラベル）」形式です。
フォーマットと配置の進捗バー・状況表示は分離し、それぞれのボタンの直下に出ます
（開始時にその位置へ自動でスクロールします）。
手動配置＋自己申告チェックの経路も残しています。

### オートローダー（「導入」ページ）について

ESP32 が Civ VII のワイヤレスロビー（LDN）に参加し、UDP 9027 でオートローダーセーブを入れます。
PC 側の送信処理はありません。「導入」ページは手順案内と自己申告チェックだけです。

- セーブは上書きされ、自動バックアップはありません。別ユーザーでの導入を推奨します。
- 戻すときは本体設定でそのユーザーの Civ VII セーブデータを削除します。再導入は何度でもできます。
- Civ-Autoloader は beta 版です。成功率は実機未検証です。

### ソフトの導入（「SD準備」/「アプリ」ページ）について

配置方法は最初のページのコース選択で決まります。**SD カード経由**（既定）では、SD が PC に挿さっている「SD準備」の段階で
選んだソフトを kaiHEN と一緒に `/switch/` へ配置します（既存ファイルは退避）。
**FTP 経由**では、kaiHEN 起動後に「アプリ」ページから送信します。
`ounceshell`（kaiHEN に同梱される VitaShell 移植）は内蔵 FTP サーバーを持ち、
`sdcard/switch/` 配下の `.nro` がメニューに並びます。

- **一覧**: `hblist`（`ouncebrew/hblist` の `docs/index.md`）を 2026-11-25 時点で同梱しています。
  JSON はメタデータのみ（id・表示名・カテゴリ・リポジトリ・種別・備考）で、**`.nro` などのバイナリは含みません**。
  「リストを更新」で配布元の Markdown 表を取得して同梱分にマージします（取得に失敗したら同梱のまま）。
- **導入**: GitHub Releases API（`/releases/latest`）で最新リリースを解決 → `.nro` を優先、無ければ `.zip` を取得して
  中の `.nro` を選ぶ → サイズ検証 → キャッシュ（`cache/apps/<id>/`、同名・同サイズなら再ダウンロードしない）→
  SD 経由は `/switch/` へ配置、FTP 経由は `STOR` で `sdcard/switch/<ファイル名>` へ送信。
  「SD準備」または「Express」画面を開くと一覧を自動更新します（「アプリ」ページは手動更新のみ。一覧取得は PC のネット接続のみで Switch の IP は不要）。
  進捗はダウンロード % と送信 % を分けて表示し、失敗理由（配布物なし／サイズ不一致／FTP 失敗）はカードと進捗欄に出します。
  完了後はカードの状態が「導入済み」になり、次回の接続テスト時に `LIST` の結果からも判定されます。
- **FTP**: 接続先 IP は「アプリ」/「exFAT」ページで手入力（両ページで共有）、ポート既定 **1337**、ユーザー / パスワード既定 `anonymous` / 空（画面で変更可）。
  パスワードはディスクに保存しません。実装は PASV・`TYPE I`・`LIST`・`STOR` のみの最小構成で、
  応答コード（`150` / `226` など）を厳密に確認します。`sdcard/switch` を開けない場合は `switch` も試します。
- **未対応**: プラグイン（FTPD Plugin など）は配置先が未確認のため v1 では「未対応」表示のみ。
  GitHub 以外（GitLab など）の配布元も自動取得しません（Moonlight など）。どちらも配布元から手動で入れてください。

FTP のポート・認証は実機で未確認です（`ounceshell` の既定値とされる 1337 / anonymous を初期値にしています）。

### exFAT 有効化（「exFAT」ページ・任意）について

実証済み経路だけを案内します: 本体 23.0.1 で Civ7 経由 kaiHEN を起動し、
`nx2-exfat-installer.nro` を SD 配置（「exFATファイル」ページ）または FTP 送信（「exFAT」ページ）で用意して、
本体側で機内モードにして [A] SD ループバックを実行する方式です。選択肢は
① Available actions で [A] Install exFAT / Firmware from SD (100% offline)（[X] LAN は選ばない）→
②「Transfer OK! Apply now via the official updater?」で [A] Confirm（[B] Cancel は選ばない）→
③「SUCCESS! BootImagePackageExFat flashed... Reboot Switch 2 to enable exFAT!」で [+] Exit して再起動、
の順です。メニューに戻ってもう一度 [A] を押さないでください（赤字 Receive failed が出ます）。

- **入手方法**: [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)（JmpCallPoo、GBAtemp スレッド添付）の
  `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro`。
  https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/
  公式配布は GBAtemp 添付のみで公式チェックサムが公表されていないため、SHA 固定はできません。
  同梱・再配布・自動ダウンロードはしません。自分でダウンロード・展開した AIO フォルダ内から
  ファイルとして手動選択してください（NRO 形式は検証します）。
- **SD 配置レイアウト**: インストーラーはファイル/フォルダと同じフォルダに置きます。
  `prod.keys` / `nx1_fw/` / `firmwares/NX2_23_0_1/` はユーザーが用意し、SD 経由では「exFATファイル」で選択して一緒に配置します
  （`prod.keys` は記憶済みパスが初期値。SD 上に平文で置かれるため、有効化完了後に削除してください。
  パスだけを記憶し、鍵の中身は表示・ログ・設定に保存しません）。
  FTP 経由では「exFAT」ページで同じ選択をインストーラーと一緒に送信します。

  ```
  /switch/nx2-exfat-installer/
    nx2-exfat-installer.nro
    prod.keys
    nx1_fw/
    firmwares/NX2_23_0_1/
  ```
バージョン偽装や LDN 同バージョン exFAT 配信は実装していません。

- **事前チェック**: 選んだファイルの存在・サイズ・拡張子と、先頭 0x14 バイトだけを読んで
  offset `0x10` の NRO マジック `NRO0` を確認します。ファイル名が想定と違う場合は警告のみで送信は止めません。
  送信直前にも再検証します。
- **ファイル/フォルダのチェック**: `prod.keys` / `nx1_fw/` / `firmwares/NX2_23_0_1/` の
  存在とファイル数・合計サイズ（NX2 は `.nca` 数も）だけを表示します。**prod.keys の中身は開きません**（ログにも出しません）。
  中身の正しさは保証しません。選択されているのに読めない種別がある場合は配置・送信を止めます。
  未選択の種別は不足として明示した上で、インストーラーだけの配置・送信もできます。
- **送信（FTP 経由）**: 手入力した IP と「アプリ」と同じ FTP 設定（既定 1337 / anonymous / 空）を使い、
  インストーラーとファイル/フォルダを `sdcard/switch/nx2-exfat-installer/`（開けない場合は `switch/` 配下）へ送ります。
  進捗と失敗理由を表示します。同意チェックなしでは送信できません。「この工程を飛ばす」導線もあります。
- **同梱・再配布しないもの**: インストーラー本体、kaiHEN 本体、Nintendo ファームウェア、prod.keys（インストーラーは自分で用意して手動選択します。自動ダウンロードもしません）。
  このツールは exploit / payload を自作しません。
- **表示の境界**: 完了は経路に応じて「配置完了」／「送信完了（exFAT の適用は未検証）」までです。適用できたかは、
  再起動後にオフラインで microSD Express が認識されるかで判断してください。
  2211-0525 は同バージョンで既に exFAT 有効な場合にも出ることがあるため、表示だけで成否を断定しません。

---

## 画面構成

- 上部バー: 左にブランドとサブタイトル、右に言語ドロップダウンと表示倍率
- その下: 横並びのステップチップ（コースに応じて 3〜10、現在地を塗りで強調、到達済みはクリックで移動可）
- 条件のあるページ: 本文の上に「次に進む条件」バー（不足項目の表示と該当箇所への移動ボタン）
- 中央: 最大幅 720px の単一カラム。角丸 14px のカードに見出し・説明・本文
- フッタ: 左に短いヒント、右に「戻る / 次へ」

配色はウォームな紙色の背景 `#F7F4EF`、深いティールのアクセント `#0F766E`、墨色の文字 `#1F2328`、警告は朱 `#B4342A` です。
寸法・色・文言はそれぞれ `UI/Theme.cs`（UiLayout / Theme）、`Core/Localization/Strings.cs` に集約しているので、
プレビュー作成や文言調整はその 2 ファイルを見れば足ります。
「アプリ」ページの一覧カードは 312 × 118 の 2 列（間隔 14、左 x=0 / 右 x=326）で、カード内の座標は
`UI/Pages/AppsPage.cs` 冒頭のコメントにまとめています。

---

## ビルド

```bash
# ビルド（Linux でも EnableWindowsTargeting で通ります）
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release

# 軽量版（framework-dependent 単一 exe）
dotnet publish src/CivSetupWizard/CivSetupWizard.csproj -c Release \
  -r win-x64 --self-contained false \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true

# 自己完結版（ランタイム同梱の単一 exe）
dotnet publish src/CivSetupWizard/CivSetupWizard.csproj -c Release \
  -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```


## テスト

WinForms に依存しないロジック（`src/CivSetupWizard/Core/` ほか）は、同じソースをリンクした
コンソールプロジェクトで Linux 上で検証できます。

```bash
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

現在 **166 件**（うちモック FTP 10 件は実行環境の TCP 制限で失敗する既知分）。

対象: 言語判定（ja → 日本語 / それ以外 → 英語 / 保存値の優先）、リソース表の ja/en キー一致と非空、
言語設定の読み書き、SLIP の組み立てと切り出し、要求/応答パケットのヘッダーとチェックサム、
GET_SECURITY_INFO のチップ判定（ESP32-S3 / 別チップ）、RDID からの flash 容量判定（16MB / 8MB / 不明）、
ROM 準拠の 1KB ブロック書き込み計画、イメージヘッダー検証、
モック ROM に対する接続 → SPI 設定 → 書き込み → MD5 照合 → 再起動、チップ違い／8MB／容量不明／高速ボード失敗時の分岐、
COM 番号の並べ替え、リリース JSON の解析、サイズ検証、`IP:ポート` の検証、IP 手入力の保持、
および**ソースに旧方式（Pico / UF2 / ブリッジ / 配列）の経路や特定の名前・語が残っていないことの自動チェック**。

Civ-Autoloader まわりは、合成ダミー値での keys blob 生成（形式・CRC32 既知ベクトル・欠落/長さ違いの報告に
鍵の値が含まれないこと・ゼロ化）、合成 zip パッケージの SHA256SUMS 検証（正常系・SHA 不一致・欠落・
パストラバーサル・展開フォルダ）、複数領域の重なり/範囲/整列検出とギャップ消去の使用範囲カバーを検証します。

ソフト（「SD準備」/「アプリ」）まわりは、同梱カタログ JSON の解析（必須項目・重複・壊れた JSON）、
hblist の Markdown 表の解析（列順の変更・GitLab・Bundled・Plugin・リンク無し行）、
asset の選択（`.nro` 優先 / `.zip` / デバッグ記号の除外 / zip 内 `.nro` / 該当なし）、
**ループバックのモック FTP サーバーに対する `LIST` / `STOR` / 接続拒否 / 挨拶異常 / ログイン失敗 / PASV 不正 / 550 / 226 欠落 / サイズ不一致**、
状態の判定（同梱・プラグイン・GitHub 以外・一覧からの導入済み判定）を検証します。

exFAT（「exFATファイル」/「exFAT」）まわりは、NRO マジック（offset 0x10 の `NRO0`）の正常系／不一致／欠落／拡張子違い、
名前違いは警告のみであること、ローカルフォルダ構成の正常系／欠落／空フォルダ、
**prod.keys の中身が結果に含まれず、Core/ExFat が鍵を読む API を使っていないこと**、
同意・検証・接続先・任意チェックによる送信可否と、送信完了／スキップでのみ次へ進めることを検証します。
配置経路まわりは、経路の既定値・設定保存/復元、ESP32 を抜いてよいかの出し分け、「exFAT」SD 経由のゲーティング、
追加配置計画（重複・欠落・.nro 以外で停止、exFAT インストーラーの配置先）、SD 一括配置（既存退避）、
インストーラーが自動ダウンロードされないこと（手動選択のみ）を検証します。

---

## 構成

```
src/CivSetupWizard/
  Program.cs              エントリポイント
  Core/                   WinForms 非依存の純粋ロジック（テスト対象）
    Esp32/                ESP32-S3 のシリアル書き込み（WinForms 非依存）
      Esp32Protocol.cs       ROM コマンド定数・SLIP・パケット・RDID 容量表
      Esp32BootloaderClient.cs  同期 → チップ判定 → 消去 → 複数イメージ書込み → MD5（esptool 相当・スタブなし）
      Esp32DeviceInfo.cs    チップ／flash 判定と表示
      Esp32FlashPlan.cs     ROM 準拠 1KB ブロック計画、複数領域検証、ギャップ消去
      FirmwareImageChecks.cs イメージヘッダー検証・SHA-256
      SerialPortCatalog.cs  COM 番号の並べ替え
      IEsp32Transport.cs    ポート抽象（テストではモック）
    Autoloader/           Civ-Autoloader パッケージ検証と鍵 blob（WinForms 非依存）
      AutoloaderPackage.cs  zip/フォルダ検証（SHA256SUMS・上限・トラバーサル対策）
      ProdKeys.cs           必要な鍵 4 つの読み取りと keys blob 生成（値は出さない）
    Localization/         言語判定・リソース表（ja/en/es/zh/pt/ko）・メッセージ型
    Settings/             表示言語・prod.keys パス・配置経路の保存（settings.json）
    Placement/            配置経路（SD カード経由 / FTP 経由）とコース判定（WizardFlowPlanner）、追加配置計画
    GitHubRelease.cs      リリース JSON 解析
    ReleaseSource.cs      配布元・フォールバック・サイズ検証
    EndpointParser.cs     IP:ポート / IPv4 検証
    ConsoleSession.cs     「アプリ」/「exFAT」で共有する手入力 IP
    Homebrew/             ソフトの一覧・状態・FTP（WinForms 非依存）
      HomebrewApp.cs         項目・種別・カテゴリ・リポジトリの解析
      HomebrewCatalog.cs     カタログ JSON の解析とマージ
      HomebrewListParser.cs  hblist の Markdown 表の解析
      HomebrewAssetSelector.cs リリース asset と zip 内 .nro の選択
      HomebrewStatus.cs      状態判定・置き場所・セッション設定
      FtpClient.cs           PASV / TYPE I / LIST / STOR の最小実装
    ExFat/                exFAT 有効化の検証・構成チェック・送信可否（WinForms 非依存）
      ExFatPlan.cs           NRO マジック検証・フォルダ構成・CanSend / CanAdvance
      ExFatInstallerSource.cs 入手元（AIO v1.0.1）・AIO フォルダ内パス・SD 配置レイアウト（手動選択のみ）
  Resources/Homebrew/    同梱カタログ（catalog.json、メタデータのみ）
  Services/               OS・ネットワーク操作
    HttpDownloader.cs     最新版解決・進捗付きダウンロード
    SerialPortTransport.cs COM ポートの読み書き（System.IO.Ports）と一覧
    Esp32FirmwareInstaller.cs 使用範囲消去→複数イメージ＋鍵 blob 書き込み→MD5照合
    HomebrewResources.cs  同梱カタログの読み込み・hblist の取得
    HomebrewInstaller.cs  リリース解決→キャッシュへダウンロード→zip 展開→FTP 送信
  UI/                     ウィザード UI（WinForms）
    Theme.cs              寸法（UiLayout）と配色（Theme）
    Chrome.cs             ステップチップ・言語ドロップダウン・表示倍率
    CardPanel.cs          角丸カード
    StackLayout.cs        折り返しテキストの縦積み
    WizardPage.cs         ページ基底（言語切替で作り直す）
    MainForm.cs           枠・ナビゲーション
    HomebrewCard.cs       一覧カードの枠
    Pages/                各ページの画面（コースで出し分け）
tests/CivSetup.Core.Tests/  ロジックのコンソールテスト
```

---

## 既知の未検証点（NOT TESTED）

以下は**実際には確認できていません**。実機で試す場合は自己責任でお願いします。

- **実機確認済み（2026-12-09〜10、開発者の Windows PC / ESP32-S3 N16R8 / Switch 2 23.0.1）**:
  ESP32 書き込み（自動リセットで BOOT+RST 不要だった）、SD 配置と FAT32 フォーマット（249.9GB カード）、
  セーブ導入、kaiHEN 起動（FS レース 4 回失敗→本体再起動→5 回目成功、日本国内モデル＋日本語カートリッジ）。
- **配置経路の切替（1.9.0）**: 実機再テスト待ち。SD 経由の一括配置、「exFATファイル」での配置、「アプリ」/「exFAT」の案内表示は未検証です。
- **ソフトの実機導入（「アプリ」ページ FTP）**: **NOT TESTED**。実機の `ounceshell` FTP への接続・`sdcard/switch` への書き込みは行っていません。
  FTP のポート（1337）・認証（anonymous / 空）・`sdcard/switch` の見え方（FTP のルート位置）は**未確認**です。
  検証はローカルのモック FTP サーバーに対するプロトコルテストまでです。
- **実リリースからの `.nro` 取得**: 未検証（アプリからの HTTP 取得・zip 展開は実行していません）。
- **exFAT 有効化（「exFAT」ページ）**: SD 経由の配置と本体側 [A] 実行は実機で成功確認済み（2026-12-10、再起動後に microSD Express 認識）。
  FTP 経由のインストーラー送信は未検証です。
- **90DNS の IP アドレス**: 広く公開されている値を初期表示しています。**必ず配布元の最新値を確認してください。**
- **OS 言語の自動判定**: 日本語 Windows での実測は未実施（判定ロジックは単体テスト済み）。
- **画面スケーリング**: レイアウトは固定寸法（1000×770）で、Windows の表示スケール 125 / 150% での見た目は未確認です。

また、GitHub API のレート制限（未認証）に当たった場合はフォールバック URL を使用します。

---

## クレジット

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)（SeanHeuc）— ESP32 インストーラーとオートローダーセーブ。ライセンス表記は `third_party/Civ-Autoloader/` に同梱。
- kaiHEN（SeanHeuc fork を使用）— 本体側の HEN。
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)（JmpCallPoo）— exFAT インストーラー（nx2-exfat-installer.nro）の配布元。
- CivSwitch / CivSwitchFS（Gezine）— 元の仕組み。

## ライセンス

GPL-2.0。[LICENSE](LICENSE) を参照してください。

本ツールは上記プロジェクトの公式ツールではありません。

## 免責

本ツールは教育・研究目的の補助ツールです。利用によって生じたいかなる損害についても、作者は責任を負いません。
任天堂および各権利者の商標・著作権を侵害する意図はありません。ゲームソフトの複製物の入手・配布を助長する機能はありません。

