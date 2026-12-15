using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Services;
using Xunit;

namespace PiuRiseBmsViewer.Tests;

public sealed class PiuRiseCoreTests
{
    [Fact]
    public void GetHashStr_IsDeterministicAndNonEmpty()
    {
        var h1 = PiuRiseCrypto.GetHashStr("step_", "1001_S10");
        var h2 = PiuRiseCrypto.GetHashStr("step_", "1001_S10");
        var h3 = PiuRiseCrypto.GetHashStr("step_", "1001_S11");

        Assert.False(string.IsNullOrWhiteSpace(h1));
        Assert.Equal(h1, h2);
        Assert.NotEqual(h1, h3);
    }

    [Fact]
    public void BmsExporter_WritesHeaderAndDistinguishesTapVsHold()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.0, 0.0, 0.0, 0),
            new(0.5, 1.5, 0.25, 0.75, 2)
        };
        var bpms = new List<BpmEvent> { new(0.0, 0.0, 150.0) };
        var chart = new ParsedChart("1001", "S10", 5, 150.0, 2.0, notes, bpms, "raw");

        Assert.Equal(1, chart.TapCount);
        Assert.Equal(1, chart.HoldCount);

        var bms = BmsExporter.ToBms(chart, "PIU Rise Test");
        Assert.Contains("#TITLE PIU Rise Test", bms);
        Assert.Contains("#BPM 150", bms);
    }
}
