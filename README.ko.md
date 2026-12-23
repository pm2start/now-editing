# Now Editing

[English](README.md)

Unity 에디터 작업 상태를 디스코드 활동(Rich Presence)으로 표시해 주는 에디터 전용 패키지입니다. 디스코드 설정에서 게임을 수동으로 등록할 필요가 없습니다.

```
Unity
편집 중 · SampleScene
MyProject · Unity 6000.0.59f2
14:12
```

- 표시 상태: 편집 중 / 프리팹 편집 중 / 자리 비움 / 플레이 모드 / 플레이 모드 (일시 정지) / 스크립트 컴파일 중 / (플랫폼) 빌드 중
- 프로젝트 폴더명, 현재 열린 씬 이름, 에디터 실행 경과 시간 표시
- 별도 SDK·DLL 없이 디스코드 로컬 파이프(`discord-ipc-0`~`9`)와 직접 통신
- Editor 전용 어셈블리로 빌드에는 미포함
- Windows 전용

## 설치

Unity Package Manager에서 `+` 버튼을 누르고 아래 방법 중 하나로 추가합니다.

- **Add package from git URL:** `https://github.com/pm2start/now-editing.git`
- **Add package from disk:** 다운로드한 폴더의 `package.json` 선택

패키지 폴더를 프로젝트의 `Packages/` 아래에 직접 넣어도 됩니다.

### 기본값은 꺼짐

설치만 해서는 디스코드에 아무 정보도 보내지 않습니다. `Tools > Now Editing > Enabled`를 직접 켜야 동작합니다.

실제 디스코드 계정에 프로젝트명과 씬 이름이 그대로 노출되기 때문에 기본값을 꺼짐으로 두었습니다. 설정은 프로젝트 파일이 아니라 PC 사용자별 `EditorPrefs`에 저장되므로, 팀 저장소에 패키지를 넣더라도 다른 팀원에게 자동으로 켜지지 않습니다. 한 번 켜 두면 같은 PC의 다른 프로젝트에서도 유지되며, 같은 메뉴를 다시 선택해 끌 수 있습니다.

## 메뉴 (`Tools > Now Editing`)

메뉴와 콘솔 로그는 영어로만 표시됩니다.

| 메뉴 | 저장 키 (`EditorPrefs`) | 설명 |
|---|---|---|
| `Enabled` | `NowEditing.Enabled` | 전체 프로젝트 적용, **기본값 꺼짐** |
| `Off for This Project` | `NowEditing.Off.<경로 해시>` | 현재 프로젝트만 적용, 이 프로젝트에서는 표시 안 함 |
| `Hide Project and Scene Names (This Project)` | `NowEditing.HideNames.<경로 해시>` | 현재 프로젝트만 적용, 프로젝트·씬 이름 숨김 |
| `Status Language > English / 한국어` | `NowEditing.Language` | 전체 프로젝트 적용, 기본값 영어 |
| `Log to Console` | `NowEditing.Log` | 전체 프로젝트 적용, 기본값 꺼짐 (미사용 시 콘솔 출력 없음) |
| `Reconnect` | - | ID 파일 수정 후 재연결 |
| `Show Status` | - | 연결 상태, ID 출처, 전송 중인 문구를 콘솔에 한 줄 출력 |
| `Settings...` | - | `Preferences > Now Editing` 설정 창 열기 (자리 비움 시간, 연결 상태, 미리보기) |

미공개 프로젝트 작업 중이라면 `Hide Project and Scene Names (This Project)`를 켜면 됩니다. 이 경우 `편집 중`과 `Unity 6000.0.59f2`만 전송됩니다.

디스코드 표시 문구는 기본이 영어(`Editing · SampleScene`)이며, `Status Language > 한국어`를 선택하면 한국어(`편집 중 · SampleScene`)로 바뀝니다.

## 앱 이름 및 아이콘 변경 (Application ID)

디스코드에 뜨는 앱 이름과 아이콘은 Application ID에 연결된 디스코드 앱 설정을 따릅니다. ID는 아래 순서대로 찾습니다.

1. `ProjectSettings/NowEditingAppId.txt`: 숫자 한 줄(`#` 주석 지원), 특정 프로젝트만 다른 이름이나 아이콘으로 띄울 때 사용 (선택)
2. 패키지 내장 ID (`EditorPresence.cs`의 `BuiltInId`): 기본값, `Unity` 앱으로 표시
3. `Assets/StreamingAssets/discord_appid.txt`: 위 두 항목이 모두 없을 때만 사용

다른 이름이나 아이콘을 쓰고 싶다면 [디스코드 개발자 포털](https://discord.com/developers/applications)에서 앱을 만든 뒤, 발급받은 Application ID를 `ProjectSettings/NowEditingAppId.txt`에 적고 `Reconnect`를 실행하세요. Application ID는 공개되어도 문제없는 값입니다.

## 플레이 모드에서 게임 자체 Rich Presence를 쓸 때

한 프로세스에서 연결 두 개가 동시에 상태를 보내면 서로 덮어씁니다. 게임 코드가 에디터 플레이 모드에서 자체적으로 디스코드 Rich Presence를 띄운다면, 실행 중에 아래 플래그를 켜 두세요.

```csharp
#if UNITY_EDITOR
UnityEditor.SessionState.SetBool("NowEditing.Yield", true);
#endif
```

게임 코드가 이 패키지를 참조할 필요는 없습니다. 플레이 모드에서 이 값이 켜져 있는 동안 에디터 상태 표시는 연결을 끊고 대기하며, 플레이 모드가 끝나면 값을 자동으로 지우고 다시 연결합니다.

## 동작 방식 및 제한 사항

- `[InitializeOnLoad]`로 에디터 실행 시 자동 시작 (배치 모드 및 에셋 임포트 워커 프로세스에서는 미실행)
- 스크립트 컴파일·도메인 리로드 시 잠시 연결이 끊겼다 재연결 (`SessionState`를 사용해 경과 시간은 유지)
- 백그라운드 스레드에서 파이프 통신을 처리해 디스코드 미실행 시에도 에디터 멈춤 없음 (미연결 시 20초마다 재시도, 연결 중 30초마다 상태 확인, 30초 무응답 시 재연결)
- 확인 환경: Unity 6000.0.59f2, Windows 11, Discord 데스크톱 앱
- Windows Named Pipe만 구현되어 있어 macOS·Linux 미지원
- 몇 초 안에 재연결을 여러 번 반복하면 디스코드 첫 응답이 10초 이상 지연될 수 있음 (`Show Status`에는 `Not connected`로 표시되다 응답이 오면 자동으로 `Connected`로 전환, 30초 내 무응답 시 재연결, 에디터 멈춤 없음)

## 파일 구성

- `Editor/EditorPresence.cs`: 1초마다 에디터 상태 확인 및 전송, 설정·메뉴 처리
- `Editor/SettingsPage.cs`: `Preferences > Now Editing` 설정 창
- `Editor/DiscordIpc.cs`: 백그라운드 스레드 기반 디스코드 파이프 통신 (Unity 의존성 없음)
- `Editor/NowEditing.Editor.asmdef`: Editor 전용 어셈블리 정의

## 라이선스

MIT. 자세한 내용은 [LICENSE.md](LICENSE.md)를 참고하세요.

## 상표

Now Editing은 Unity Technologies 또는 그 계열사의 후원을 받거나 제휴된 프로젝트가 아닙니다. Unity는 미국 및 기타 국가에서 Unity Technologies 또는 그 계열사의 상표 또는 등록 상표입니다.

Now Editing은 Discord Inc.와 제휴하거나 승인받은 프로젝트가 아닙니다. Discord는 Discord Inc.의 상표입니다.
