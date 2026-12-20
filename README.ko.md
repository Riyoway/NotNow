<p align="center">
  <img src="assets/notnow.gif" width="144" height="144" alt="NotNow — 손바닥의 일시 정지 기호가 눈을 깜빡이는 아이콘">
</p>

<h1 align="center">NotNow</h1>

<p align="center"><a href="README.md">English</a> · <a href="README.ja.md">日本語</a> · <strong>한국어</strong> · <a href="README.zh-CN.md">简体中文</a></p>

<p align="center"><strong>AI 에이전트도 언제 사용자를 방해하지 말아야 할지 알아야 합니다.</strong></p>

NotNow는 로컬 CLI와 도구 실행 전 훅, 영어로 작성된 [Agent Skill](skills/notnow/SKILL.md)로 구성됩니다. 브라우저 창 열기, 키보드 입력, 데스크톱 화면 캡처, 부하가 큰 빌드는 미루면서 코드 편집이나 가벼운 테스트는 계속할 수 있습니다.

예를 들어 전체 화면으로 게임을 하는 동안 지원되는 훅은 브라우저 창을 띄우는 Playwright 테스트를 차단하고, 해당 작업을 보류 목록에 기록한 뒤 창을 띄우지 않는 헤드리스 실행을 제안합니다. 게임이 끝나도 테스트는 자동으로 시작되지 않습니다. 재개 여부는 사용자가 결정합니다.

**Windows용** · [MIT 라이선스](LICENSE) · 실행 시 npm 의존성 없음 · 원격 측정 및 상주 서비스 없음

## Windows에서 시작하기

.NET Framework 4.8과 Windows 런타임 메타데이터가 설치된 64비트 Windows 10 또는 11, Node.js 20.10 이상이 필요합니다. Node.js 22에서 테스트했습니다. 지원되는 Windows에는 컴파일러가 포함되어 있습니다. 신뢰할 수 있는 저장소를 복제한 뒤 전역 설치 없이 CLI를 확인할 수 있습니다.

```powershell
git clone https://github.com/Riyoway/NotNow.git
cd NotNow
node .\bin\notnow.js help
node .\bin\notnow.js doctor
```

`notnow`를 PATH에서 실행하려면 npm 전역 설치 경로에 쓰기 권한이 있는 상태에서 같은 디렉터리에서 다음 명령을 실행하세요. npm에 게시되지 않은 로컬 패키지입니다. 훅이 이 폴더를 참조하는 동안에는 이동하거나 삭제하지 마세요.

```powershell
npm install --global .
notnow setup
notnow install --agents "codex,claude"
notnow doctor
```

* `setup`은 Windows 감지 프로그램을 로컬에서 컴파일하고 설정 파일이 없으면 생성합니다. Windows에서는 `install`도 감지 프로그램이 없을 때 준비합니다. 에이전트 연동에 관리자 권한은 필요하지 않습니다.
* `--agents`를 생략하면 감지된 모든 클라이언트가 선택됩니다. 먼저 `doctor`로 확인하세요. 프로필 디렉터리와 PATH의 명령 이름을 기준으로 판단하므로 삭제한 앱의 폴더가 남아 있으면 해당 앱도 감지될 수 있습니다.
* 클라이언트를 다시 시작하세요. Codex에서 `/hooks`를 열고 명령 두 개를 확인한 뒤 신뢰할 수 있으면 승인하세요. Claude Code에서도 훅을 검토하고 필요한 설정을 승인하세요. 설정 파일이 있어도 클라이언트의 지원 여부, 신뢰 설정, 권한에 따라 훅이 실행되지 않을 수 있습니다.
* 안전하게 확인하려면 `notnow dnd on --for 5m`을 실행하고 에이전트에게 `echo notnow-test --headed`만 실행하도록 요청하세요. 텍스트를 출력하는 명령이지만 플래그 때문에 브라우저 창을 여는 작업으로 분류됩니다. `notnow pending`에서 ID를 확인하고 `notnow cancel ID`, `notnow dnd off`를 차례로 실행하세요. 실제 화면을 조작하는 명령으로 테스트하지 마세요.
* 전역 설치를 하지 않았다면 `notnow` 대신 `node <absolute-path-to-bin/notnow.js>`를 사용하세요. Skill은 실행 파일이 PATH에 있다고 가정합니다. 출처를 확인하지 않은 `notnow`라는 이름의 레지스트리 패키지는 사용하지 마세요.

### Windows 알림 영역과 설정

`notnow gui`를 실행하면 설정 창이 열리고 Windows 시계 옆에 NotNow 아이콘이 나타납니다. 아이콘만 표시하려면 `notnow tray`를 실행하세요. 숨겨진 아이콘 메뉴에 있을 수 있습니다. 왼쪽 클릭으로 창을 열 수 있습니다. 창을 닫으면 설정 프로세스가 종료되고 현재 세션 동안 아이콘이 남습니다. 업데이트하거나 제거하기 전에 우클릭 메뉴에서 종료하거나 `notnow tray stop`을 실행하세요. 기본 Windows 설정에서는 트레이 종료 시 보호가 잠시 멈추고, 다시 시작하면 재개됩니다.

Windows에서 `notnow install`이 끝나면 GUI가 열리고 바탕 화면 바로 가기가 생기며 로그인 시 트레이가 시작됩니다. 톱니바퀴 **설정**에서 각각을 변경하고 트레이 종료 시 보호 동작을 선택할 수 있습니다. 이번에만 열지 않으려면 `--no-launch`, 연동만 설치하려면 `--no-desktop`을 사용하세요.

왼쪽 **업데이트**에서 GitHub와 비교하고 적용할 업데이트가 있을 때만 버튼을 표시합니다. 업데이트 후에는 앱을 다시 빌드하고 엽니다. **스킬 업데이트**는 NotNow가 관리하는 스킬에 적용되며 직접 수정한 파일을 보존합니다. 다른 관리 도구로 설치한 스킬은 해당 도구에서 업데이트하세요.

**프로세스 → 실행 중인 프로세스**에서 **게임 추가** 또는 **제외**를 누르면 즉시 저장됩니다. 추가한 프로세스는 **게임**에 실행 파일 이름으로 표시됩니다.

**감지 테스트** 또는 `notnow overlay`로 포커스 이동이나 감지 기록 저장 없이 실시간 감지를 표시합니다. 같은 버튼이나 `notnow overlay stop`으로 닫습니다.

* 왼쪽에서 보호 기능, 감지 모드와 언어(영어, 일본어, 한국어, 중국어 간체)를 선택하세요. 설정은 로컬에 저장됩니다.
* **게임**에서 Steam과 Epic 게임을 개별적으로 켜거나 끌 수 있습니다. 검색 중에는 검색 결과만 일괄 선택하거나 해제합니다. 아이콘이 없으면 첫 글자를 표시합니다.
* **프로세스**에서 이름을 입력하거나 .exe 파일 또는 현재 Windows 세션에서 실행 중인 프로세스를 선택해 게임으로 추가하거나 제외합니다. 실행 중인 목록은 앱 이름과 exe 이름으로 검색할 수 있으며, 사용할 수 있는 앱 아이콘을 표시합니다. 같은 이름의 모든 실행 파일에 적용됩니다. 제외한 프로세스와 끈 게임은 활성 창 감지 대상에서 빠집니다. 수동 보호 및 활성화된 미디어, 마이크, 최근 입력, 부하 규칙은 계속 적용됩니다.
* **최근 작업**에서 최근 50개 항목을 검토하고 보류하거나 보호 해제 후 한 번의 재시도를 승인할 수 있습니다. 외부 변경 사항은 새로 고침으로 반영하세요.

처음 실행할 때 Windows용 프로그램을 로컬에서 빌드합니다. 트레이는 클릭을 기다리며 활동 상태는 필요할 때만 확인합니다.

### 지원 클라이언트

| 클라이언트 | 실행 전 제어 | 대화에서 다시 확인 |
| --- | --- | --- |
| Codex CLI, Claude Code | PreToolUse로 거부. 실제 CLI와 모의 모델 응답으로 검증 | UserPromptSubmit에서 정보 추가 |
| Gemini CLI | BeforeTool로 거부. 프로토콜 테스트 완료 | BeforeAgent에서 정보 추가 |
| Cursor 버전 1 훅 | preToolUse로 거부. 프로토콜 테스트 완료 | 수동 |
| GitHub Copilot CLI | preToolUse로 거부. 프로토콜 테스트 완료 | 수동 |
| OpenCode, Cline, Windsurf, 구버전 Roo Code 및 기타 Skill 지원 클라이언트 | Skill을 통한 권고만 가능 | 수동 |

훅을 건너뛰는 클라이언트, 각종 편집기 확장, 같은 공급업체의 데스크톱 앱까지 보호된다고 보장할 수 없습니다. 설정 파일 위치, 대체 절차, WSL 설정은 [연동 가이드(영어)](docs/integrations.md)를 참고하세요.

### Windows용 Skill 설치

Windows에서 NotNow CLI를 설치한 후 아래 명령으로 에이전트별 훅 없이 공용 Skill을 설치하세요.

```powershell
notnow install --agents universal
```

npm은 Windows 이외의 운영 체제에 설치를 차단합니다. 플랫폼을 확인하는 NotNow 설치 경로를 사용하도록 외부 Skill 설치 도구의 기본 검색에서 제외합니다. WSL은 [Windows 감지 프로그램](docs/integrations.md#windows-and-wsl)과 연동할 수 있습니다.

## 게임 또는 전체 화면에서만 보호하기

업데이트 후 Windows에서 `notnow setup`을 실행해 감지 프로그램을 다시 빌드하세요. `notnow games`는 게임 이름 없이 Steam과 Epic 설치 폴더 수만 표시합니다. 모드를 하나 선택한 뒤 `notnow status`로 확인하세요.

| 명령 | 자동 보호 시작 조건 |
| --- | --- |
| `notnow mode game` | 인식된 게임이 활성 창일 때. 창 모드 포함 |
| `notnow mode fullscreen` | 활성 창이 모니터 전체를 덮을 때. 테두리 없는 전체 화면 포함 |
| `notnow mode game-or-fullscreen` | 위 조건 중 하나라도 충족할 때 |
| `notnow mode game-pointer` | 인식된 게임이 활성 창이고 마우스 포인터도 해당 창 위에 있을 때 |
| `notnow mode game-running` | 등록한 실행 파일 또는 인식된 Steam·Epic 게임이 현재 Windows 세션에서 실행 중일 때. 최소화 상태 포함 |
| `notnow mode all` | 실행 중인 게임, 미디어, 통화, 최근 입력을 모두 감지 |

선택한 모드는 저장됩니다. 수동 보호, 감지 실패 시 보호, 기본 30초의 해제 유예 시간은 계속 적용됩니다. 게임이 아닌 소프트웨어도 감지될 수 있습니다. 누락된 게임은 `games`에 실행 파일 이름을 추가하세요. 직접 등록한 항목만 확인하려면 `autoGames`를 false로 설정하세요.

## 자주 쓰는 명령

터미널에서는 요약을 표시합니다. 자세한 내용은 `notnow doctor --json`으로 확인하세요. 파이프와 리디렉션의 기본 형식은 JSON입니다. 요약을 유지하려면 `--text`를 사용하세요. 훅은 항상 JSON을 반환합니다. 터미널 색상을 끄려면 `--no-color` 또는 환경 변수 `NO_COLOR=1`을 사용하세요.

| 명령 | 기능 |
| --- | --- |
| `notnow status` | 보호 사유, 확인할 수 없는 신호, CPU/GPU 부하, 유휴 상태, 보호 해제 대기 상태 표시 |
| `notnow check browser --json` | 보류 목록에 추가하지 않고 허용 또는 보류 결정과 대안을 JSON으로 확인 |
| `notnow dnd on --reason streaming --for 2h` | 방송 중으로 설정해 2시간 동안 보호. 기간을 생략하면 수동 해제 시까지 유지 |
| `notnow dnd off` | 수동 보호 해제. 자동 감지는 계속 적용 |
| `notnow disable` / `notnow enable` | 도구 실행 제어 중지 또는 복원. 중지하면 훅이 보류한 작업의 제한도 해제 |
| `notnow pending` / `notnow pending --all` | 미완료 작업 확인. `--all`을 붙이면 종료한 항목도 포함 |
| `notnow config` | 설정 파일 경로와 현재 적용 중인 옵션 표시 |
| `notnow doctor` | 클라이언트 감지, 훅 등록, 감지 프로그램 준비 상태 및 오류 확인 |
| `notnow uninstall` | 현재 프로필에서 NotNow가 관리하는 연동 제거. 사용자 수정 사항, 공유 상태 및 설정 유지 |

수동 보호 사유로 `manual`, `game`, `meeting`, `video`, `sharing`, `streaming`을 지정할 수 있습니다. 시간 단위는 `s`, `m`, `h`, `d`입니다. 판정이 `defer`여도 검사 자체가 성공하면 종료 코드는 0입니다. JSON의 `decision` 필드를 확인하세요. CLI 오류가 발생하면 0이 아닌 값을 반환합니다.

## 보류한 작업 재개하기

`ID`를 `pending`에 표시된 식별자로 바꾸고 아래에서 한 가지를 선택하세요.

| 선택 | 명령 | 동작 |
| --- | --- | --- |
| 지금 즉시 | `notnow resume ID --now` | 보호를 명시적으로 무시하고 60초 이내에 일치하는 재시도를 한 번만 허용 |
| 보호 해제 후 | `notnow resume ID --after` 또는 `notnow resume ID` | 기본적으로 해제 감지를 최대 24시간 기다린 뒤 감지 시점부터 30분 동안 일치하는 재시도 허용 |
| 나중에 | `notnow resume ID --in 30m` | 30분 후부터 30분간 승인 유효. 활동 상태는 계속 확인 |
| 무기한 보류 | `notnow hold ID` | 알림 없이 보관. `notnow remind ID`로 다시 검토 대상에 추가 |
| 건너뛰기 또는 취소 | `notnow skip ID` 또는 `notnow cancel ID` | 항목을 종료하고 해당 작업에서 일치하는 재시도 차단 |

훅이 기록한 작업은 원래 에이전트, 세션, 디렉터리로 돌아가세요. 목적과 현재 권한, 작업 상황을 검토한 뒤 같은 호출을 새로 요청하세요. 인수가 바뀌거나 세션이 달라지면 승인이 이어지지 않습니다. `issued`는 NotNow가 요청을 통과시켰다는 뜻입니다. 클라이언트 정책에 따라 실행이 거부될 수 있습니다. 성공하면 `notnow done ID`를 실행하세요. 실패하면 `hold`로 보류하고 다시 승인하기 전에 검토하세요.

Skill 지침만 사용하는 경우 프로젝트 디렉터리에서 **민감한 정보 없이 작업 목적을 짧게** 기록하세요. 실행 직전 확인에도 같은 에이전트명과 작업명을 사용합니다. 아래 예시는 보류 시점, 이후 사용자가 결정하는 시점, 실제 실행 직전에 나누어 실행합니다.

```sh
notnow defer browser --agent opencode --task checkout --intent "Review interactive checkout"
notnow pending
notnow resume ID --after
notnow claim ID --agent opencode --task checkout
```

`allow`를 확인한 후에만 검토한 작업을 실행하고, 성공하면 완료로 표시하세요. 선행 작업이 있다면 보류할 때 `--depends ID,ID`를 추가하세요. 수동 확인으로 클라이언트의 훅을 무시할 수 없습니다. 훅이 이미 기록했다면 기존 항목을 사용하세요.

**승인해도 자동으로 실행되지 않습니다.** NotNow는 실행 가능한 작업을 저장하거나 에이전트를 깨우거나 팝업을 띄우거나 과거 명령을 재실행하지 않습니다. 지원되는 클라이언트에서는 이후 대화에서 다시 확인하도록 안내할 수 있습니다. 다른 클라이언트에서는 다음 대화 때 보류 목록을 확인해 달라고 요청하세요. 확인과 승인은 에이전트의 협조와 로컬 사용자 권한에 의존하며 별도의 본인 인증 기능은 없습니다.

## 감지 및 제어의 한계

필요할 때만 상태를 확인하므로 그 사이의 창 전환은 놓칠 수 있습니다. 음악도 미디어 재생으로, 녹음도 마이크 사용으로 감지됩니다. 전체 화면 앱이 항상 게임인 것은 아닙니다. 음소거한 통화, 화면 공유, 방송을 놓칠 수 있으므로 중요한 일정에는 수동 보호를 사용하세요. Windows 방해 금지 모드와는 독립적으로 작동합니다.

분류기는 일반적인 도구 이름과 셸 명령 패턴을 인식합니다. 스크립트 내부 동작, 중첩된 자동화, 간접 실행, 이미 실행 중인 작업, 클라이언트 자체의 화면 변경은 제어하지 못할 수 있습니다. 프로젝트에서 헤드리스 기본값을 바꿀 수 있으므로 실제 테스트 설정을 확인하세요. 훅으로 임의의 데스크톱 앱을 제어하거나 실행 중인 프로세스의 부하를 낮출 수는 없습니다.

## 관련 문서(영어)

* [구조, 개인정보 보호 및 설정](docs/architecture.md)
* [에이전트 설치, 상호 운용 및 제거](docs/integrations.md)
* [검증 결과와 성능 측정](docs/testing.md)
* [MIT 라이선스](LICENSE)

**작업은 계속하고, 방해는 잠시 멈추세요.**
