using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Parsers;
using PiuRiseBmsViewer.Services;
using Xunit;

namespace PiuRiseBmsViewer.Tests;

/// <summary>
/// NX20 시간 규칙과 BMS 왕복 시험. Rust판 src-tauri/src/nx20_parser.rs의 timing_* 시험과 같은 값을 쓴다.
/// </summary>
public sealed class Nx20TimingTests
{
    private const uint Tap = 0x43, HoldStart = 0x47, HoldMiddle = 0x4B, HoldEnd = 0x4F;
    private const uint DecorationTap = 0x23, DecorationStart = 0x27, DecorationMiddle = 0x2B, DecorationEnd = 0x2F, Item = 0x41;

    private sealed record Div(float MsStart, float Bpm, byte Split, uint[] Lane0, byte Flags = 0, float BeatPerLine = -1f);

    [Fact]
    public void RestBetweenBlocksIsKept()
    {
        // 826번 곡과 같은 구조: 100 BPM 4분할 4줄(600ms) 뒤 2250ms(3.75박)를 쉰다
        var chart = Parse([new(32, 100, 4, [Tap, 0, 0, 0])], [new(2882, 100, 4, [Tap])]);
        Assert.Equal([0.0, 0.25 + 3.75 / 4], chart.Notes.Select(n => n.MeasureBeat).ToArray());
        Assert.Single(chart.BpmEvents);
        AssertRoundTrip(chart);
    }

    [Fact]
    public void OddRestIsAbsorbedByBpmSoLaterNotesStayOnGrid()
    {
        var chart = Parse([new(0, 120, 4, [Tap, 0, 0, 0])], [new(817, 120, 4, [Tap, 0, Tap, 0])], [new(1317, 150, 4, [Tap])]);
        foreach (var n in chart.Notes)
            Assert.Equal(Math.Round(n.MeasureBeat * 48), n.MeasureBeat * 48, 6);
        AssertRoundTrip(chart);
    }

    [Fact]
    public void SkipBlockTakesNoTime()
    {
        // 건너뛰기 블록의 줄은 모두 같은 시각이고, 다음 블록도 같은 시각에 시작한다
        var chart = Parse([new(0, 120, 4, [Tap, 0, 0, 0])], [new(500, 120, 4, [0, 0, 0, Tap], Flags: 3)], [new(500, 120, 4, [0, Tap])]);
        Assert.Equal([0.0, 0.5, 0.625], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal([0.0, 0.25, 0.3125], chart.Notes.Select(n => n.MeasureBeat).ToArray());
        AssertRoundTrip(chart);
    }

    [Fact]
    public void RowTimeUsesSplitNotBeatPerLine()
    {
        // 10010번 곡: BeatPerLine이 0이어도 2줄이 60000 / (10 x 205) x 2 = 58.5ms를 차지한다
        var chart = Parse([new(0, 205, 10, [Tap, Tap], BeatPerLine: 0)], [new(58.5366f, 205, 10, [Tap])]);
        Assert.Equal(29.268, chart.Notes[1].TimeSec * 1000, 2);
        AssertRoundTrip(chart);
    }

    [Fact]
    public void OverlappingAndRewindingBlocksKeepTheirTimes()
    {
        var chart = Parse([new(0, 120, 4, [Tap, 0, 0, 0, Tap, 0, 0, Tap])], [new(500, 60, 4, [Tap, Tap, 0, 0])], [new(400, 120, 4, [0, 0, Tap, 0])]);
        Assert.Equal([0.0, 0.5, 0.5, 0.65, 0.75, 0.875], chart.Notes.Select(n => Math.Round(n.TimeSec, 4)).ToArray());
        AssertRoundTrip(chart, exceptSameTime: true);
    }

    [Fact]
    public void BlockStartsAreOnTheBmsGrid()
    {
        // 10020번 곡: 1/128박짜리 11.25 BPM 블록이 격자를 벗어나 뒤 BPM 변경을 모두 밀었다
        var divs = new List<Div[]>();
        double ms = 0;
        for (int i = 0; i < 20; i++)
        {
            divs.Add([new((float)ms, 360, 4, [Tap])]);
            ms += 60000.0 / 360 / 4;
            divs.Add([new((float)ms, 11.25f, 128, [0])]);
            ms += 60000.0 / 11.25 / 128;
        }
        divs.Add([new((float)ms, 180, 8, [Tap, 0, Tap])]);
        var chart = Parse([.. divs]);
        foreach (var e in chart.BpmEvents)
            Assert.Equal(Math.Round(e.MeasureBeat * 768), e.MeasureBeat * 768, 6);
        AssertRoundTrip(chart);
    }

    [Fact]
    public void DecorationsAndItemsAreNotNotes()
    {
        var chart = Parse([[new(0, 120, 4, [DecorationTap, Tap, Item, DecorationStart, DecorationMiddle, DecorationEnd, HoldStart, HoldMiddle, HoldEnd])]]);
        Assert.Equal([0.125, 0.75], chart.Notes.Select(n => n.TimeSec).ToArray());
        Assert.Equal(1.0, chart.Notes[1].EndTimeSec, 6);
        Assert.Contains("판정 없는 장식 2개, 아이템·특수 칸 1개", chart.RawPreviewText);

        // 머리만 판정하지 않는 홀드는 몸통을 판정하므로 남긴다
        Assert.Single(Parse([[new(0, 120, 4, [DecorationStart, HoldMiddle, HoldEnd])]]).Notes);
    }

    [Fact]
    public void OnlyTheFirstDivisionIsPlayed()
    {
        var chart = Parse([new(0, 120, 4, [Tap, 0, 0, 0]), new(0, 120, 4, [Tap, Tap, Tap, Tap])], [new(500, 120, 4, [Tap])]);
        Assert.Equal([0.0, 0.25], chart.Notes.Select(n => n.MeasureBeat).ToArray());
    }

    [Fact]
    public void BlocksAfterTheLastNoteAreIgnored()
    {
        // e01번 곡: 곡이 끝나고 100초 뒤에 장식만 든 블록이 있다
        var chart = Parse([new(0, 120, 4, [Tap, Tap])], [new(100250, 240, 4, [DecorationTap])]);
        Assert.Single(chart.BpmEvents);
        Assert.Equal(0.125, chart.DurationSec, 6);
    }

    /// <summary>뽑은 BMS를 다시 읽은 시각이 게임 시각과 1/768마디 + 1ms 안에서 같은지 본다.</summary>
    private static void AssertRoundTrip(ParsedChart chart, bool exceptSameTime = false)
    {
        var bms = BmsExporter.Export(chart);
        Assert.Equal(0, bms.MergedNotes);
        Assert.Empty(bms.Warnings);
        var bpm = chart.BpmEvents.Skip(1).Select(e => (e.MeasureBeat, Math.Round(e.Bpm, 3))).ToList();
        foreach (var n in chart.Notes)
        {
            double sec = BmsExporter.ChartSecondsAt(Math.Round(chart.InitialBpm, 3), bpm, n.MeasureBeat) - bms.OffsetMs / 1000.0;
            Assert.Equal(n.TimeSec, sec, 0.0015);
        }

        var events = BmsTestReader.Events(bms.Text, "16").Where(e => e.Code is "01" or "02").Select(e => e.Beat).ToList();
        Assert.Equal(chart.Notes.Count, events.Count);
        if (exceptSameTime) return;
        foreach (var (beat, note) in events.Zip(chart.Notes))
            Assert.InRange(Math.Abs(beat - note.MeasureBeat), 0, 1.0 / 384 + 1e-9);
    }

    private static ParsedChart Parse(params Div[][] blocks)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write("NX20"u8.ToArray());
        foreach (int v in new[] { 2, 5, 0, 0, blocks.Length })
            bw.Write(v);
        foreach (var divs in blocks)
        {
            bw.Write(new byte[4]);
            bw.Write(0);
            bw.Write(divs.Length);
            foreach (var d in divs)
            {
                foreach (float f in new[] { d.MsStart, d.Bpm, d.BeatPerLine < 0 ? 1f / d.Split : d.BeatPerLine, 0f, 1f })
                    bw.Write(f);
                bw.Write(new byte[] { d.Split, 4, d.Flags, 0 });
                bw.Write(0);
                bw.Write(d.Lane0.Length);
                foreach (uint w in d.Lane0)
                {
                    if (w == 0)
                    {
                        bw.Write(0x80u);
                        continue;
                    }
                    bw.Write(w);
                    for (int i = 1; i < 5; i++) bw.Write(0u);
                }
            }
        }
        bw.Flush();
        return Nx20Parser.Parse("1001", "S10", ms.ToArray());
    }
}
