using System.Globalization;
using System.Text;
using PiuRiseBmsViewer.Models;

namespace PiuRiseBmsViewer.Services;

/// <summary>
/// PUMP IT UP RISE NX20 파싱 결과를 #BMSEDITER_PROFILE pump_it_up_rise 규격(.bms)으로 변환한다.
/// - 1P 5키: 16(↙), 11(↖), 12(◎), 13(↗), 14(↘)
/// - 2P 5키 (Double/HalfDouble): 26, 21, 22, 23, 24
/// </summary>
public static class BmsExporter
{
    private const int TicksPerMeasure = 192;
    private static readonly string[] LaneChannels = ["16", "11", "12", "13", "14", "26", "21", "22", "23", "24"];

    public static string ToBms(ParsedChart chart, string? titleOverride = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("*---------------------- HEADER FIELD");
        sb.AppendLine("#PLAYER 1");
        sb.AppendLine($"#TITLE {titleOverride ?? chart.SongId} [{chart.ChartName}]");
        sb.AppendLine("#SUBTITLE PUMP IT UP RISE");
        sb.AppendLine($"#BPM {chart.InitialBpm.ToString("0.###", CultureInfo.InvariantCulture)}");
        sb.AppendLine("#BMSEDITER_PROFILE pump_it_up_rise");
        sb.AppendLine("#WAV01 tap.wav");
        sb.AppendLine("#WAV02 hold_start.wav");
        sb.AppendLine("#WAV03 hold_end.wav");

        var bpmIds = new Dictionary<double, string>();
        int nextBpmIdx = 1;
        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.ContainsKey(rounded)) continue;
            string id = nextBpmIdx.ToString("X2");
            bpmIds[rounded] = id;
            sb.AppendLine($"#BPM{id} {rounded.ToString("0.###", CultureInfo.InvariantCulture)}");
            nextBpmIdx++;
            if (nextBpmIdx > 255) break;
        }

        sb.AppendLine();
        sb.AppendLine("*---------------------- MAIN DATA FIELD");

        var eventsByMeasure = new SortedDictionary<(int Measure, string Channel), string[]>();

        void PlaceEvent(double beat, string channel, string code)
        {
            if (beat < 0) beat = 0;
            int measure = (int)Math.Floor(beat);
            int tick = (int)Math.Round((beat - measure) * TicksPerMeasure);
            if (tick >= TicksPerMeasure)
            {
                measure++;
                tick -= TicksPerMeasure;
            }
            var key = (measure, channel);
            if (!eventsByMeasure.TryGetValue(key, out var arr))
            {
                arr = new string[TicksPerMeasure];
                Array.Fill(arr, "00");
                eventsByMeasure[key] = arr;
            }
            arr[tick] = code;
        }

        foreach (var ev in chart.BpmEvents.Skip(1))
        {
            double rounded = Math.Round(ev.Bpm, 3);
            if (bpmIds.TryGetValue(rounded, out var id))
                PlaceEvent(ev.MeasureBeat, "08", id);
        }

        foreach (var note in chart.Notes)
        {
            if (note.LaneIndex < 0 || note.LaneIndex >= LaneChannels.Length) continue;
            string ch = LaneChannels[note.LaneIndex];
            if (note.IsHold)
            {
                PlaceEvent(note.MeasureBeat, ch, "02");
                PlaceEvent(note.EndMeasureBeat, ch, "03");
            }
            else
            {
                PlaceEvent(note.MeasureBeat, ch, "01");
            }
        }

        foreach (var ((measure, channel), arr) in eventsByMeasure)
        {
            int step = GcdAll(arr);
            sb.Append($"#{measure:D3}{channel}:");
            for (int i = 0; i < TicksPerMeasure; i += step)
                sb.Append(arr[i]);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private static int GcdAll(string[] arr)
    {
        int g = TicksPerMeasure;
        for (int i = 0; i < arr.Length; i++)
            if (arr[i] != "00") g = Gcd(g, i);
        return Math.Max(1, g);
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }
}
