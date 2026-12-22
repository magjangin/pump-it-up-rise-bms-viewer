using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Parsers;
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

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(100000, 0, 0)]
    [InlineData(5, -1, 0)]
    [InlineData(5, 100000, 0)]
    [InlineData(5, 0, -1)]
    public void Nx20Parser_RejectsInvalidHeaderCounts(int lanes, int metaCount, int blockCount)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        bw.Write(1);          // version
        bw.Write(lanes);      // nLanes
        bw.Write(0);          // unk1
        bw.Write(metaCount);  // nMeta
        bw.Write(blockCount); // nBlocks
        bw.Flush();

        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", ms.ToArray()));
    }

    [Fact]
    public void Nx20Parser_RejectsNegativeDivsOrRows()
    {
        static byte[] Build(int nDivs, int nRows)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);
            bw.Write("NX20"u8.ToArray());
            bw.Write(1);     // version
            bw.Write(5);     // nLanes
            bw.Write(0);     // unk1
            bw.Write(0);     // nMeta
            bw.Write(1);     // nBlocks
            bw.Write(new byte[4]);
            bw.Write(0);
            bw.Write(nDivs); // nDivs
            if (nDivs > 0)
            {
                bw.Write(0f);    // msStart
                bw.Write(120f);  // bpm
                bw.Write(0.25f); // beatPerLine
                bw.Write(0f);    // msGap
                bw.Write(1f);    // speed
                bw.Write((byte)4);
                bw.Write((byte)4);
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write(0);     // noteOffset
                bw.Write(nRows); // nRows
            }
            bw.Flush();
            return ms.ToArray();
        }

        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", Build(-1, 0)));
        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", Build(1, -1)));
    }

    [Fact]
    public void Nx20Parser_ReadsDivisionMetaPairsBeforeRows()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        bw.Write(2);     // version
        bw.Write(5);     // nLanes
        bw.Write(0);     // unk1
        bw.Write(0);     // nMeta
        bw.Write(2);     // nBlocks

        // Block 0: 2 division metadata pairs before nRows (like code 200 and 999)
        bw.Write(new byte[4]);
        bw.Write(0);
        bw.Write(1);     // nDivs
        bw.Write(0f);    // msStart
        bw.Write(150f);  // bpm
        bw.Write(0.25f); // beatPerLine
        bw.Write(0f);    // msGap
        bw.Write(1f);    // speed
        bw.Write((byte)4);
        bw.Write((byte)4);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write(2);     // nDivMeta
        bw.Write(200); bw.Write(3);
        bw.Write(999); bw.Write(1);
        bw.Write(1);     // actual nRows
        bw.Write(0x43u); bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);

        // Block 1: confirms stream stayed aligned after divMeta
        bw.Write(new byte[4]);
        bw.Write(0);
        bw.Write(1);     // nDivs
        bw.Write(100f);  // msStart
        bw.Write(150f);  // bpm
        bw.Write(0.25f); // beatPerLine
        bw.Write(0f);
        bw.Write(1f);
        bw.Write((byte)4);
        bw.Write((byte)4);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write(0);     // nDivMeta
        bw.Write(1);     // nRows
        bw.Write(0u); bw.Write(0u); bw.Write(0x43u); bw.Write(0u); bw.Write(0u);
        bw.Flush();

        var chart = Nx20Parser.Parse("1001", "S10", ms.ToArray());
        Assert.Equal(2, chart.Notes.Count);
        Assert.Equal(0, chart.Notes[0].LaneIndex);
        Assert.Equal(2, chart.Notes[1].LaneIndex);
        Assert.Contains("divMeta[0.0.0]: key=200, val=3", chart.RawPreviewText);
        Assert.Contains("divMeta[0.0.1]: key=999, val=1", chart.RawPreviewText);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100000)]
    public void Nx20Parser_RejectsInvalidDivisionMetaCount(int nDivMeta)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        bw.Write(2);
        bw.Write(5);
        bw.Write(0);
        bw.Write(0);
        bw.Write(1);
        bw.Write(new byte[4]);
        bw.Write(0);
        bw.Write(1);
        bw.Write(0f);
        bw.Write(120f);
        bw.Write(0.25f);
        bw.Write(0f);
        bw.Write(1f);
        bw.Write((byte)4);
        bw.Write((byte)4);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write(nDivMeta);
        bw.Write(0);
        bw.Flush();

        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", ms.ToArray()));
    }

    [Fact]
    public void Nx20Parser_HandlesNonFiniteFloatsSafely()
    {
        static byte[] Build(float msStart, float bpm, float bpl)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms);
            bw.Write("NX20"u8.ToArray());
            bw.Write(2);
            bw.Write(5);
            bw.Write(0);
            bw.Write(0);
            bw.Write(1);
            bw.Write(new byte[4]);
            bw.Write(0);
            bw.Write(1);
            bw.Write(msStart);
            bw.Write(bpm);
            bw.Write(bpl);
            bw.Write(0f);
            bw.Write(1f);
            bw.Write((byte)4);
            bw.Write((byte)4);
            bw.Write((byte)0);
            bw.Write((byte)0);
            bw.Write(0);
            bw.Write(1);
            bw.Write(0x43u); bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);
            bw.Flush();
            return ms.ToArray();
        }

        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", Build(float.NaN, 120f, 0.25f)));
        Assert.Throws<InvalidDataException>(() => Nx20Parser.Parse("1001", "S10", Build(float.PositiveInfinity, 120f, 0.25f)));

        var chart = Nx20Parser.Parse("1001", "S10", Build(0f, float.PositiveInfinity, float.PositiveInfinity));
        Assert.Equal(120.0, chart.InitialBpm);
        Assert.Single(chart.Notes);
        Assert.True(double.IsFinite(chart.Notes[0].TimeSec));
        Assert.True(double.IsFinite(chart.Notes[0].MeasureBeat));
    }

    [Fact]
    public void Nx20Parser_GuardsExtremeMsPerLineOverflow()
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        bw.Write(2);
        bw.Write(5);
        bw.Write(0);
        bw.Write(0);
        bw.Write(1);
        bw.Write(new byte[4]);
        bw.Write(0);
        bw.Write(1);
        bw.Write(0f);
        bw.Write(1e-38f); // 60000 / bpm * bpl overflows double
        bw.Write(1e38f);
        bw.Write(0f);
        bw.Write(1f);
        bw.Write((byte)4);
        bw.Write((byte)4);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write(0);
        bw.Write(1);
        bw.Write(0x43u); bw.Write(0u); bw.Write(0u); bw.Write(0u); bw.Write(0u);
        bw.Flush();

        var chart = Nx20Parser.Parse("1001", "S10", ms.ToArray());
        Assert.Single(chart.Notes);
        Assert.True(double.IsFinite(chart.Notes[0].TimeSec));
    }
}
