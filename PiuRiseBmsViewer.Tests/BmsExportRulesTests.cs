using System.Globalization;
using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Parsers;
using PiuRiseBmsViewer.Services;
using Xunit;

namespace PiuRiseBmsViewer.Tests;

public sealed class BmsExportRulesTests
{
    [Fact]
    public void Export_WritesFirstBlockMsStartAsNegativeEditorOffset()
    {
        // 첫 블록이 오디오 750ms에서 시작, 150 BPM, 한 줄 = 1박
        byte[] nx20 = BuildNx20(msStart: 750f, bpm: 150f, beatPerLine: 1f, rows:
        [
            [0x43, 0, 0, 0, 0],
            [0, 0, 0x43, 0, 0],
        ]);
        var chart = Nx20Parser.Parse("1001", "S10", nx20);
        var result = BmsExporter.Export(chart);

        Assert.Contains("#BMSEDITER_OFFSET -750" + Environment.NewLine, result.Text);
        foreach (var n in chart.Notes)
            Assert.Equal(result.OffsetMs / 1000.0, BmsExporter.ChartSecondsAt(150.0, [], n.MeasureBeat) - n.TimeSec, 6);
    }

    [Fact]
    public void Export_OmitsOffsetWhenChartStartsAtZero()
    {
        byte[] nx20 = BuildNx20(msStart: 0f, bpm: 150f, beatPerLine: 1f, rows: [[0x43, 0, 0, 0, 0]]);
        Assert.DoesNotContain("#BMSEDITER_OFFSET", BmsExporter.ToBms(Nx20Parser.Parse("1001", "S10", nx20)));
    }

    [Fact]
    public void Export_KeepsHoldEndWhenNextHoldStartsOnSameTick()
    {
        var notes = new List<ParsedNote>
        {
            new(0.0, 0.8, 0.0, 0.5, 0),
            new(0.8, 1.6, 0.5, 1.0, 0),
        };
        var result = BmsExporter.Export(new ParsedChart("1001", "S10", 5, 150.0, 2.0, notes, [new BpmEvent(0, 0, 150.0)], "raw"));
        var events = BmsTestReader.Events(result.Text, "16");

        Assert.Equal(0, result.MergedNotes);
        Assert.Equal(["02", "03", "02", "03"], events.Select(e => e.Code).ToArray());
        Assert.Equal(0.5, events[1].Beat, 6);
        Assert.InRange(events[2].Beat - 0.5, 1e-9, 1.0 / 768 + 1e-9);
    }

    [Fact]
    public void Export_KeepsSimultaneousNotesAndReportsOnlyWhatDoesNotFit()
    {
        ParsedNote tap = new(0.4, 0.4, 0.25, 0.25, 1);
        BmsExportResult Run(int count) => BmsExporter.Export(new ParsedChart(
            "1001", "S10", 5, 150.0, 2.0, Enumerable.Repeat(tap, count).ToList(), [new BpmEvent(0, 0, 150.0)], "raw"));

        Assert.Equal(0, Run(2).MergedNotes); // 두 번째는 1/768마디 옆 칸
        var result = Run(4);
        Assert.Equal(1, result.MergedNotes);
        Assert.Contains("1개 노트가 겹쳐 합쳐졌습니다", result.WarningText);
    }

    [Theory]
    [InlineData("S10|HalfDouble", "S10_HalfDouble")]
    [InlineData("LPT1.bms", "_LPT1.bms")]
    [InlineData("CONIN$", "_CONIN$")]
    [InlineData("conout$.bms", "_conout$.bms")]
    [InlineData("bad\u007fname", "bad_name")]
    [InlineData(" . ", "fallback")]
    public void Sanitize_ProducesWindowsSafeNames(string input, string expected)
    {
        Assert.Equal(expected, FileNameSanitizer.Sanitize(input, "fallback"));
    }

    [Fact]
    public void Sanitize_DoesNotSplitSurrogatePairAtMaxLength()
    {
        string input = new string('a', 119) + "\U0001F3B5";
        string sanitized = FileNameSanitizer.Sanitize(input);
        Assert.Equal(119, sanitized.Length);
        Assert.False(char.IsHighSurrogate(sanitized[^1]));
    }

    [Fact]
    public void MakeUniqueFileName_AppendsCounter()
    {
        var used = FileNameSanitizer.CreateNameSet();
        Assert.Equal("S10.bms", FileNameSanitizer.MakeUniqueFileName("S10", ".bms", used));
        Assert.Equal("s10 (2).bms", FileNameSanitizer.MakeUniqueFileName("s10", ".bms", used));
    }

    [Fact]
    public void BmsEventGrid_KeepsShortHoldRollsAtExactFinePositions()
    {
        // 1028 HalfDouble 19: 1/256마디 간격, 길이 1/384마디 홀드 연타. 192분할로 반올림하면 넷 중 하나가 사라졌다
        var grid = new BmsEventGrid();
        for (int i = 0; i < 256; i++)
            Assert.True(grid.PlaceHold(i * 3 / 768.0, (i * 3 + 2) / 768.0, "26", "02", "03"));
        Assert.Equal(0, grid.MergedCount);

        var sb = new System.Text.StringBuilder();
        grid.AppendLines(sb);
        string cells = sb.ToString().Trim()["#00026:".Length..];
        Assert.Equal(string.Concat(Enumerable.Repeat("020003", 256)), cells);
    }

    [Fact]
    public void BmsEventGrid_RejectsNonFiniteAndOverflowBeats()
    {
        var grid = new BmsEventGrid();
        Assert.False(grid.PlaceTap(double.NaN, "16", "01"));
        Assert.False(grid.PlaceTap(double.PositiveInfinity, "16", "01"));
        Assert.False(grid.PlaceTap(double.MaxValue, "16", "01"));
        Assert.False(grid.PlaceHold(0.0, double.NaN, "16", "02", "03"));
        Assert.Equal(4, grid.MergedCount);

        var sb = new System.Text.StringBuilder();
        grid.AppendLines(sb);
        Assert.Equal(string.Empty, sb.ToString());
    }

    [Fact]
    public void BmsExporter_GuardsInvalidInitialAndChangeBpms()
    {
        var chart = new ParsedChart(
            "1001",
            "S10",
            5,
            0.0,
            1.0,
            [new ParsedNote(0.0, 0.0, 0.0, 0.0, 0)],
            [new BpmEvent(0.0, 0.0, 0.0), new BpmEvent(0.5, 0.25, 0.0001), new BpmEvent(1.0, 0.5, double.NaN)],
            "raw");

        string bms = BmsExporter.ToBms(chart);
        Assert.Contains("#BPM 120" + Environment.NewLine, bms);
        Assert.DoesNotContain("#BPM01", bms);
    }

    [Fact]
    public void BmsExporter_FallsBackWhenInitialBpmRoundsToZeroAndIgnoresNonFiniteMinBeat()
    {
        var chart = new ParsedChart(
            "1001",
            "S10",
            5,
            0.0001,
            1.0,
            [
                new ParsedNote(0.0, 0.0, double.NegativeInfinity, 0.0, 0),
                new ParsedNote(0.0, 0.0, 0.0, 0.0, 1),
            ],
            [new BpmEvent(0.0, 0.0, 0.0001)],
            "raw");

        var result = BmsExporter.Export(chart);
        Assert.Contains("#BPM 120" + Environment.NewLine, result.Text);
        Assert.Contains("#00011:01" + Environment.NewLine, result.Text);
        Assert.Equal(1, result.MergedNotes);
    }

    [Fact]
    public void BmsExporter_OmitsNonFiniteOffset()
    {
        var chart = new ParsedChart(
            "1001",
            "S10",
            5,
            150.0,
            1.0,
            [new ParsedNote(0.0, 0.0, 0.0, 0.0, 0)],
            [new BpmEvent(double.PositiveInfinity, 0.0, 150.0)],
            "raw");

        var result = BmsExporter.Export(chart);
        Assert.DoesNotContain("#BMSEDITER_OFFSET", result.Text);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void BmsEventGrid_AppendLinesUsesInvariantCulture()
    {
        var grid = new BmsEventGrid();
        Assert.True(grid.PlaceTap(12.0, "16", "01"));

        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            var sb = new System.Text.StringBuilder();
            grid.AppendLines(sb);
            Assert.Equal("#01216:01" + Environment.NewLine, sb.ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static byte[] BuildNx20(float msStart, float bpm, float beatPerLine, uint[][] rows)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        bw.Write(1);    // version
        bw.Write(5);    // lanes
        bw.Write(0);    // unk1
        bw.Write(0);    // meta count
        bw.Write(1);    // blocks
        bw.Write(new byte[4]);
        bw.Write(0);
        bw.Write(1);    // divs
        bw.Write(msStart);
        bw.Write(bpm);
        bw.Write(beatPerLine);
        bw.Write(0f);   // msGap
        bw.Write(1f);   // speed
        bw.Write((byte)1);
        bw.Write((byte)4);
        bw.Write((byte)0);
        bw.Write((byte)0);
        bw.Write(0);    // note offset
        bw.Write(rows.Length);
        foreach (var row in rows)
            foreach (uint w in row)
                bw.Write(w);
        bw.Flush();
        return ms.ToArray();
    }
}

internal static class BmsTestReader
{
    public static List<(double Beat, string Code)> Events(string bms, string channel)
    {
        var list = new List<(double Beat, string Code)>();
        foreach (var raw in bms.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length < 8 || line[0] != '#' || line[6] != ':' || line.Substring(4, 2) != channel) continue;
            if (!int.TryParse(line.AsSpan(1, 3), NumberStyles.None, CultureInfo.InvariantCulture, out int measure)) continue;
            string data = line[7..];
            int count = data.Length / 2;
            for (int i = 0; i < count; i++)
            {
                string code = data.Substring(i * 2, 2);
                if (code != "00")
                    list.Add((measure + (double)i / count, code));
            }
        }
        return list.OrderBy(e => e.Beat).ToList();
    }
}
