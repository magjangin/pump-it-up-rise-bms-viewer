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
    private const int LongStart = 0x04;
    private const int LongMiddle = 0x08;
    private const int LongEnd = 0x0C;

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

        using var stream = new MemoryStream(data, writable: false);
        using var br = new BinaryReader(stream);

        var collector = new Collector();
        var (nLanes, nBlocks) = ReadFileHeader(br, collector.Preview);
        for (int block = 0; block < nBlocks && Remaining(br) >= 12; block++)
            collector.ReadBlock(br, block, nLanes);

        collector.CloseOpenHolds();
        return collector.ToChart(songId, chartName, nLanes);
    }

    private static long Remaining(BinaryReader br) => br.BaseStream.Length - br.BaseStream.Position;

    /// <summary>8바이트 (key, val) 쌍 <paramref name="count"/>개가 남은 데이터에 들어가는지.</summary>
    private static bool FitsPairs(BinaryReader br, int count) => count >= 0 && (long)count * 8 <= Remaining(br);

    private static (int Lanes, int Blocks) ReadFileHeader(BinaryReader br, StringBuilder preview)
    {
        br.ReadBytes(4); // "NX20"
        int version = br.ReadInt32();
        int nLanes = br.ReadInt32();
        if (nLanes <= 0 || nLanes > MaxLanes)
            throw new InvalidDataException($"유효하지 않은 레인 수입니다: {nLanes}");

        br.ReadInt32(); // unk1
        int nMeta = br.ReadInt32();
        if (!FitsPairs(br, nMeta))
            throw new InvalidDataException($"유효하지 않은 메타데이터 개수입니다: {nMeta}");

        preview.AppendLine($"NX20 v{version} | Lanes={nLanes} | Meta={nMeta}");
        for (int i = 0; i < nMeta; i++)
        {
            int k = br.ReadInt32();
            int v = br.ReadInt32();
            preview.AppendLine($"  meta[{i}]: key={k}, val={v}");
        }

        if (Remaining(br) < 4)
            throw new InvalidDataException("NX20 블록 헤더가 손상되었습니다.");

        int nBlocks = br.ReadInt32();
        if (nBlocks < 0)
            throw new InvalidDataException($"유효하지 않은 블록 수입니다: {nBlocks}");
        preview.AppendLine($"Blocks: {nBlocks}");
        return (nLanes, nBlocks);
    }

    /// <summary>블록 안의 한 갈래(division) 머리글.</summary>
    private readonly record struct Division(float StartMs, float Bpm, float BeatPerLine, byte BeatSplit, bool IsSkip, int Rows)
    {
        public bool HasValidBpm => float.IsFinite(Bpm) && Bpm > 0;

        public double LinesPerBeat => BeatSplit > 0
            ? BeatSplit
            : float.IsFinite(BeatPerLine) && BeatPerLine > 0 ? 1.0 / BeatPerLine : 4.0;

        public static Division Read(BinaryReader br, StringBuilder preview, int block, int index)
        {
            float startMs = br.ReadSingle();
            float bpm = br.ReadSingle();
            float beatPerLine = br.ReadSingle();
            br.ReadSingle(); // msGap
            br.ReadSingle(); // speed
            byte beatSplit = br.ReadByte();
            br.ReadByte();   // nBeatPerMeasure
            byte bmFlags = br.ReadByte();
            br.ReadByte();   // reserved

            int nMeta = br.ReadInt32();
            if (!FitsPairs(br, nMeta))
                throw new InvalidDataException($"유효하지 않은 division 메타데이터 개수입니다: {nMeta}");
            for (int i = 0; i < nMeta; i++)
            {
                int k = br.ReadInt32();
                int v = br.ReadInt32();
                preview.AppendLine($"  divMeta[{block}.{index}.{i}]: key={k}, val={v}");
            }

            if (Remaining(br) < 4)
                throw new InvalidDataException("NX20 division row 헤더가 손상되었습니다.");

            int rows = br.ReadInt32();
            if (rows < 0)
                throw new InvalidDataException($"유효하지 않은 row 수입니다: {rows}");
            if (!float.IsFinite(startMs))
                throw new InvalidDataException($"유효하지 않은 msStart 값입니다: {startMs}");

            return new Division(startMs, bpm, beatPerLine, beatSplit, (bmFlags & SkipFlag) != 0, rows);
        }
    }

    /// <summary>블록을 차례로 읽으며 노트와 시간표 재료를 모은다.</summary>
    private sealed class Collector
    {
        private readonly List<Block> _blocks = [];
        private readonly List<(Cell Start, Cell End, int Lane)> _cells = [];
        private readonly Dictionary<int, ActiveHold> _activeHolds = [];
        private double? _lastBpm;
        private int _decorations;
        private int _items;

        public StringBuilder Preview { get; } = new();

        public void ReadBlock(BinaryReader br, int block, int nLanes)
        {
            br.ReadBytes(4); // Block_h_t
            br.ReadInt32();  // unk
            int nDivs = br.ReadInt32();
            if (nDivs < 0)
                throw new InvalidDataException($"유효하지 않은 division 수입니다: {nDivs}");

            for (int index = 0; index < nDivs && Remaining(br) >= 32; index++)
                ReadDivision(br, Division.Read(br, Preview, block, index), block, index, nLanes);
        }

        private void ReadDivision(BinaryReader br, Division division, int block, int index, int nLanes)
        {
            if (division.HasValidBpm)
                _lastBpm = division.Bpm;
            double bpm = _lastBpm ?? 120.0;
            double msPerLine = division.IsSkip ? 0.0 : 60000.0 / (division.LinesPerBeat * bpm);
            if (!double.IsFinite(msPerLine))
                msPerLine = 0.0;

            // 갈래가 여러 개여도 게임이 기본으로 고르는 첫 갈래만 쓴다. 나머지는 읽어 넘긴다.
            bool isPlayed = index == 0;
            int blockIndex = _blocks.Count;
            if (isPlayed)
            {
                _blocks.Add(new Block(
                    blockIndex, division.StartMs, bpm, msPerLine, 1.0 / (division.LinesPerBeat * 4.0),
                    division.Rows, division.IsSkip || msPerLine <= 0));
            }

            Preview.AppendLine(
                $"Block {block}.{index}: msStart={division.StartMs:0.#}, BPM={division.Bpm:0.##}, split={division.BeatSplit}, " +
                $"bpl={division.BeatPerLine:0.###}, rows={division.Rows}{(division.IsSkip ? ", skip" : "")}{(isPlayed ? "" : ", 사용 안 함")}");

            for (int row = 0; row < division.Rows && Remaining(br) >= 4; row++)
                ReadRow(br, new Cell(blockIndex, row, division.StartMs + row * msPerLine), nLanes, isPlayed);
        }

        private void ReadRow(BinaryReader br, Cell cell, int nLanes, bool isPlayed)
        {
            uint first = br.ReadUInt32();
            if ((first & 0xFF) == 0x80)
                return; // 빈 줄 RLE

            for (int lane = 0; lane < nLanes; lane++)
            {
                if (lane > 0 && Remaining(br) < 4)
                    break;
                uint word = lane == 0 ? first : br.ReadUInt32();
                if (isPlayed)
                    AddNote((byte)(word & 0xFF), cell, lane);
            }
        }

        private void AddNote(byte attr, Cell cell, int lane)
        {
            int type = attr & 0x03;
            if (type == 0)
                return;
            if (type != NormalType)
            {
                _items++;
                return;
            }

            bool isJudged = (attr & NeedCheckBit) != 0;
            switch (attr & 0x0C)
            {
                case LongStart:
                    _activeHolds[lane] = new ActiveHold(cell) { IsJudged = isJudged };
                    break;

                case LongMiddle: // 몸통은 판정 여부만 본다
                    if (isJudged && _activeHolds.TryGetValue(lane, out var body))
                        body.IsJudged = true;
                    break;

                case LongEnd:
                    _activeHolds.Remove(lane, out var hold);
                    if (isJudged || hold is { IsJudged: true })
                        _cells.Add((hold?.Start ?? cell, cell, lane));
                    else
                        _decorations++;
                    break;

                default:
                    if (isJudged)
                        _cells.Add((cell, cell, lane));
                    else
                        _decorations++;
                    break;
            }
        }

        /// <summary>끝나지 않은 홀드는 단타로 마무리한다.</summary>
        public void CloseOpenHolds()
        {
            foreach (var (lane, hold) in _activeHolds.OrderBy(h => h.Key))
            {
                if (hold.IsJudged)
                    _cells.Add((hold.Start, hold.Start, lane));
                else
                    _decorations++;
            }
            _activeHolds.Clear();
        }

        private StepTimeline BuildTimeline()
        {
            // 마지막 노트 뒤의 블록(곡이 끝난 뒤에 숨겨 둔 장식 등)은 시간표에 넣지 않는다
            double lastNoteMs = _cells.Count > 0 ? _cells.Max(c => Math.Max(c.Start.Ms, c.End.Ms)) : double.PositiveInfinity;
            var timeline = new StepTimeline();
            foreach (var b in _blocks)
            {
                if (!b.IsSkip && b.Rows > 0 && b.StartMs <= lastNoteMs)
                    timeline.Append(b.Index, b.StartMs, b.Bpm, b.MsPerLine, b.PosPerLine, b.Rows);
            }
            return timeline;
        }

        public ParsedChart ToChart(string songId, string chartName, int nLanes)
        {
            var timeline = BuildTimeline();
            var bpmEvents = BuildBpmEvents(timeline);

            // 같은 시각·같은 레인은 파일에 적힌 순서를 지킨다(List.Sort는 순서를 뒤섞는다)
            List<ParsedNote> notes = [.. _cells
                .Select(c =>
                {
                    double endMs = Math.Max(c.Start.Ms, c.End.Ms);
                    return new ParsedNote(
                        c.Start.Ms / 1000.0,
                        endMs / 1000.0,
                        timeline.PositionOf(c.Start.Block, c.Start.Row, c.Start.Ms),
                        timeline.PositionOf(c.End.Block, c.End.Row, endMs),
                        c.Lane);
                })
                .OrderBy(n => n.TimeSec)
                .ThenBy(n => n.LaneIndex)];

            double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;
            int holds = notes.Count(n => n.IsHold);
            if (_decorations > 0 || _items > 0)
                Preview.AppendLine($"내보내지 않음: 판정 없는 장식 {_decorations}개, 아이템·특수 칸 {_items}개");
            Preview.AppendLine($"Total Notes: {notes.Count} (Tap={notes.Count - holds}, Hold={holds}), Duration={durationSec:0.0}s");

            return new ParsedChart(songId, chartName, nLanes, bpmEvents[0].Bpm, durationSec, notes, bpmEvents, Preview.ToString());
        }
    }

    private static List<BpmEvent> BuildBpmEvents(StepTimeline timeline)
    {
        var events = new List<BpmEvent>();
        foreach (var k in timeline.Knots)
        {
            if (events.Count == 0 || Math.Abs(k.Bpm - events[^1].Bpm) > 0.0005)
                events.Add(new BpmEvent(k.Ms / 1000.0, k.Pos, k.Bpm));
        }

        if (events.Count == 0)
            events.Add(new BpmEvent(0, 0, 120.0));
        return events;
    }
}
