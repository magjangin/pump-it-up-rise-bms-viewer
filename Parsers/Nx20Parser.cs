using System.Text;
using PiuRiseBmsViewer.Models;

namespace PiuRiseBmsViewer.Parsers;

/// <summary>
/// NX20 스텝 파서. 시간 규칙은 게임의 StepLoader.Load·CalcStepTotal(ISIL, 빌드 27467199)에서 확인했다(2026-12-22).
/// - 노트 시각 = msStart(절대 시각) + 줄 번호 × 60000 / (split × BPM). BeatPerLine은 화면 스크롤 값이라 시간에 쓰지 않는다.
/// - bmFlags의 bSkip(2) 블록은 시간이 흐르지 않는다(모든 줄이 msStart).
/// - bNeedCheck(0x40)가 없는 노트는 판정하지 않는 장식, 종류 1은 아이템, 2는 특수 칸이라 노트로 내보내지 않는다.
/// - division이 여러 개면 기본으로 고르는 첫 번째만 쓴다.
/// </summary>
public static class Nx20Parser
{
    private const int MaxLanes = 64;
    private const byte SkipFlag = 0x02;
    private const int NormalType = 3;
    private const int NeedCheckBit = 0x40;

    private sealed record Block(int Index, double StartMs, double Bpm, double MsPerLine, double PosPerLine, int Rows, bool IsSkip);

    private readonly record struct Cell(int Block, int Row, double Ms);

    private sealed class ActiveHold(Cell start)
    {
        public Cell Start { get; } = start;
        public bool IsJudged { get; set; }
    }

    public static ParsedChart Parse(string songId, string chartName, byte[] data)
    {
        if (data.Length < 24 || Encoding.ASCII.GetString(data, 0, 4) != "NX20")
            throw new InvalidDataException("유효한 NX20 스텝 파일이 아닙니다.");

        using var ms = new MemoryStream(data, writable: false);
        using var br = new BinaryReader(ms);

        br.ReadBytes(4); // "NX20"
        int version = br.ReadInt32();
        int nLanes = br.ReadInt32();
        if (nLanes <= 0 || nLanes > MaxLanes)
            throw new InvalidDataException($"유효하지 않은 레인 수입니다: {nLanes}");

        int unk1 = br.ReadInt32();
        int nMeta = br.ReadInt32();
        if (nMeta < 0 || (long)nMeta * 8 > data.Length - ms.Position)
            throw new InvalidDataException($"유효하지 않은 메타데이터 개수입니다: {nMeta}");

        var rawSb = new StringBuilder();
        rawSb.AppendLine($"NX20 v{version} | Lanes={nLanes} | Meta={nMeta}");
        for (int i = 0; i < nMeta; i++)
        {
            int k = br.ReadInt32();
            int v = br.ReadInt32();
            rawSb.AppendLine($"  meta[{i}]: key={k}, val={v}");
        }

        if (ms.Position + 4 > data.Length)
            throw new InvalidDataException("NX20 블록 헤더가 손상되었습니다.");

        int nBlocks = br.ReadInt32();
        if (nBlocks < 0)
            throw new InvalidDataException($"유효하지 않은 블록 수입니다: {nBlocks}");
        rawSb.AppendLine($"Blocks: {nBlocks}");

        var blocks = new List<Block>();
        var cells = new List<(Cell Start, Cell End, int Lane)>();
        var activeHolds = new Dictionary<int, ActiveHold>();
        double lastBpm = -1.0;
        int decorations = 0, items = 0;

        for (int bi = 0; bi < nBlocks && ms.Position + 12 <= data.Length; bi++)
        {
            br.ReadBytes(4); // Block_h_t
            br.ReadInt32();  // unk
            int nDivs = br.ReadInt32();
            if (nDivs < 0)
                throw new InvalidDataException($"유효하지 않은 division 수입니다: {nDivs}");

            for (int di = 0; di < nDivs && ms.Position + 32 <= data.Length; di++)
            {
                float msStart = br.ReadSingle();
                float bpm = br.ReadSingle();
                float beatPerLine = br.ReadSingle();
                float msGap = br.ReadSingle();
                float speed = br.ReadSingle();
                byte nBeatSplit = br.ReadByte();
                byte nBeatPerMeasure = br.ReadByte();
                byte bmFlags = br.ReadByte();
                byte reserved = br.ReadByte();

                int nDivMeta = br.ReadInt32();
                if (nDivMeta < 0 || (long)nDivMeta * 8 > data.Length - ms.Position)
                    throw new InvalidDataException($"유효하지 않은 division 메타데이터 개수입니다: {nDivMeta}");
                for (int ei = 0; ei < nDivMeta; ei++)
                {
                    int ek = br.ReadInt32();
                    int ev = br.ReadInt32();
                    rawSb.AppendLine($"  divMeta[{bi}.{di}.{ei}]: key={ek}, val={ev}");
                }

                if (ms.Position + 4 > data.Length)
                    throw new InvalidDataException("NX20 division row 헤더가 손상되었습니다.");

                int nRows = br.ReadInt32();
                if (nRows < 0)
                    throw new InvalidDataException($"유효하지 않은 row 수입니다: {nRows}");

                if (!float.IsFinite(msStart))
                    throw new InvalidDataException($"유효하지 않은 msStart 값입니다: {msStart}");

                bool hasValidBpm = float.IsFinite(bpm) && bpm > 0;
                double effBpm = hasValidBpm ? bpm : (lastBpm > 0 ? lastBpm : 120.0);
                double linesPerBeat = nBeatSplit > 0
                    ? nBeatSplit
                    : (float.IsFinite(beatPerLine) && beatPerLine > 0 ? 1.0 / beatPerLine : 4.0);
                bool isSkip = (bmFlags & SkipFlag) != 0;
                double msPerLine = isSkip ? 0.0 : 60000.0 / (linesPerBeat * effBpm);
                if (!double.IsFinite(msPerLine))
                    msPerLine = 0.0;
                if (hasValidBpm)
                    lastBpm = bpm;

                bool isPlayed = di == 0;
                int blockIndex = blocks.Count;
                if (isPlayed)
                    blocks.Add(new Block(blockIndex, msStart, effBpm, msPerLine, 1.0 / (linesPerBeat * 4.0), nRows, isSkip || msPerLine <= 0));

                rawSb.AppendLine($"Block {bi}.{di}: msStart={msStart:0.#}, BPM={bpm:0.##}, split={nBeatSplit}, bpl={beatPerLine:0.###}, rows={nRows}{(isSkip ? ", skip" : "")}{(isPlayed ? "" : ", 사용 안 함")}");

                for (int r = 0; r < nRows && ms.Position + 4 <= data.Length; r++)
                {
                    var cell = new Cell(blockIndex, r, msStart + r * msPerLine);

                    uint first = br.ReadUInt32();
                    if ((first & 0xFF) == 0x80)
                        continue; // 빈 줄 RLE

                    for (int lane = 0; lane < nLanes; lane++)
                    {
                        if (lane > 0 && ms.Position + 4 > data.Length)
                            break;
                        uint w = lane == 0 ? first : br.ReadUInt32();
                        byte attr = (byte)(w & 0xFF);
                        int typ = attr & 0x03;
                        int lng = attr & 0x0C;

                        if (typ == 0 || !isPlayed) continue;
                        if (typ != NormalType)
                        {
                            items++;
                            continue;
                        }

                        bool isJudged = (attr & NeedCheckBit) != 0;
                        if (lng == 4) // LongStart
                        {
                            activeHolds[lane] = new ActiveHold(cell) { IsJudged = isJudged };
                        }
                        else if (lng == 8) // LongMiddle: 몸통은 판정 여부만 본다
                        {
                            if (isJudged && activeHolds.TryGetValue(lane, out var hold))
                                hold.IsJudged = true;
                        }
                        else if (lng == 12) // LongEnd
                        {
                            bool hasStart = activeHolds.Remove(lane, out var hold);
                            if (isJudged || hold is { IsJudged: true })
                                cells.Add((hasStart ? hold!.Start : cell, cell, lane));
                            else
                                decorations++;
                        }
                        else if (isJudged) // Tap
                        {
                            cells.Add((cell, cell, lane));
                        }
                        else
                        {
                            decorations++;
                        }
                    }
                }
            }
        }

        // 미종료 홀드는 단타로 마무리
        foreach (var (lane, hold) in activeHolds.OrderBy(h => h.Key))
        {
            if (hold.IsJudged)
                cells.Add((hold.Start, hold.Start, lane));
            else
                decorations++;
        }

        // 마지막 노트 뒤의 블록(곡이 끝난 뒤에 숨겨 둔 장식 등)은 시간표에 넣지 않는다
        double lastNoteMs = cells.Count > 0 ? cells.Max(c => Math.Max(c.Start.Ms, c.End.Ms)) : double.PositiveInfinity;
        var timeline = new StepTimeline();
        foreach (var b in blocks)
        {
            if (!b.IsSkip && b.Rows > 0 && b.StartMs <= lastNoteMs)
                timeline.Append(b.Index, b.StartMs, b.Bpm, b.MsPerLine, b.PosPerLine, b.Rows);
        }

        var notes = new List<ParsedNote>(cells.Count);
        foreach (var (start, end, lane) in cells)
        {
            notes.Add(new ParsedNote(
                start.Ms / 1000.0,
                Math.Max(start.Ms, end.Ms) / 1000.0,
                timeline.PositionOf(start.Block, start.Row, start.Ms),
                timeline.PositionOf(end.Block, end.Row, Math.Max(start.Ms, end.Ms)),
                lane));
        }

        var bpmEvents = new List<BpmEvent>();
        foreach (var k in timeline.Knots)
        {
            if (bpmEvents.Count == 0 || Math.Abs(k.Bpm - bpmEvents[^1].Bpm) > 0.0005)
                bpmEvents.Add(new BpmEvent(k.Ms / 1000.0, k.Pos, k.Bpm));
        }

        // 같은 시각·같은 레인은 파일에 적힌 순서를 지킨다(List.Sort는 순서를 뒤섞는다)
        notes = [.. notes.OrderBy(n => n.TimeSec).ThenBy(n => n.LaneIndex)];

        if (bpmEvents.Count == 0)
            bpmEvents.Add(new BpmEvent(0, 0, 120.0));

        double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;
        if (decorations > 0 || items > 0)
            rawSb.AppendLine($"내보내지 않음: 판정 없는 장식 {decorations}개, 아이템·특수 칸 {items}개");
        rawSb.AppendLine($"Total Notes: {notes.Count} (Tap={notes.Count(n => !n.IsHold)}, Hold={notes.Count(n => n.IsHold)}), Duration={durationSec:0.0}s");

        return new ParsedChart(
            songId,
            chartName,
            nLanes,
            bpmEvents[0].Bpm,
            durationSec,
            notes,
            bpmEvents,
            rawSb.ToString());
    }
}
