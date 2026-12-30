# CivSetupWizard - ESP32

English | [日本語](README.ja.md) | [Español](README.es.md) | [中文](README.zh.md) | [Português](README.pt.md) | [한국어](README.ko.md)

**Version v1.1.1**

CivSetupWizard - ESP32 is a Windows setup wizard for installing kaiHEN on a
Switch 2 (FW 23.0.1) using Civ VII. An ESP32-S3 board and a microSD card are
required. This is not a PC-only tool.

> The ESP32 joins the Civ VII wireless lobby and installs the autoloader save.

It walks you through: flashing Civ-Autoloader to an
ESP32-S3 N16R8 over COM, console settings, SD card preparation, installing the
autoloader save (the ESP32 joins the Civ VII wireless lobby — no keyboard
typing, so JIS/US layout and Japan-only models do not matter), installing
homebrew software (.nro), and optional exFAT activation.

- OS: Windows 10 / 11 (64-bit)
- UI language: **Japanese / English / Español / 中文 / Português / 한국어** (auto-detected from your
  Windows display language, switchable in the app)

## Screenshots

<img src="docs/screenshots/en-1.png" alt="Read me" width="49%"> <img src="docs/screenshots/en-3.png" alt="Flash" width="49%">

<img src="docs/screenshots/en-5.png" alt="SD card" width="49%"> <img src="docs/screenshots/en-10.png" alt="Express" width="49%">

## ⚠️ Read this first

- **Nintendo Switch 2 system version 23.0.1 only.** It will not work on other versions.
- Modding your console may violate Nintendo's terms of service. **Your console
  or account may be banned.**
- **Keep the Switch offline** during and after the process (no eShop, online
  play, or system updates).
- **Everything is at your own risk.** The author is not responsible for damage
  or data loss.
- This tool **does not create its own exploit or payload**. It flashes the
  official [SeanHeuc/Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)
  ESP32 package. The version list on the first page is fetched from GitHub,
  newest first, and the newest combination is always selected automatically
  (you can change it for that run; the choice is not saved, so the next launch
  selects the newest again). The first page also shows the combination you
  installed last time. Downloads are verified with the GitHub API SHA-256
  digest and the zip's `SHA256SUMS`. The firmware is not bundled (its ESP32 LDN
  transport is GPL-3.0-only/AGPL-3.0; license texts are in
  `third_party/Civ-Autoloader/`). Manual package selection also works.
- The Install page **overwrites the current user's Civ VII save** with no automatic
  backup. Use a separate user with no progress. Deleting the save restores the
  console, and reinstalling works any number of times.
- **kaiHEN is not bundled**, but the wizard downloads the version you chose
  (official ouncebrew and SeanHeuc/kaihen fork releases are merged, newest
  first; verified with the GitHub API SHA-256 digest) and installs it to a
  removable SD card. An existing `kaihen/` folder is moved aside with a
  timestamp; system/network drives are blocked. FAT32 formatting is available
  on the SD preparation page, with explicit confirmation (it erases the whole card).
- **prod.keys must be your own** (dumped from your Switch 1). Only the four
  LDN keys are read and written to the ESP32 keys partition; key values never
  appear on screen, in logs, or in files — but they are **stored in plaintext
  on the ESP32**. Fully erase the board before giving it away.
- No piracy, game-backup, NAND-dump, or ticket features.
- The exFAT installer is not bundled, redistributed, or auto-downloaded.
  Download the
  [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  GBAtemp attachment yourself, extract it, and select
  `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro` as a file from
  that folder in the wizard. Nintendo firmware and prod.keys are never bundled,
  downloaded, or decrypted by this tool.
- **Verified on real hardware (2026-12-09/10, developer's Switch 2 / 23.0.1):**
  ESP32 flashing, SD preparation (including FAT32 format), save install,
  kaiHEN boot (FS race failed 4 times → console reboot → success on the 5th
  try; Civ-Autoloader is beta and the success rate is low), and exFAT
  activation via the SD route.

## What you need (by purpose)

Anything not marked "auto-download" you must prepare yourself. prod.keys and
Switch 1/2 firmware are never bundled or auto-downloaded.

**1. ESP32 flashing (Flash page)**

- Windows PC (yours)
- ESP32-S3 **N16R8** board (16MB flash / 8MB OPI PSRAM) and a data USB cable (yours)
- prod.keys (yours, dumped from your Switch 1; also used for exFAT below)
- Official Civ-Autoloader ESP32 package zip (auto-download, or select manually)

**2. SD / kaiHEN install (SD preparation and Install pages)**

- Switch 2 on system version 23.0.1 (yours)
- Civ VII cartridge (Switch 1 version, physical 1.0.0) (yours)
- microSD card (yours; a regular FAT32 microSD if exFAT is not yet enabled)
- kaiHEN (auto-download; installed to the SD card on the SD preparation page)

**3. exFAT activation (optional; placed on the exFAT files page, run on the exFAT page)**

- `nx2-exfat-installer.nro` from AIO NX2 Local Updater v1.0.1
  (provide yourself from your downloaded AIO folder — never bundled/redistributed/auto-downloaded)
- prod.keys (yours, same as above)
- Switch 1 firmware dump `nx1_fw/` (yours; not bundled or auto-downloaded)
- Switch 2 firmware 23.0.1 `firmwares/NX2_23_0_1/` (yours, as files;
  not bundled or auto-downloaded)
- microSD Express card (yours)

| Download | File | Needs |
| --- | --- | --- |
| Lightweight | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip` (~0.6 MB) | .NET 8 Desktop Runtime |
| Self-contained | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip` (~63 MB) | nothing |

Both zips include `third_party/Civ-Autoloader/` (license and third-party
notices). Neither contains firmware or kaiHEN.

## Usage

Unzip and run `CivSetupWizard.exe`. On page 1 you pick a course — a full
setup, or Express re-placement only — plus the options that apply (ESP32
already flashed, exFAT activation on/off, SD card or FTP route). The
wizard then shows only the pages your course needs: 3–10 steps, numbered
on screen for your course, with no empty pass-through pages. Pages with
requirements show a bar at the top saying what is still missing. The
pages, in the order they can appear:

1. **Notice / course** — what the tool does, then the warnings; tick consent
   to proceed. For a full setup, this page also collects the course
   options: ESP32 already flashed (skips the Flash page), exFAT activation
   on/off, and the placement route — SD card or FTP (under the collapsed
   detail section). If kaiHEN is already installed and you only want to
   re-place it on an Express card, tick "Already installed — only re-place
   kaiHEN on the Express card" (enabled after consent) and Next jumps
   straight to the Express page.
2. **Prepare** — what you need, grouped by purpose (above).
3. **Flash** — pick the COM port (auto-detected), the official package
   (auto-download or manual), and prod.keys. A checklist shows anything
   missing. Flashing erases the used ranges, writes the images plus the key
   blob, and verifies MD5. Already-flashed boards can skip this step.
4. **Console settings** — auto-update OFF, error-report sending OFF, and 90DNS
   (only if the console has a Wi-Fi connection profile; if it has none, no DNS
   setting is needed). Includes an explanation of the ESP32's N-Hole offline
   access point.
5. **SD preparation** — downloads kaiHEN and installs it to the SD card
   (FAT32 format available with explicit confirmation). How homebrew
   software and the exFAT files are placed follows the route chosen on
   page 1: **SD card route** (default, recommended — the apps you pick in
   the picker dialog (search / category filter / select all) are placed
   together with kaiHEN here, and the exFAT files are placed next on the
   exFAT files page) or **FTP route** (apps and exFAT files are sent
   later, on the Apps and exFAT pages; requires console and PC on the
   N-Hole AP, or home LAN with 90DNS).
6. **exFAT files (optional)** — SD route: choose **"Enable exFAT activation"** at the top
   to place the exFAT installer and its files/folders (`prod.keys` /
   `nx1_fw/` / `firmwares/NX2_23_0_1/`) on the SD card. Each item is a
   label + path + **Browse…** row (pick the installer manually from your
   downloaded AIO folder; it is never auto-downloaded). The page checks the
   card itself and shows **○** (present) / **×** (missing) per item, before
   and after placing; selecting a file alone does not place it — press the
   place button. Choose "Don't activate / console already has exFAT enabled" to grey the
   page out and continue without placing (on an already-enabled console,
   re-place on the Express page). The drive picked on the SD preparation
   page is carried over here. FTP route: same two choices at the top;
   guidance only here, selection and sending happen on the exFAT page.
7. **Install** — insert the prepared SD card (a regular microSD shows a
   "microSD Express only" warning; that is not a fault — press HOME to close
   it, and do not format the card in the console). Keep the console offline
   (Wi-Fi radio on, but do not join your home Wi-Fi), open Civ VII →
   Multiplayer → Wireless → Create Game → host the lobby. Civ VII runs very
   slowly offline; that is normal. Check that "N-Hole" appears in a phone/PC
   Wi-Fi list (if not, replug USB or press RST), then press the ESP32 BOOT
   button once. When the console shows `Install finished`, fully close Civ
   VII, restart it, and choose Load Game to boot kaiHEN. A red `Failed` /
   `STATE IS SAFE TO RESTART` screen is not a fault: fully close Civ VII,
   restart, and Load Game again (it can take several tries; rebooting the
   console helps). On the SD route you may unplug the ESP32 after
   `Install finished`; on the FTP/N-Hole route keep it powered until sending
   is done.
8. **Apps** (FTP route only) — pick software from the list (auto-refreshed
   when the SD preparation or Express page opens; here manual refresh
   only; listing uses only the PC's internet, no Switch IP needed) and
   send it to `sdcard/switch` via ounceshell's FTP (IP entered manually).
   On the SD route this page does not appear; apps are placed on the SD
   preparation page instead.
9. **exFAT (optional)** — SD route: shows what was placed and the on-console
   steps. FTP route: sends the installer and files/folders together.
   On the console: enable airplane mode, launch nx2-exfat-installer from
   hbmenu, then choose in this order:
   1. In **Available actions**, press **[A] Install exFAT / Firmware from SD
      (100% offline)** (do not choose [X] LAN).
   2. When it asks **"Transfer OK! Apply now via the official updater?"**,
      press **[A] Confirm** (not [B] Cancel).
   3. When you see **"SUCCESS! BootImagePackageExFat flashed... Reboot
      Switch 2 to enable exFAT!"**, press **[+] Exit** and reboot the
      console. Do not press [A] again when the menu returns (it shows a red
      `Receive failed` error and is confusing).
   After rebooting, check offline that the microSD Express card is recognised.
   **Note**: after enabling exFAT, when switching to the microSD Express
   card, copy the ENTIRE contents of the microSD used for setup (`kaihen/`,
   `switch/`, `hbmenu.nro`, everything) to the Express card — if it is empty,
   kaiHEN will not boot. Civ VII can also take a while from launch until the
   menu responds; that is normal, and airplane mode can make it a bit faster.
10. **Express (optional)** — after enabling exFAT, re-place just the kaiHEN set
    and your chosen apps onto the microSD Express card (exFAT, no
    formatting) and verify the card contents (○/×). Apps are picked with the same
    picker dialog as on the SD preparation page (same list and selections,
    refreshed automatically when this page opens); picked apps are placed
    together in the same re-place action. An empty Express
    card cannot boot kaiHEN; copying the whole setup microSD by hand
    works too.
11. **Done** — how to boot from now on (Civ VII → Load Game → kaiHEN → hold R
   on a game for hbmenu; delete the save to undo).

### Language and settings

- The UI language is auto-detected from Windows (Japanese / Spanish /
  Chinese / Portuguese / Korean, otherwise English) and can be switched with
  the language dropdown in the header.
- Settings and cache live in `%APPDATA%\CivSetupWizard\`
  (`settings.json` — language, prod.keys path only, placement route;
  `cache\` — downloaded packages). Deleting them does not affect the console
  or a flashed board.

## Build

```bash
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

## Credits

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader) (SeanHeuc) —
  ESP32 installer and autoloader save. License notices are in
  `third_party/Civ-Autoloader/`.
- kaiHEN (SeanHeuc fork) — the on-console HEN.
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  (JmpCallPoo) — source of the exFAT installer (nx2-exfat-installer.nro).
- CivSwitch / CivSwitchFS (Gezine) — the original mechanism this builds on.

## License

GPL-2.0. See [LICENSE](LICENSE).

This tool is not an official tool of any of the above projects.

## Disclaimer

This is an auxiliary tool for educational/research purposes. The author is not
responsible for any damage caused by its use. No infringement of Nintendo's or
any rights holder's trademarks or copyrights is intended, and it contains no
feature to obtain or distribute copies of games.
