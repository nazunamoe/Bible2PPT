# TODO

성능, 보안, 오래된 의존성, 최신 PC 호환성 점검에서 나온 항목 중 아직 적용하지 않은 것들입니다.

## 바로 적용할 수 있는 것

### 설정 파일(.cfg) 처리 보강
- `BinaryConfig.Save`가 `File.OpenWrite`를 써서 기존 파일을 비우지 않고 덮어씀 → `File.WriteAllBytes`로 변경
- `AppConfig.Deserialize`에서 값을 검사하지 않음. 파일이 깨져서 `NumberOfVerseLinesPerSlide`가 0~9를 벗어나면
  `MainForm` 생성 중 `ComboBox.SelectedIndex`에서 예외가 나서 `.cfg`를 지울 때까지 프로그램이 시작되지 않음
  → 범위를 벗어나면 기본값(6) 사용. 수정 전에 깨진 `.cfg`로 실제로 재현해 볼 것

### 패키지 패치 업데이트 (10.x LTS 유지, 11.0은 올리지 않음)
- Microsoft.EntityFrameworkCore.Sqlite / Design, Microsoft.Extensions.DependencyInjection(.Abstractions): 10.0.12 → 10.0.15
- `.config/dotnet-tools.json`의 dotnet-ef도 함께 10.0.15로
- Microsoft.NET.Test.Sdk 18.10.1 → 18.12.0, coverlet.collector 10.1.0 → 10.1.1
- Microsoft.Windows.CsWin32 0.3.360 → 0.3.371
- `dotnet list package --vulnerable --include-transitive` 결과 취약한 패키지는 없음

### `LangVersion` preview 제거
- `Bible2PPT.Services.BibleIndexService.csproj`의 `<LangVersion>preview</LangVersion>`는 예전에 raw string 등을
  쓰려고 넣은 것으로 보임. 지금은 정식 기능이라 필요 없고, SDK가 바뀔 때마다 불안정한 C# 기능이 켜짐 → 제거 후 빌드, 테스트

### 테스트 프레임워크 xunit 2 → xunit.v3
- xunit 2.9.3은 NuGet에서 Legacy(사용 중단)로 표시됨
- 공식 마이그레이션 문서(https://xunit.net/docs/getting-started/v3/migration)를 확인하고 진행 (현재 xunit.v3 4.x)
- `HiddenPowerPointTest.TestLifetime`의 `async void`를 `async Task`로 바꾸고 `ConfigureAwait(false)` 제거 (xUnit1048, xUnit1030 경고)
- xunit 2를 유지하는 동안에는 xunit.runner.visualstudio를 4.x로 올리지 않음
- v3는 테스트 프로젝트가 Exe가 되므로, 변경 후 `-p:RuntimeIdentifier=win-x64`로 솔루션 복원과
  단일 파일 publish(deploy.yml, build-release.ps1과 같은 방식)가 되는지 확인

## 확인이 더 필요한 것

### ARM64(Snapdragon 등) Windows용 빌드 추가
- 지금은 win-x86, win-x64만 배포해서 ARM64 PC에서는 에뮬레이션으로 실행됨
- `build-release.ps1`의 ValidateSet과 `deploy.yml`의 matrix에 win-arm64 추가
- 이 PC(x64)에서는 실행할 수 없으므로 publish 결과의 PE 머신 형식이 ARM64인지, arm64용 e_sqlite3.dll이 들어 있는지만 확인 가능

### GitHub Actions 워크플로 갱신 (실행 환경이 없어 테스트할 수 없음)
- `actions/checkout@v2`, `microsoft/setup-msbuild@v1.0.2`, `actions/upload-release-asset@v1`(보관됨),
  `booxmedialtd/ws-action-parse-semver@v1`, `cycjimmy/semantic-release-action@v2` 등 Node 12 시절 액션 사용
- `::set-output`은 사용 중단됨 → `$GITHUB_OUTPUT` 사용
- 자체 호스팅 러너라서 `gh` CLI에 의존하는 방식은 피할 것. 변경 후 actionlint로 검사

### FontAwesome.Sharp 5.15.4 → 6.x (선택)
- 6.x는 아이콘 이름이 바뀜(예: Cog → Gear, History → ClockRotateLeft, Search → MagnifyingGlass)
- 사용 중인 아이콘: AngleDown, AngleUp, Bible, Cog, Database, Desktop, History, Image, Images, Minus, Plus, QuoteLeft, Search
- 바꾼다면 변경 전후 화면을 캡처해서 비교

### GOODTV 책 목록의 알 수 없는 책 처리
- `GoodtvBible.GetBookKey`는 모르는 책 번호에 `NotImplementedException`을 던져서, GOODTV가 외경 등을 추가하면
  책 목록 전체를 못 불러옴. 갓피아, YouVersion처럼 `BookKey.Unknown`으로 두고 걸러내기

## 적용하지 않고 판단이 필요한 것

- **Win32 매니페스트 추가**: `NoWin32Manifest=true`라 supportedOS, longPathAware 등이 없음.
  다만 과거에 PerMonitorV2 매니페스트를 넣었다가 되돌린 이력이 있고, `requestedExecutionLevel`을 넣으면
  x86 빌드의 UAC 가상화가 꺼져서 Program Files에 둔 사용자는 설정, DB 저장에 실패하게 됨
- **PerMonitorV2 DPI**: 지금은 SystemAware라 DPI가 다른 모니터로 옮기면 흐리게 보임.
  아이콘 크기, 행 높이를 직접 키우는 코드가 DPI 변경을 처리하지 않으므로 함께 고쳐야 함
- **데이터 위치를 %LOCALAPPDATA%로 이동**: 설정, DB, 템플릿을 exe 옆에 저장해서 Program Files처럼 쓰기 권한이
  없는 폴더나 OneDrive로 동기화되는 바탕 화면(새 Windows 11 PC의 기본값)에서 문제가 생길 수 있음.
  기존 사용자의 캐시와 기록을 옮기는 처리가 필요
- **코드 서명**: 서명하지 않은 exe는 SmartScreen, 스마트 앱 컨트롤에 막힐 수 있음

## 참고: 로컬 검증 방법
- dotnet CLI는 `COMReference`를 처리하지 못하므로, GAC의 PowerPoint PIA(`office.dll`,
  `Microsoft.Office.Interop.PowerPoint.dll`)를 참조하도록 `CustomAfterMicrosoftCommonTargets`로 바꿔서 빌드함
- PPT 결과는 같은 구절로 만든 PPT의 `ppt/slides/*.xml`을 비교함. 파워포인트가 슬라이드마다 무작위로 정하는
  `p14:creationId` 값은 비교에서 제외해야 함
