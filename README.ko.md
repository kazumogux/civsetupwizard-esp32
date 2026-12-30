# CivSetupWizard - ESP32

[English](README.md) | [日本語](README.ja.md) | [Español](README.es.md) | [中文](README.zh.md) | [Português](README.pt.md) | 한국어

**버전 v1.1.1**

CivSetupWizard - ESP32는 Civ VII를 사용해 Switch 2(FW 23.0.1)에 kaiHEN을
설치하기 위한 Windows 설정 마법사입니다. ESP32-S3 보드와 microSD 카드가
필요합니다. PC만으로 되는 도구가 아닙니다.

> ESP32가 Civ VII 무선 로비에 참가해 오토로더 세이브를 설치합니다.

COM으로 ESP32-S3 N16R8에 Civ-Autoloader 쓰기, 본체 설정, SD 카드 준비,
오토로더 세이브 설치(ESP32가 Civ VII 무선 로비에 참가하므로 키보드 입력이
필요 없고 JIS/US 배열과 일본 전용 모델도 상관없음), 홈브루 소프트웨어(.nro)
설치, 선택 사항인 exFAT 활성화까지 안내합니다.

- OS: Windows 10 / 11 (64비트)
- UI 언어: **日本語 / English / Español / 中文 / Português / 한국어** (Windows
  표시 언어에서 자동 감지, 앱에서 전환 가능)

## 스크린샷

<img src="docs/screenshots/ko-1.png" alt="1 먼저 읽기" width="49%"> <img src="docs/screenshots/ko-3.png" alt="3 쓰기" width="49%">

<img src="docs/screenshots/ko-5.png" alt="5 SD 카드" width="49%"> <img src="docs/screenshots/ko-10.png" alt="10 Express" width="49%">

## ⚠️ 먼저 읽어 주세요

- **Nintendo Switch 2 시스템 버전 23.0.1 전용입니다.** 다른 버전에서는
  작동하지 않습니다.
- 본체를 개조하면 Nintendo의 이용 약관을 위반할 수 있습니다. **본체나
  계정이 차단될 수 있습니다.**
- 과정 중과 이후에는 **Switch를 오프라인으로 유지하세요** (e숍, 온라인
  플레이, 시스템 업데이트 금지).
- **모든 것은 본인 책임입니다.** 작성자는 손상이나 데이터 손실에 책임지지
  않습니다.
- 이 도구는 **자체 익스플로잇이나 페이로드를 만들지 않습니다**. 공식
  [SeanHeuc/Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)
  ESP32 패키지를 씁니다. 첫 페이지의 버전 목록은 GitHub에서 최신순으로
  가져오며, 항상 최신 조합이 자동으로 선택됩니다(그때만 수동으로 바꿀 수
  있지만 저장되지 않아 다음 실행 때는 다시 최신으로 돌아갑니다). 첫
  페이지에는 지난번에 설치한 버전도 표시됩니다. 다운로드는 GitHub API의 SHA-256 digest와 zip의
  `SHA256SUMS`로 검증합니다. 펌웨어는 포함되어 있지 않습니다(그 ESP32
  LDN 전송은 GPL-3.0-only/AGPL-3.0이며, 라이선스 문서는
  `third_party/Civ-Autoloader/`에 있습니다). 패키지를 수동으로 선택할 수도
  있습니다.
- 설치 페이지는 자동 백업 없이 **현재 사용자의 Civ VII 세이브를 덮어씁니다**.
  진행 데이터가 없는 별도 사용자를 사용하세요. 세이브를 삭제하면 본체가
  복원되며, 다시 설치하는 것도 몇 번이든 가능합니다.
- **kaiHEN은 포함되어 있지 않지만**, 마법사가 선택한 버전(공식 ouncebrew와
  SeanHeuc/kaihen 포크 릴리스를 최신순으로 섞어 표시; GitHub API의 SHA-256
  digest로 검증)을 내려받아 이동식 SD 카드에 설치합니다.
  기존 `kaihen/` 폴더는 타임스탬프를 붙여 옆으로 옮기며, 시스템/네트워크
  드라이브는 차단됩니다. SD 준비 페이지에서 명시적 확인 후 FAT32 포맷을 사용할 수
  있습니다(카드 전체를 지웁니다).
- **prod.keys는 본인의 것이어야 합니다** (본인의 Switch 1에서 덤프). 네 개의
  LDN 키만 읽어 ESP32 키 파티션에 쓰며, 키 값은 화면, 로그, 파일에 절대
  나타나지 않습니다. 다만 **ESP32에는 평문으로 저장됩니다**. 보드를 누구에게든
  주기 전에 완전히 지우세요.
- 불법 복제, 게임 백업, NAND 덤프, 티켓 기능은 없습니다.
- exFAT 설치 프로그램은 포함, 재배포, 자동 다운로드되지 않습니다.
  [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  GBAtemp 첨부 파일을 직접 내려받아 압축을 풀고, 마법사에서 그 폴더의
  `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro`를 파일로
  선택하세요. Nintendo 펌웨어와 prod.keys는 이 도구가 절대 포함, 다운로드,
  복호화하지 않습니다.
- **실제 하드웨어에서 검증됨 (2026-12-09/10, 개발자의 Switch 2 / 23.0.1):**
  ESP32 쓰기, SD 준비(FAT32 포맷 포함), 세이브 설치, kaiHEN 부팅(FS 레이스
  4번 실패 → 본체 재부팅 → 5번째 시도에서 성공; Civ-Autoloader는 베타이며
  성공률이 낮음), SD 방식으로 exFAT 활성화.

## 필요한 것 (용도별)

"자동 다운로드"로 표시되지 않은 것은 직접 준비해야 합니다. prod.keys와
Switch 1/2 펌웨어는 절대 포함되거나 자동으로 다운로드되지 않습니다.

**1. ESP32 쓰기 (쓰기 페이지)**

- Windows PC (직접 준비)
- ESP32-S3 **N16R8** 보드(플래시 16MB / OPI PSRAM 8MB)와 데이터 USB 케이블
  (직접 준비)
- prod.keys (직접 준비, 본인의 Switch 1에서 덤프; 아래 exFAT에도 사용)
- 공식 Civ-Autoloader ESP32 패키지 zip (자동 다운로드, 또는 수동 선택)

**2. SD / kaiHEN 설치 (SD 준비와 설치 페이지)**

- 시스템 버전 23.0.1인 Switch 2 (직접 준비)
- Civ VII 카트리지 (Switch 1 버전, 패키지 1.0.0) (직접 준비)
- microSD 카드 (직접 준비; exFAT가 아직 활성화되지 않았다면 일반 FAT32 microSD)
- kaiHEN (자동 다운로드; SD 준비 페이지에서 SD 카드에 설치)

**3. exFAT 활성화 (선택; exFAT 파일 페이지에서 배치, exFAT 페이지에서 실행)**

- AIO NX2 Local Updater v1.0.1의 `nx2-exfat-installer.nro`
  (내려받은 AIO 폴더에서 직접 준비 — 절대 포함/재배포/자동 다운로드되지 않음)
- prod.keys (직접 준비, 위와 동일)
- Switch 1 펌웨어 덤프 `nx1_fw/` (직접 준비; 포함되거나 자동으로
  다운로드되지 않음)
- Switch 2 펌웨어 23.0.1 `firmwares/NX2_23_0_1/` (직접 준비, 파일 형태;
  포함되거나 자동으로 다운로드되지 않음)
- microSD Express 카드 (직접 준비)

| 다운로드 | 파일 | 필요 사항 |
| --- | --- | --- |
| 경량 | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip` (~0.6 MB) | .NET 8 Desktop Runtime |
| 자체 포함 | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip` (~63 MB) | 없음 |

두 zip 모두 `third_party/Civ-Autoloader/`(라이선스와 서드파티 고지)를
포함합니다. 어느 쪽에도 펌웨어나 kaiHEN은 들어 있지 않습니다.

## 사용법

압축을 풀고 `CivSetupWizard.exe`를 실행하세요. 첫 페이지에서 코스를
고릅니다 — 전체 설치, 또는 Express 재배치만 — 그리고 적용되는 옵션
(ESP32 쓰기 완료, exFAT 활성화 여부, SD 카드 또는 FTP 방식)을 지정합니다.
그러면 마법사는 코스에 필요한 페이지만 3~10단계로 표시하고, 화면의
번호도 코스에 맞게 매겨지며, 빈 통과 페이지는 없습니다. 조건이 있는
페이지에서는 무엇이 부족한지가 상단 바에 항상 표시됩니다. 전체 페이지를
나타나는 순서대로 나열하면 다음과 같습니다:

1. **주의 사항 (코스 선택)** — 도구가 하는 일과 경고. 동의에 체크해야 진행할 수
   있습니다. 전체 설치의 경우, 이 페이지에서 코스 옵션도 고릅니다: ESP32
   쓰기 완료(쓰기 페이지를 건너뜀), exFAT 활성화 여부, 배치 방식 — SD 카드
   또는 FTP(접힌 상세 안에 있음). 이미 설치했고 Express 카드에 kaiHEN만
   다시 배치하려면, 동의 후 활성화되는 "설치 완료 — Express 카드에 kaiHEN만
   다시 배치"에 체크하세요. 다음을 누르면 Express 페이지로 바로 이동합니다.
2. **준비** — 필요한 것을 용도별로 정리한 것(위).
3. **쓰기** — COM 포트(자동 감지), 공식 패키지(자동 다운로드 또는 수동),
   prod.keys를 고릅니다. 체크리스트에 누락된 것이 표시됩니다. 쓰기는 사용
   영역을 지우고 이미지와 키 블록을 쓴 뒤 MD5를 검증합니다. 이미 쓴 보드는
   이 단계를 건너뛸 수 있습니다.
4. **본체 설정** — 자동 업데이트 끄기, 오류 정보 전송 끄기, 90DNS(본체에
   Wi-Fi 연결 프로필이 있을 때만; 없으면 DNS 설정이 필요 없음). ESP32의
   N-Hole 오프라인 액세스 포인트에 대한 설명도 포함됩니다.
5. **SD 준비** — kaiHEN을 내려받아 SD 카드에 설치합니다(명시적 확인 후
   FAT32 포맷 가능). 홈브루 소프트웨어와 exFAT 파일의 배치는 첫 페이지에서
   고른 방식을 따릅니다: **SD 카드 방식**(기본값, 권장 — 선택 대화상자
   (검색 / 카테고리 필터 / 전체 선택)에서 고른 소프트웨어는 여기서 kaiHEN과
   함께 배치되고, exFAT 파일은 다음인 exFAT 파일 페이지에서 배치) 또는
   **FTP 방식**(앱과 exFAT 파일을 나중에 앱 페이지와 exFAT 페이지에서 전송;
   본체와 PC가 N-Hole AP에 있거나 90DNS를 설정한 집 LAN에 있어야 함).
6. **exFAT 파일 (선택)** — SD 방식: 위쪽에서 **"exFAT 활성화하기"**를
   선택해 exFAT 설치 프로그램과 그 파일/폴더(`prod.keys` / `nx1_fw/` /
   `firmwares/NX2_23_0_1/`)를 SD 카드에 배치합니다. 각 항목은 라벨 + 경로 +
   **찾아보기…** 행입니다(내려받은 AIO 폴더에서 설치 프로그램을 수동으로
   고르세요. 절대 자동으로 다운로드되지 않습니다). 이 페이지는 카드 자체를
   확인해 배치 전후로 항목마다 **○**(있음) / **×**(없음)를 표시합니다.
   파일을 선택만 해서는 배치되지 않으니 배치 버튼을 누르세요. "활성화하지 않음／본체는 이미 exFAT 활성화됨"을 선택하면 페이지가
   비활성화되고 배치 없이 그대로 계속할 수 있습니다(이미 활성화된 본체는
   Express 페이지에서 다시 배치). SD 준비 페이지에서 고른 드라이브가 이
   페이지로 이어집니다. FTP 방식: 위쪽 두 선택지는 같으며, 여기서는
   안내만 하고 선택과 전송은 exFAT 페이지에서 합니다.
7. **설치** — 준비한 SD 카드를 넣으세요(일반 microSD는 "microSD Express
   전용" 경고를 표시합니다. 고장이 아니므로 HOME을 눌러 닫고, 본체에서
   카드를 포맷하지 마세요). 본체를 오프라인으로 유지하고(Wi-Fi 라디오는
   켜되 집 Wi-Fi에는 참가하지 않음), Civ VII → 멀티플레이 → 무선 → 게임
   만들기를 열어 로비를 호스팅하세요. Civ VII는 오프라인에서 매우 느리게
   실행되며 정상입니다. 휴대전화/PC Wi-Fi 목록에 "N-Hole"이 나타나는지
   확인한 뒤(나타나지 않으면 USB를 다시 꽂거나 RST를 누르세요) ESP32 BOOT
   버튼을 한 번 누르세요. 본체에 `Install finished`가 표시되면 Civ VII를
   완전히 닫고 다시 시작해 Load Game을 골라 kaiHEN을 부팅하세요. 빨간
   `Failed` / `STATE IS SAFE TO RESTART` 화면은 고장이 아닙니다. Civ VII를
   완전히 닫고 다시 시작해 Load Game을 다시 하세요(여러 번 시도해야 할 수
   있으며, 본체를 재부팅하면 도움이 됩니다). SD 방식에서는
   `Install finished` 후 ESP32를 뽑아도 됩니다. FTP/N-Hole 방식에서는
   전송이 끝날 때까지 전원을 유지하세요.
8. **앱** (FTP 방식만) — 목록에서 소프트웨어를 고르고("SD 준비"나 "Express"
   페이지를 열 때 자동으로 새로고침되며, 여기서는 수동 새로고침만 가능;
   목록 조회는 PC의 인터넷만 사용하므로 Switch IP가 필요 없음)
   ounceshell의 FTP로 `sdcard/switch`에 전송합니다(IP는 수동 입력). SD
   방식에서는 이 페이지가 나타나지 않고, 앱은 SD 준비 페이지에서 배치됩니다.
9. **exFAT (선택)** — SD 방식: 배치된 것과 본체에서의 단계를 표시합니다.
   FTP 방식: 설치 프로그램과 파일/폴더를 함께 전송합니다.
   본체에서: 비행기 모드를 켜고 hbmenu에서 nx2-exfat-installer를 실행한 뒤
   이 순서로 고르세요:
   1. **Available actions**에서 **[A] Install exFAT / Firmware from SD
      (100% offline)**를 누르세요([X] LAN을 고르지 마세요).
   2. **"Transfer OK! Apply now via the official updater?"**라고 물으면
      **[A] Confirm**을 누르세요([B] Cancel이 아닙니다).
   3. **"SUCCESS! BootImagePackageExFat flashed... Reboot Switch 2 to
      enable exFAT!"**가 보이면 **[+] Exit**를 누르고 본체를 재부팅하세요.
      메뉴로 돌아왔을 때 [A]를 다시 누르지 마세요(빨간 `Receive failed`
      오류가 표시되어 혼란스럽습니다).
   재부팅 후 오프라인에서 microSD Express 카드가 인식되는지 확인하세요.
   **주의**: exFAT 활성화 후 microSD Express 카드로 바꿀 때는, 설치에 사용한
   microSD의 내용 전체(`kaihen/`, `switch/`, `hbmenu.nro` 등 전부)를 Express 카드로
   복사하세요. 카드가 비어 있으면 kaiHEN이 부팅되지 않습니다. 또한 Civ VII는 실행 후
   메뉴를 조작할 수 있을 때까지 시간이 걸릴 수 있으며 정상입니다(비행기 모드에서 조금 빨라질 수 있습니다).
10. **Express(선택)** — exFAT 활성화 후 kaiHEN 세트와 선택한 앱만 microSD Express 카드(exFAT, 포맷 없음)에 다시 배치하고 카드 내용을 ○/×로 확인합니다. 앱은 SD 준비 페이지와 같은 선택 대화상자(같은 목록·같은 선택, 열 때 자동 새로고침)에서 고르며, 고른 앱도 같은 재배치로 함께 들어갑니다. Express 카드가 비어 있으면 kaiHEN을 실행할 수 없습니다(설치 microSD 내용을 통째로 수동 복사해도 됩니다).
11. **완료** — 앞으로의 부팅 방법(Civ VII → Load Game → kaiHEN → 게임을
    열 때 R을 눌러 hbmenu; 되돌리려면 세이브 삭제).

### 언어와 설정

- UI 언어는 Windows에서 자동 감지되며(일본어 / 스페인어 / 중국어 /
  포르투갈어 / 한국어, 그 외에는 영어) 헤더의 언어 드롭다운에서 전환할 수
  있습니다.
- 설정과 캐시는 `%APPDATA%\CivSetupWizard\`에 있습니다
  (`settings.json` — 언어, prod.keys 경로만, 배치 방식;
  `cache\` — 내려받은 패키지). 삭제해도 본체나 쓴 보드에는 영향이 없습니다.

## 빌드

```bash
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

## 크레딧

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader) (SeanHeuc) —
  ESP32 설치 프로그램과 오토로더 세이브. 라이선스 고지는
  `third_party/Civ-Autoloader/`에 있습니다.
- kaiHEN (SeanHeuc 포크) — 본체에서 실행되는 HEN.
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  (JmpCallPoo) — exFAT 설치 프로그램(nx2-exfat-installer.nro)의 출처.
- CivSwitch / CivSwitchFS (Gezine) — 이 도구가 기반하는 원래 메커니즘.

## 라이선스

GPL-2.0. [LICENSE](LICENSE)를 보세요.

이 도구는 위 프로젝트 어느 것의 공식 도구도 아닙니다.

## 면책 조항

이것은 교육/연구 목적의 보조 도구입니다. 작성자는 사용으로 인한 어떤 손상에도
책임지지 않습니다. Nintendo나 다른 권리자의 상표나 저작권을 침해할 의도는
없으며, 게임 사본을 얻거나 배포하는 기능은 포함되어 있지 않습니다.
