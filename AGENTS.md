# pump-it-up-rise-bms-viewer (`AGENTS.md`)

**PUMP IT UP RISE (Steam App ID `2756930`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2`).

- **대상 경로:** `H:\pump it up hwa`(450곡) 우선, 없으면 `H:\steam\steamapps\common\PUMP IT UP RISE`(598곡, Steam Build `27467199`, LastUpdated `2026-12-18`, `AutoUpdateBehavior=0` 미고정) 스캔.
- **복호화 & 파싱:** `DataAssets\<SHA256(prefix + key)>` 파일을 `SecurityPlayerPrefs`(AES-256-CBC / PBKDF2-SHA1 1000회)로 복호화해 **NX20** 바이너리 스텝(v0/v2, division 메타데이터 쌍, RLE 빈 줄 `0x80` 포함)과 **MP3** 오디오를 추출한다. 커버는 `aa\StandaloneWindows64\preview_assets_<ID>\preview_*.bundle`에서 디코딩한다.
- **BMS 규격:** `#BMSEDITER_PROFILE pump_it_up_rise` (`16, 11, 12, 13, 14` 1P 5키, Double/HalfDouble은 `26, 21, 22, 23, 24` 2P 추가, `#WAV01` tap / `#WAV02` hold_start / `#WAV03` hold_end).
- **테스트:** `PiuRiseBmsViewer.Tests` (xUnit, 현재 27개 테스트).

```powershell
dotnet build "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\pump-it-up-rise-bms-viewer\PiuRiseBmsViewer.csproj" -c Release
dotnet "H:\source\repos\pump-it-up-rise-bms-viewer\bin\Release\net10.0\PiuRiseBmsViewer.dll" --verify "H:\pump it up hwa" "10001"
```

## 노트 위치와 동시 노트 (2026-12-22)

- 768분할에서 정확히 떨어지는 위치(1/128·1/256마디)는 192분할로 반올림하지 않는다. 예전에는 118개 채보의 노트가 최대 1/384마디 어긋났고, 1/256마디 간격의 짧은 홀드 연타(`1028` HalfDouble 19)는 넷 중 하나가 사라졌다.
- 같은 채널·같은 순간의 노트는 하나로 합치지 않고 1/768마디 옆 빈 칸에 둔다(홀드 끝은 앞, 나머지는 뒤부터). 양옆까지 차 있을 때만 합치고 경고한다.
- **전곡 비교(2026-12-22):** 3217개 채보의 노트 수가 Rust판과 모두 같다. 남은 차이 16개는 1/384마디 이내의 위치다.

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
