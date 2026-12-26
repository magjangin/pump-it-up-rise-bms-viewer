[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 전용 독립 BMS 뷰어 & 추출기입니다.

## 주요 기능
- 곡 목록: 게임 화면처럼 맨 왼쪽에 자켓이 보이고 곡 제목·아티스트·난이도로 보여 주며, 제목·아티스트·ID로 검색됩니다.
- `DataAssets\`의 암호화된 공식 **NX20** 스텝 및 **MP3** 오디오를 복호화·파싱 (구버전 450곡 / 최신 Steam 598곡 확인)
- `preview_assets_<ID>\preview_*.bundle`에서 커버 이미지(`Texture2D`) 디코딩
- `#BMSEDITER_PROFILE pump_it_up_rise` (`16, 11, 12, 13, 14` 5키 및 `26~24` 10키) 규격 `.bms` 변환
- 폴더째 추출: 전 난이도 `.bms` + `music.mp3` + `cover.png`

## 사용 팁
- 게임 폴더는 **폴더 찾기…**로 고르거나 창에 끌어다 놓으면 됩니다.
- 단축키: `Ctrl+F` 검색, `Ctrl+E` 폴더째 추출, `Ctrl+S` `.bms` 내보내기, `F5` 다시 스캔

## BMS 출력 규칙
- 채널·키음 코드는 위 `#BMSEDITER_PROFILE` 규격을 따릅니다.
- 오디오 오프셋: 0마디는 첫 BPM 블록의 `msStart`이며, 그 값을 음원 기준 시각으로 보고 `-msStart`를 기록합니다. `#BMSEDITER_OFFSET <ms>`는 `#BMSEDITER_PROFILE` 바로 아래에 `0.####` 형식으로 쓰며, 0이면 생략합니다 (에디터 규칙: 차트 시각 = 오디오 시각 + ms/1000, ±60000ms 제한).
- 충돌 처리: 같은 채널·같은 칸(한 마디 768분할)에 이벤트가 겹치면 덮어쓰지 않습니다. 홀드 끝이 우선이며 바로 이어지는 홀드 시작/노트는 1/768마디 뒤로 밀고, 서로 다른 시각이 반올림으로 겹친 경우 시각 순서대로 옆 칸에 놓습니다. 같은 순간의 동시 노트는 버리지 않고 1/768마디 옆 빈 칸에 놓습니다. 양옆 칸까지 차 있을 때만 하나로 합쳐지고 상태 표시줄에 `N개 노트가 겹쳐 합쳐졌습니다` 경고가 표시됩니다.
- BPM 테이블: BPM 값은 출력 자릿수(소수 셋째 자리)로 반올림해 중복 없이 `#BPM01~FF`에 등록하며, 255종을 넘으면 이후 변경은 출력하지 못하고 경고를 표시합니다.
- 파일 이름: 번들/에셋 이름의 Windows 금지 문자(`<>:"/\|?*`, 제어 문자)는 `_`로 바꾸고 끝의 점·공백을 지우며, 예약어(`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1~9`, `LPT1~9`)는 앞에 `_`를 붙입니다. 한 번의 폴더째 추출 안에서 같은 이름은 `이름 (2).bms`처럼 번호를 붙입니다.

## 알려진 한계
- 연속 홀드(끝과 다음 시작이 같은 순간)는 다음 시작이 1/768마디 늦게 기록됩니다.
- 블록 사이의 쉬는 시간·겹침은 빈 박자와 BPM 변경으로 옮기므로 게임 시각이 유지됩니다. 다만 노트는 1/768마디 칸에 놓이므로 아주 느린 구간에서는 한 칸만큼 어긋날 수 있습니다.
- 게임이 판정하지 않는 장식 노트와 아이템·특수 칸은 BMS에 넣지 않습니다. 뺀 개수는 원본 미리보기 끝에 적습니다.
- `msStart`가 음원 시작 기준이라는 해석은 실제 게임 음원으로 검증되지 않았습니다.

## 빌드 및 실행
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet test PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
