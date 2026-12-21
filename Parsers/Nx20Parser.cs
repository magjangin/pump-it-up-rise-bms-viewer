using System.Text;
using PiuRiseBmsViewer.Models;

namespace PiuRiseBmsViewer.Parsers;

public static class Nx20Parser
{
    private const int MaxLanes = 64;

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

        var bpmEvents = new List<BpmEvent>();
        var notes = new List<ParsedNote>();
        var activeHolds = new Dictionary<int, (double StartSec, double StartBeat)>();
        double curMeasureBeat = 0.0;
        double lastBpm = -1.0;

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
                double effBpl = float.IsFinite(beatPerLine) && beatPerLine > 0
                    ? beatPerLine
                    : (nBeatSplit > 0 ? 1.0 / nBeatSplit : 0.25);
                double msPerLine = 60000.0 / effBpm * effBpl;
                if (!double.IsFinite(msPerLine))
                    msPerLine = 0.0;

                if (hasValidBpm && Math.Abs(bpm - lastBpm) > 0.001)
                {
                    bpmEvents.Add(new BpmEvent(msStart / 1000.0, curMeasureBeat, bpm));
                    lastBpm = bpm;
                }

                rawSb.AppendLine($"Block {bi}.{di}: msStart={msStart:0.#}, BPM={bpm:0.##}, split={nBeatSplit}, bpl={effBpl:0.###}, rows={nRows}");

                int rowsRead = 0;
                for (int r = 0; r < nRows && ms.Position + 4 <= data.Length; r++)
                {
                    rowsRead++;
                    double rowSec = (msStart + r * msPerLine) / 1000.0;
                    double rowBeat = curMeasureBeat + (r * effBpl) / 4.0;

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

                        if (typ == 0) continue;

                        if (lng == 4) // LongStart
                        {
                            activeHolds[lane] = (rowSec, rowBeat);
                        }
                        else if (lng == 12) // LongEnd
                        {
                            if (activeHolds.Remove(lane, out var start))
                                notes.Add(new ParsedNote(start.StartSec, rowSec, start.StartBeat, rowBeat, lane));
                            else
                                notes.Add(new ParsedNote(rowSec, rowSec, rowBeat, rowBeat, lane));
                        }
                        else if (lng == 8) // LongMiddle
                        {
                            // 홀드 몸통은 스킵
                        }
                        else // Tap
                        {
                            notes.Add(new ParsedNote(rowSec, rowSec, rowBeat, rowBeat, lane));
                        }
                    }
                }

                curMeasureBeat += (rowsRead * effBpl) / 4.0;
            }
        }

        // 미종료 홀드는 단타로 마무리
        foreach (var (lane, start) in activeHolds)
            notes.Add(new ParsedNote(start.StartSec, start.StartSec, start.StartBeat, start.StartBeat, lane));

        notes.Sort((a, b) =>
        {
            int cmp = a.TimeSec.CompareTo(b.TimeSec);
            return cmp != 0 ? cmp : a.LaneIndex.CompareTo(b.LaneIndex);
        });

        if (bpmEvents.Count == 0)
            bpmEvents.Add(new BpmEvent(0, 0, 120.0));

        double durationSec = notes.Count > 0 ? notes.Max(n => Math.Max(n.TimeSec, n.EndTimeSec)) : 0.0;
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
