# Civ-Autoloader ESP32 LDN 方式への置き換え設計（v1.7.0）

状態: 実装済み・**実機未検証（NOT TESTED）**。2026-12-09、かずま承認。

## 目的と決定事項

- 旧方式（ESP32-S3 キーボード入力ファーム US/JIS + CivSwitchFS ブリッジを PC から
  :9026 へ送信して S6 でセーブ書き込み）を、SeanHeuc/Civ-Autoloader
  **v1.7.0-beta** の ESP32 LDN 方式へ完全置き換えする。両対応にはしない。
- ESP32 が Civ VII のワイヤレスロビー（LDN）に参加し、UDP 9027 で
  オートローダーセーブを入れる。キーボード入力が無いため、JIS/US 配列・
  本体側キーボード設定・半角/全角まわりの案内はすべて削除する
  （日本国内限定モデルでも配列は無関係）。
- オートローダーセーブは本体設定で削除すれば何度でも再導入できる
  （FW 更新と違い一方向ではない）。実機テストはこの性質を使って繰り返す。
- kaiHEN 本体は同梱もダウンロードもしない（従来どおり）。
  SD カードへの kaiHEN ファイル配置は案内のみ。

## 上流仕様（v1.7.0-beta、flash_prebuilt.py で確認）

- 対象: ESP32-S3（上流パッケージは 4MB 以上のコンパクト配置。本ツールは従来どおり 16MB フラッシュのボードを必須とする）、Switch 2 FW 23.0.1、
  Civ VII 物理カートリッジ 1.0.0、kaiHEN 20261127.1 以上。
  SD に `kaihen/bin/bootstrap.bin`（旧配置 `kaihen/bootstrap.bin` も可）、`kaihen/bin/{hen,ro,game}/main`、`hbmenu.nro` 等が必要。
- イメージ配置:
  | offset | file |
  |---|---|
  | 0x000000 | bootloader.bin |
  | 0x008000 | partition-table.bin |
  | 0x010000 | Civ-Autoloader-esp32.bin |
  | 0x110000 | blob_tpl.bin |
  | 0x290000 | blob_apply.bin |
  | 0x390000 | keys blob（生成物、76 バイト） |
- フルチップ消去が既定（部分書き込みは古い blob が残り UDP インストーラが
  修復ループで止まる、と上流 docs/flashing.md に明記）。
- zip 内の検証ファイル名は `SHA256SUMS`（拡張子なし）。
- keys blob: `struct "<4sHH16s16s16s16s"` + CRC32(zlib)。
  magic `CIVK`、version 1、reserved 0、続けて
  `aes_kek_generation_source` / `aes_key_generation_source` /
  `master_key_00` / `master_key_12`（各 16 バイト）、末尾 CRC32（LE）で計 76 バイト。
  keys パーティションは 256 バイト。
- 実行手順: SD 準備 → Civ VII `MULTIPLAYER > WIRELESS > CREATE GAME >
  HOST LOBBY` → ESP32 電源（N-Hole AP として起動）→ BOOT を 1 回押す →
  本体に `Install finished` → Civ VII を完全終了 → 再起動 → `Load Game` →
  kaiHEN 起動。セーブは上書きされ、自動バックアップは無い（別ユーザー推奨）。

## ファームウェア入手方式（同梱しない）

- ユーザーが公式リリースの `Civ-Autoloader-esp32-*.zip`（または展開フォルダ）を
  選択する。理由: ESP32 LDN 転送部が GPL-3.0-only/AGPL-3.0 で、同梱配布すると
  対応ソース提供等の義務が発生する／リポジトリのバイナリ手動アップロード問題の回避。
- 検証: zip 内 `SHA256SUMS` と全必須イメージの SHA-256 照合、必須 5 イメージの
  存在、サイズ上限（zip 64MB / 各イメージ 16MB / 合計 32MB）、
  パストラバーサル（`../`、絶対パス、ドライブ文字）拒否、重複エントリ拒否。
  展開はメモリ上のみで、ディスクへは書かない。
- バージョン表示は zip ファイル名から抽出（例 `1.7.0-beta`）。
  展開フォルダ選択時はフォルダ名から抽出し、取れなければ「不明」と表示する。

## prod.keys 方針変更（重要）

- 旧方針「prod.keys の中身は読まない」は、LDN 参加に必要な 4 鍵だけを読む方針へ変更。
- ユーザー自身の prod.keys を選択させ、必要な鍵 4 つの**有無と長さだけ**を画面表示する。
  鍵の値は画面・ログ・例外メッセージ・ファイル・zip・テストフィクスチャに出さない。
- keys blob はメモリ上でのみ生成し、書き込み後にゼロ化する。ディスクに書かない。
- 鍵は ESP32 の keys パーティション内に保存される（平文）。ボードを他人に渡す場合は
  フル消去が必要、と画面と README に明記する。
- テストは合成ダミー値のみ使う。

## 画面構成（9 ステップ維持）

| # | 画面 | 内容 |
|---|---|---|
| S1 | 注意事項 | 新方式の説明、beta・セーブ上書き・鍵保存・未検証の警告、同意 |
| S2 | 準備 | ボード、公式 zip、prod.keys、SD（kaiHEN ファイル）、Civ VII カート |
| S3 | 書き込み | COM 選択、zip/フォルダ選択、prod.keys 選択、検証、全領域消去＋複数イメージ＋keys blob 書き込み、MD5 照合 |
| S4 | 本体設定 | 90DNS・自動更新 OFF・エラー送信 OFF（従来どおり。キーボード設定は無し） |
| S5 | SD 準備 | kaiHEN ファイル配置の確認チェックリスト（旧: 接続/IP 取得） |
| S6 | オートローダー | ロビー作成 → BOOT 押し → Install finished → 再起動 Load Game → kaiHEN 起動、のガイド＋確認チェック（旧: ブリッジ送信） |
| S7 | アプリ | FTP 接続先 IP は手入力（旧: S5 引き継ぎ） |
| S8 | exFAT | 同上。IP 手入力で完結 |
| S9 | 完了 | 以後の起動方法（Load Game → kaiHEN、R 押し hbmenu） |

- S5/S6 の確認チェックは自己申告。進捗の自動検出はしない（ESP32 の状態は
  PC から見えないため）。S6 は「飛ばす」も可（S7/S8 は IP 手入力で独立）。

## 削除するもの

- BridgeSeed 一式（Core/BridgeSeed、Services/BridgeSeedResources、
  Resources/BridgeSeed の persist-bootstrap.js / save-template.bin / ライセンス）
- 旧キーボードファーム同梱（third_party/firmware、BundledFirmware、
  FirmwareImageSource、US/JIS 選択、csproj の firmware 同梱）
- 旧接続テスト（CartridgePage の IP:ポート入力と EndpointProbe、
  KaihenPage のブリッジ送信 UI）
- third_party/BridgeSeed-source-1.3.2.zip
- 関連する文字列（s3.layout.*、bs.*、旧 s5/s6 文言）とテスト

## ライセンス

- Civ-Autoloader 本体 MIT、ESP32 LDN 転送 GPL-3.0-only/AGPL-3.0、
  JS ペイロード MIT、ESP-IDF Apache-2.0。
- 本ツールはファームウェアを同梱しないため、配布物に GPL/AGPL コードは含まれない。
  ただし出典明示のため `third_party/Civ-Autoloader/` に上流 v1.7.0-beta の
  LICENSE-MIT / LICENSE-AGPL-3.0 / LICENSE-APACHE-2.0 / THIRD_PARTY_NOTICES を
  同梱し、exe の隣にも配置する。出典 URL とバージョンを README に固定記載する。

## 書き込み実装

- 既存 Esp32BootloaderClient（ROM コマンド、チップ判定 S3/16MB）を拡張:
  - `WriteImage(image, offset, progress, ct)`: 任意オフセット書き込み。
  - `EraseRange(offset, size, ct)`: esptool ROM 準拠（FLASH_BEGIN は
    消去サイズ=実サイズ、1KB ブロック。16KB はスタブ用で ROM が 0x05 拒否）。
    ギャップは範囲全体を 0xFF で書き込む。パーティション表より後ろの
    未使用末尾は参照されないため触らない（上流フル消去との差異）。
    実機での所要時間は未確認（1.8.2 で修正、再テスト待ち）。
  - 領域検証: オフセット整列、16MB 内、重なり検出（Core の純粋ロジック）。
  - MD5 照合はイメージごとに実施。keys blob の MD5 値はログに出さない。
- 進捗は全イメージ合計バイトに対する割合。

## 未検証点（NOT TESTED）

- ESP32-S3 実機への複数イメージ書き込み・使用範囲消去・keys blob 書き込み（1.8.2 修正後）。
- 国内版 Civ VII カートリッジ 1.0.0 での LDN 参加とセーブ導入成功率（beta）。
- N-Hole / BOOT 押し / Install finished の実機挙動、再起動 Load Game での kaiHEN 起動。
- Windows 実機での画面表示（S3 のファイル選択、S5/S6 チェックリスト）。
- S7/S8 の IP 手入力後の FTP（従来のモック FTP 失敗 10 件は環境要因で継続）。

## 実機テスト手順（最初にやること）

1. 公式リリースから `Civ-Autoloader-esp32-1.7.0-beta.zip` を取得する。
2. SD に kaiHEN（20261127.1 以上）の `sdcard/` 中身をコピーする。
3. ウィザード S3 で zip と自分の prod.keys を選び、ESP32-S3 N16R8 へ書き込む。
4. 進行データの無い別ユーザーで Civ VII を起動し、ワイヤレスロビーを開く。
5. ESP32 に電源を入れ（N-Hole AP）、BOOT を 1 回押す。
6. `Install finished` を確認し、Civ VII を完全終了 → 再起動 → Load Game。
7. kaiHEN が起動したら成功。戻すときは本体設定でそのユーザーの Civ VII
   セーブデータを削除する（何度でも再テスト可）。

## 1.8.0 追記: 自動ダウンロードと SD 配置

- 方針変更: kaiHEN 入手を自動化する（同梱はしない）。Civ-Autoloader zip / S2.nro /
  kaiHEN fork はすべて固定バージョン＋SHA-256 ピンで取得し、latest には追従しない。
  理由: 検証済みの組み合わせ（v1.7.0-beta × kaiHEN 20261219.1）を保ち、上流の
  差し替え・不整合で壊れないようにするため。更新はピンの書き換えで明示的に行う。
- SD 配置はリムーバブルのみ。固定/システムドライブはブロック、exFAT は有効化確認必須、
  フォーマットはしない。既存 `kaihen/` はタイムスタンプ付き退避、無関係ファイル不干渉、
  配置後に必須ファイル検証。手動経路も維持する。
