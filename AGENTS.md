# pump-it-up-rise-bms-viewer (`AGENTS.md`)

**PUMP IT UP RISE (Steam App ID `2756930`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.2` + `AssetsTools.NET 3.0.2`).

- **대상 경로:** `H:\pump it up hwa`(450곡) 우선, 없으면 `H:\steam\steamapps\common\PUMP IT UP RISE`(598곡, Steam Build `27638235`, LastUpdated `2026-12-24`, `AutoUpdateBehavior=0` 미고정) 스캔.
- **복호화 & 파싱:** `DataAssets\<SHA256(prefix + key)>` 파일을 `SecurityPlayerPrefs`(AES-256-CBC / PBKDF2-SHA1 1000회)로 복호화해 **NX20** 바이너리 스텝(v0/v2, division 메타데이터 쌍, RLE 빈 줄 `0x80` 포함)과 **MP3** 오디오를 추출한다. 커버는 `aa\StandaloneWindows64\preview_assets_<ID>\preview_*.bundle`에서 디코딩한다.
- **BMS 규격:** `#BMSEDITER_PROFILE pump_it_up_rise` (`16, 11, 12, 13, 14` 1P 5키, Double/HalfDouble은 `26, 21, 22, 23, 24` 2P 추가, `#WAV01` tap / `#WAV02` hold_start / `#WAV03` hold_end).
- **테스트:** `PiuRiseBmsViewer.Tests` (xUnit, 현재 59개 테스트).

```powershell
dotnet build "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.csproj" -c Release
dotnet "H:\source\repos\pump-it-up-rise-bms-viewer\bin\Release\net10.0\PiuRiseBmsViewer.dll" --verify "H:\pump it up hwa" "10001"
```

## 노트 위치와 동시 노트 (2026-12-22)

- 768분할에서 정확히 떨어지는 위치(1/128·1/256마디)도 그대로 놓인다(아래 "노트를 놓는 격자"). 예전에는 118개 채보의 노트가 최대 1/384마디 어긋났고, 1/256마디 간격의 짧은 홀드 연타(`1028` HalfDouble 19)는 넷 중 하나가 사라졌다.
- 같은 채널·같은 순간의 노트는 하나로 합치지 않고 1/768마디 옆 빈 칸에 둔다(홀드 끝은 앞, 나머지는 뒤부터). 양옆까지 차 있을 때만 합치고 경고한다.
- **전곡 비교(2026-12-22):** 3217개 채보의 노트 수가 Rust판과 모두 같다. 남은 차이 16개는 1/384마디 이내의 위치였다(2026-12-23 768분할로 바꿔 해소).

## NX20 시간 규칙과 노트 종류 (2026-12-22 확인)

게임 ISIL(`PUMP IT UP RISE-unity-il2cpp/isil_dump`의 `StepLoader.Load`·`CalcStepTotal`, 빌드 27467199)과 전 채보 3,217개로 확인했다.

- 노트 시각 = 블록 `msStart`(절대 시각) + 줄 번호 × 60000 / (`split` × BPM). `beatPerLine`은 화면 스크롤 값이라 시간에 쓰면 안 된다(0인 블록이 있다). 이음새 143,694곳 중 143,553곳이 이 규칙과 맞는다.
- `bmFlags`의 2(`bSkip`) 블록은 시간이 흐르지 않는다. 모든 줄이 `msStart`이다.
- 노트 속성: 종류 3 = 일반, 1 = 아이템, 2 = 특수. `0x40`(`bNeedCheck`)이 없으면 판정하지 않는 장식이라 내보내지 않는다. 홀드는 시작·몸통·끝 중 하나라도 판정하면 남긴다.
- division이 여러 개면 게임이 기본으로 고르는 첫 번째만 쓴다(이어 붙이면 같은 노트가 겹친다).
- 블록 사이 쉬는 시간·겹침은 `Parsers/StepTimeline.cs`가 빈 박자와 BPM 보정으로 옮긴다. 블록 시작이 1/768마디 격자에서 벗어나면 BPM 변경이 밀려 뒤 노트가 전부 어긋나므로, 시작 위치는 항상 격자에 맞춘다.
- 마지막 노트 뒤 블록은 버린다. 곡이 끝나고 수천 초 뒤에 장식만 넣어 둔 채보가 있어 마디 번호가 999를 넘는다.
- **고치기 전에 뽑은 BMS는 다시 뽑아야 한다.** 게임 시각과 4ms 넘게 어긋난 채보가 772개에서 12개로(450곡판), Steam 598곡판 3,533개에서는 16개로 줄었다(Rust판 싱크 경고 860건 → 0건). 남은 것은 아주 느린 구간의 격자 반올림(한 칸)이다.
- Rust판 `src-tauri/src/step_timeline.rs`와 같은 계산이다. 한쪽을 고치면 다른 쪽도 고치고 `Nx20TimingTests.cs`와 Rust의 `timing_*` 시험을 함께 맞춘다. 전 채보를 뽑아 비교하면 23개만 다르고, 모두 칸 반올림 방식 차이다(10119번 한 곳 18ms, 나머지 3.3ms 이내).

## 노트를 놓는 격자 (2026-12-23)

- 노트와 BPM 변경은 한 마디 **768분할**에 반올림해 놓고, 줄 길이는 최대공약수로 줄인다(`Services/BmsEventGrid.cs`의 `BasePos`). Rust판 `fine_tick`와 같은 규칙이며, 두 판을 함께 고친다.
- 예전에는 192분할에 먼저 반올림하고 칸이 겹칠 때만 768분할을 썼다. 그래서 5·7연음처럼 격자 밖에 놓인 노트가 최대 1/384마디(BPM 120에서 5.2ms) 어긋났다. **192분할로 되돌리지 말 것.**
- 전체 3,217개 채보 중 8분의 1(노트 241,528개)을 다시 읽은 비교: 3ms 넘게 어긋난 노트 0개(최대 1.25ms, 예전 최대 4.15ms). 모드(`PIURiseCustom`)는 v0.4.6부터 격자 밖 변속 뒤의 밀림도 메우므로 **변속이 많은 곡은 v0.4.6 이상에서 플레이할 것.**
- **왕복 대조(2026-12-24, 5키 채보만. 2026-12-26 모드 v0.8.1로 Steam판을 다시 대조: 2,137개 중 `1834` S22·S25의 노트 5개만 1/768칸 차이):** 모드 v0.4.11의 해석기로 다시 읽어 빠진 노트 0개, 최대 오차 1.2ms(450곡판 1,952개)·1.6ms(Steam판 빌드 `27638235` 2,137개). v0.4.9에서는 Steam판 5개 채보에서 노트가 빠지고 3ms를 넘는 노트가 12,872개였으니 **모드는 v0.4.11 이상을 쓸 것.** HalfDouble·Double은 모드가 5키만 지원해 옆 채널(2x) 노트가 빠진다.
- 두 판 비교(2026-12-23): 3,217개 채보의 이벤트가 두 판에서 모두 같다(예전 차이 16개 해소).
- 테스트: `BmsEventGridPlacementTests` 포함 xUnit 59개 통과.

## 화면 모양 (2026-12-23)

- 시작 화면에 목록 안내(찾는 중·검색 결과 없음·곡 없음)와 미리보기 안내가 나온다. 안내·끌어다 놓기·단축키는 모두 `MainWindow.Guide.cs`에 있고, 곡을 읽고 내보내는 흐름(`MainWindow.axaml.cs`)은 건드리지 않는다. 뷰어 7곳이 같은 파일을 쓴다(이름공간과 목록 이름만 다름).
- 단축키: Ctrl+F 검색, Ctrl+E 폴더째 추출, Ctrl+S `.bms` 내보내기, F5 다시 스캔, 경로 칸에서 Enter.
- 스캔 중인지는 상태 문구가 `중...`으로 끝나는지로 판단한다. 문구를 바꿀 때 이 끝말을 지킨다.
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 곡 목록과 자켓 (2026-12-23)

- 왼쪽 목록은 리듬게임 곡 목록처럼 **맨 왼쪽에 자켓**이 온다. 자켓을 빼거나 글자만 있는 목록으로 되돌리지 말 것(사용자 요청).
- 자켓 출처: `preview_*.bundle`의 첫 텍스처(상세 화면의 커버와 같음, 16:9라 목록 칸도 `wide`). 450곡 중 21곡은 `preview_*.bundle`이 1KB짜리 빈 번들이고 그림이 `preview1_*.bundle`에 있으므로, `previewvideo_*`를 뺀 `preview*.bundle` 중 큰 파일을 연다. 목록은 숫자 ID 순서이고 `13a3`처럼 글자가 섞인 ID는 그 뒤에 온다.
- 제목 출처: `defaultlocalgroup_assets_db_*.bundle`의 TextAsset `db`. 채보와 같은 방식(`PiuRiseCrypto.Decrypt`)으로 풀면 .NET BinaryFormatter 자료다. 형식을 만들어 내지 않고 값만 읽는 `NrbfReader`를 쓴다(BinaryFormatter 자체는 쓰지 말 것). 옆의 `acdb`는 오락실판 표라 RISE 곡이 빠져 있다.
- 화면에 보이는 제목·아티스트는 목록과 상세 제목에만 쓴다. BMS의 `#TITLE`과 추출 폴더 이름은 전과 같다.
- `Jackets/`와 `Styles/SongList.axaml`은 BMS 뷰어 8곳이 함께 쓰는 같은 파일이다. **한 곳만 고치지 말 것.** 게임마다 다른 것은 자켓 위치(`JacketRef`)와 제목을 정하는 부분뿐이다.
- 읽는 방식: 화면에 보이는 줄만 요청하고, 방금 보인 것부터 작업자 2개가 읽는다. 한 파일은 한 작업자만 연다. 번들은 풀지 않고 필요한 조각만 읽는다(`unpackIfPacked: false`).
- 줄인 그림(짧은 변 112px)은 `%LOCALAPPDATA%\hwa-bms-viewer\jackets\pump-it-up-rise`에 남아 다음 실행 때 바로 나온다. 게임 파일의 크기나 수정 시각이 바뀌면 새로 읽고, 4000장을 넘으면 오래된 것부터 지운다. 폴더를 통째로 지워도 된다.
- 자켓을 읽지 못하면 ♪ 칸으로 두고 목록·변환·추출은 그대로 돌아간다.
- 확인: 실제 게임 자료로 모든 곡의 자켓을 읽어 보고, 창 없이 띄운 앱에서 목록·선택·중간으로 바로 내리기를 그림으로 확인했다.


## UI/UX·생명주기 보강 (2026-12-31)

- 검색 디바운스(`DispatcherTimer` 120ms, 빈 검색어/지우기 즉시 반영) 및 한글 NFC 정규화(`FormC`) 검색 적용.
- `ScanAsync` 진입부 `_isClosed` 가드, `OnClosed` 세대 번호 증가 및 `_exportBusy` 중 비트맵 지연 해제 통일, `OnBrowseClicked` 중복 클릭 방지(`_browseBusy`)·드롭 이벤트 창 종료 가드 추가.
- `OnExportPackageClicked`의 오디오 확장자 정제(`FileNameSanitizer.Sanitize`) 및 `cover.png` 디스크 쓰기 UI 스레드 분리(UI 스레드 PNG 인코딩 → `Task.Run` 파일 저장).
- 기존 가상화(`Grid` `*` 행 + `ListBox`)·드래그 앤 드롭·`Styles/Hwa.axaml`·파서/내보내기 핵심 로직 유지.
