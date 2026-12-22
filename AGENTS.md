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
