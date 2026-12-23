using Hwa.Jackets;

namespace PiuRiseBmsViewer.Models;

public sealed record SongEntry(
    string Id,
    string Title,
    string DataAssetsDir,
    IReadOnlyList<ChartSlot> Charts,
    string? CoverBundlePath = null,
    string? AudioFilePath = null
)
{
    /// <summary>게임의 곡 표에 있는 제목(한국어)과 영문 제목·아티스트. 표를 읽지 못하면 null이다. BMS에는 쓰지 않는다.</summary>
    public string? GameTitle { get; init; }
    public string? EnglishTitle { get; init; }
    public string? Artist { get; init; }

    /// <summary>곡 목록에 보일 자켓. 상세 화면의 커버와 같은 그림이다.</summary>
    public JacketRef? Jacket => CoverBundlePath != null ? new JacketRef(CoverBundlePath, string.Empty) : null;

    public string ListTitle =>
        string.IsNullOrWhiteSpace(GameTitle) ? Title
        : string.IsNullOrWhiteSpace(EnglishTitle) || EnglishTitle == GameTitle ? GameTitle
        : $"{GameTitle} ({EnglishTitle})";
}

public sealed record ChartSlot(
    string Name,
    string Mode,
    int Level,
    string EncryptedStepPath
);

public sealed record BpmEvent(
    double TimeSec,
    double MeasureBeat,
    double Bpm
);

public sealed record ParsedNote(
    double TimeSec,
    double EndTimeSec,
    double MeasureBeat,
    double EndMeasureBeat,
    int LaneIndex
)
{
    public bool IsHold => EndTimeSec > TimeSec + 0.001;
}

public sealed record ParsedChart(
    string SongId,
    string ChartName,
    int LaneCount,
    double InitialBpm,
    double DurationSec,
    IReadOnlyList<ParsedNote> Notes,
    IReadOnlyList<BpmEvent> BpmEvents,
    string RawPreviewText
)
{
    public int TapCount => Notes.Count(n => !n.IsHold);
    public int HoldCount => Notes.Count(n => n.IsHold);
}
