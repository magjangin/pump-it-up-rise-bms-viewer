namespace PiuRiseBmsViewer.Parsers;

/// <summary>
/// NX20 블록(절대 시작 시각을 가진 구간)을 BMS가 표현할 수 있는 "마디 위치 + BPM" 시간표로 이어 붙인다.
/// - 블록 시작은 항상 BMS 격자(1/768마디) 위에 둔다. BPM 변경이 격자에서 밀리면 뒤가 모두 어긋난다.
/// - 앞 블록이 끝난 뒤 쉬는 시간(msGap)은 1/48마디 단위의 빈 박자로 바꾼다.
/// - 앞 블록이 끝나기 전에 시작하는 블록(겹침·되감기)은 시작 시각에서 앞 구간을 잘라 잇는다.
/// - 격자에 맞추느라 생긴 오차는 그 구간의 BPM으로 흡수한다. 1ms 이하는 고치지 않고 다음 이음새로 넘긴다
///   (시계는 BMS로 다시 읽은 시각 기준이라 쌓이지 않는다).
/// Rust판 src-tauri/src/step_timeline.rs와 같은 계산이어야 한다.
/// </summary>
internal sealed class StepTimeline
{
    private const double SeamToleranceMs = 1.0;
    private const double RestGrid = 48.0;
    private const double FineGrid = 768.0;
    private const double MsPerMeasure = 240000.0;

    /// <summary>Ms: BMS로 다시 읽었을 때의 시각, Pos: 마디 위치, Bpm: 여기부터의 BPM.</summary>
    internal readonly record struct Knot(double Ms, double Pos, double Bpm);

    private sealed record Placed(double StartMs, double Pos, double Bpm, double MsPerLine, double PosPerLine, int Rows)
    {
        public double UntilMs { get; set; } = double.PositiveInfinity;
        public double RowMs(double row) => StartMs + row * MsPerLine;
        public double RowPos(double row) => Pos + row * PosPerLine;
    }

    private readonly List<Knot> _knots = [];
    private readonly Dictionary<int, Placed> _placed = [];
    private Placed? _tail;

    public IReadOnlyList<Knot> Knots => _knots;

    /// <summary>시간이 흐르는 블록을 파일에 적힌 순서대로 잇는다. 건너뛰기 블록은 넣지 않는다.</summary>
    public void Append(int blockIndex, double startMs, double bpm, double msPerLine, double posPerLine, int rows)
    {
        double clock = startMs, pos = 0.0;
        if (_tail is { } tail && startMs > tail.StartMs + SeamToleranceMs)
        {
            (clock, pos) = JoinAfter(tail, startMs);
            tail.UntilMs = startMs - SeamToleranceMs;
        }
        else if (_tail != null)
        {
            // 앞 블록보다 먼저(또는 같은 때) 시작한다: 이미 놓은 구간을 시작 시각까지 걷어 낸다
            while (_knots.Count > 0 && _knots[^1].Ms >= startMs - SeamToleranceMs)
            {
                (clock, pos) = (_knots[^1].Ms, _knots[^1].Pos);
                _knots.RemoveAt(_knots.Count - 1);
            }
            foreach (var p in _placed.Values)
                p.UntilMs = Math.Min(p.UntilMs, startMs - SeamToleranceMs);
            if (_knots.Count == 0)
            {
                clock = startMs;
            }
            else if (Math.Abs(clock - startMs) > SeamToleranceMs)
            {
                var from = _knots[^1];
                pos = AtLeastOneCell(from.Pos, Snap(from.Pos + (startMs - from.Ms) * from.Bpm / MsPerMeasure, FineGrid));
                clock = Fit(from.Ms, from.Pos, from.Bpm, startMs, pos);
            }
        }

        SetBpm(clock, pos, bpm);
        _tail = new Placed(clock, pos, bpm, msPerLine, posPerLine, rows);
        _placed[blockIndex] = _tail;
    }

    /// <summary>블록의 줄 위치. 뒤 블록에 잘린 줄과 건너뛰기 블록은 시각으로 찾는다.</summary>
    public double PositionOf(int blockIndex, int row, double ms) =>
        _placed.TryGetValue(blockIndex, out var p) && ms < p.UntilMs ? p.RowPos(row) : PositionAt(ms);

    private double PositionAt(double ms)
    {
        if (_knots.Count == 0) return 0.0;
        var knot = _knots[0];
        foreach (var k in _knots)
        {
            if (Math.Abs(k.Ms - ms) <= SeamToleranceMs) return k.Pos;
            if (k.Ms > ms) break;
            knot = k;
        }
        return knot.Pos + (ms - knot.Ms) * knot.Bpm / MsPerMeasure;
    }

    /// <summary>앞 블록의 끝(또는 잘린 자리)에서 startMs까지 이어, 새 블록이 놓일 시각과 위치를 구한다.</summary>
    private (double Clock, double Pos) JoinAfter(Placed tail, double startMs)
    {
        double naturalEnd = tail.RowMs(tail.Rows);
        bool isCut = startMs < naturalEnd - tail.MsPerLine * 0.5;
        bool hasGap = startMs > naturalEnd + tail.MsPerLine * 0.5;
        double playedRows = isCut ? (startMs - tail.StartMs) / tail.MsPerLine : tail.Rows;

        // BPM을 바꿔 오차를 흡수할 수 있는 마지막 줄: 이미 지난 줄이면서 격자 위에 있어야 한다
        int anchor = Math.Max(0, (int)Math.Ceiling(playedRows - 1e-6) - 1);
        while (anchor > 0 && !IsOnGrid(tail.RowPos(anchor)))
            anchor--;

        double fromPos = Snap(tail.RowPos(anchor), FineGrid);
        double pos = AtLeastOneCell(fromPos, Snap(tail.RowPos(playedRows), FineGrid));
        double clock = Fit(tail.RowMs(anchor), fromPos, tail.Bpm, hasGap ? naturalEnd : startMs, pos);
        if (!hasGap)
            return (clock, pos);

        SetBpm(clock, pos, tail.Bpm);
        double rest = (startMs - clock) * tail.Bpm / MsPerMeasure;
        double next = Snap(pos + rest, RestGrid);
        if (next - pos < rest * 0.5)
            next = AtLeastOneCell(pos, Snap(pos + rest, FineGrid));
        return (Fit(clock, pos, tail.Bpm, startMs, next), next);
    }

    /// <summary>두 위치 사이가 걸리는 시간을 toMs에 맞춘다. 1ms 넘게 어긋날 때만 BPM을 바꾸고, BMS로 읽었을 때의 도착 시각을 돌려준다.</summary>
    private double Fit(double fromMs, double fromPos, double bpm, double toMs, double toPos)
    {
        double measureMs = (toPos - fromPos) * MsPerMeasure;
        double clock = fromMs + measureMs / bpm;
        if (Math.Abs(clock - toMs) <= SeamToleranceMs || toMs <= fromMs)
            return clock;

        // BMS 출력 자릿수(0.###)로 반올림한 BPM으로 시계를 맞춘다
        double fitted = Math.Round(measureMs / (toMs - fromMs), 3, MidpointRounding.AwayFromZero);
        if (!double.IsFinite(fitted) || fitted <= 0)
            return clock;
        SetBpm(fromMs, fromPos, fitted);
        return fromMs + measureMs / fitted;
    }

    private void SetBpm(double ms, double pos, double bpm)
    {
        if (_knots.Count > 0 && Math.Abs(_knots[^1].Pos - pos) < 1e-9)
            _knots[^1] = _knots[^1] with { Bpm = bpm };
        else
            _knots.Add(new Knot(ms, pos, bpm));
    }

    private static double Snap(double pos, double grid) => Math.Round(pos * grid, MidpointRounding.AwayFromZero) / grid;

    private static double AtLeastOneCell(double fromPos, double pos) => Math.Max(pos, fromPos + 1.0 / FineGrid);

    private static bool IsOnGrid(double pos) => Math.Abs(pos * FineGrid - Math.Round(pos * FineGrid)) < 1e-6;
}
