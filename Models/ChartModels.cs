namespace PiuRiseBmsViewer.Models;

public sealed record SongEntry(
    string Id,
    string Title,
    string DataAssetsDir,
    IReadOnlyList<ChartSlot> Charts,
    string? CoverBundlePath = null,
    string? AudioFilePath = null
);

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
