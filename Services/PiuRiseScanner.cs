using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Parsers;

namespace PiuRiseBmsViewer.Services;

public static class PiuRiseScanner
{
    public const long MaxResourceBytes = 512L * 1024 * 1024;
    private static readonly string[] Modes = ["Single", "HalfDouble", "Double"];
    public static string GetDefaultGamePath() =>
        Directory.Exists(@"H:\pump it up hwa")
            ? @"H:\pump it up hwa"
            : @"H:\steam\steamapps\common\PUMP IT UP RISE";

    public static IReadOnlyList<SongEntry> ScanSongs(string gameRoot)
    {
        if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot))
            return [];

        string dataDir = Path.Combine(gameRoot, "PUMP IT UP RISE_Data");
        string dataAssetsDir = Path.Combine(dataDir, "DataAssets");
        string aaDir = Path.Combine(dataDir, "StreamingAssets", "aa", "StandaloneWindows64");
        if (!Directory.Exists(dataAssetsDir) || !Directory.Exists(aaDir))
            return [];

        // DataAssets 파일 해시 집합을 1회만 로드해 O(1) 조회
        var existingHashes = new HashSet<string>(
            Directory.EnumerateFiles(dataAssetsDir)
                .Select(Path.GetFileName)
                .Where(n => n != null && !n.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))!,
            StringComparer.OrdinalIgnoreCase);

        var titles = PiuRiseTitles.Load(aaDir);
        var songs = new List<SongEntry>();
        foreach (var dir in Directory.GetDirectories(aaDir, "preview_assets_*"))
        {
            string dirName = Path.GetFileName(dir);
            string songId = dirName["preview_assets_".Length..];
            if (string.IsNullOrWhiteSpace(songId)) continue;

            var charts = new List<ChartSlot>();
            foreach (var mode in Modes)
            {
                for (int lv = 1; lv <= 28; lv++)
                {
                    string stepKey = $"{songId}_{mode}_{lv}";
                    string hash = PiuRiseCrypto.GetHashStr("STEP", stepKey);
                    if (existingHashes.Contains(hash))
                    {
                        charts.Add(new ChartSlot(
                            $"{mode}_{lv}",
                            mode,
                            lv,
                            Path.Combine(dataAssetsDir, hash)));
                    }
                }
            }

            if (charts.Count == 0) continue;

            string audioHash = PiuRiseCrypto.GetHashStr("AUDIO", songId);
            string? audioPath = existingHashes.Contains(audioHash)
                ? Path.Combine(dataAssetsDir, audioHash)
                : null;

            // 21곡은 preview_*.bundle이 1KB짜리 빈 번들이고 그림이 preview1_*.bundle에 들어 있어, 큰 쪽을 쓴다.
            string? coverBundle = new DirectoryInfo(dir).EnumerateFiles("preview*.bundle")
                .Where(f => !f.Name.StartsWith("previewvideo_", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Length)
                .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault()?.FullName;

            var title = titles.GetValueOrDefault(songId);
            songs.Add(new SongEntry(songId, $"Song {songId}", dataAssetsDir, charts, coverBundle, audioPath)
            {
                GameTitle = title?.Korean,
                EnglishTitle = title?.English,
                Artist = title?.Artist,
            });
        }

        // 숫자 ID부터 차례대로, "13a3"처럼 글자가 섞인 ID는 그 뒤에 둔다.
        return songs
            .OrderBy(s => int.TryParse(s.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue)
            .ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static ParsedChart LoadChart(SongEntry song, ChartSlot slot)
    {
        byte[] decrypted = PiuRiseCrypto.DecryptFile(slot.EncryptedStepPath);
        return Nx20Parser.Parse(song.Id, slot.Name, decrypted);
    }

    public static (int Width, int Height, byte[] Bgra)? LoadCoverBgra(SongEntry song)
    {
        if (string.IsNullOrWhiteSpace(song.CoverBundlePath) || !File.Exists(song.CoverBundlePath))
            return null;

        var am = new AssetsManager();
        try
        {
            using var fs = File.OpenRead(song.CoverBundlePath);
            var bun = am.LoadBundleFile(fs, song.CoverBundlePath, unpackIfPacked: true);
            if (bun == null) return null;
            var afile = am.LoadAssetsFileFromBundle(bun, 0, loadDeps: false);
            if (afile == null) return null;
            var texInfo = afile.file.GetAssetsOfType(AssetClassID.Texture2D).FirstOrDefault();
            if (texInfo == null) return null;

            var bf = am.GetBaseField(afile, texInfo);
            if (bf == null) return null;

            var tex = TextureFile.ReadTextureFile(bf);
            int w = tex.m_Width;
            int h = tex.m_Height;
            if (w <= 0 || h <= 0 || w > 16384 || h > 16384)
                return null;
            long strideL = (long)w * 4;
            if (strideL <= 0 || strideL > int.MaxValue || strideL > MaxResourceBytes || h > MaxResourceBytes / strideL)
                return null;
            if (tex.m_StreamData.offset > long.MaxValue || tex.m_StreamData.size > MaxResourceBytes)
                return null;

            byte[] rawTex = tex.FillPictureData(afile);
            if (rawTex == null || rawTex.Length == 0)
                return null;

            byte[] bgra = tex.DecodeTextureRaw(rawTex, useBgra: true);
            if (bgra == null || bgra.Length == 0 || (long)h * strideL > bgra.Length)
                return null;

            int stride = (int)strideL;
            byte[] rowBuf = ArrayPool<byte>.Shared.Rent(stride);
            try
            {
                for (int y = 0; y < h / 2; y++)
                {
                    int topOffset = y * stride;
                    int bottomOffset = (h - 1 - y) * stride;
                    Buffer.BlockCopy(bgra, topOffset, rowBuf, 0, stride);
                    Buffer.BlockCopy(bgra, bottomOffset, bgra, topOffset, stride);
                    Buffer.BlockCopy(rowBuf, 0, bgra, bottomOffset, stride);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(rowBuf);
            }
            return (w, h, bgra);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[PiuRiseScanner] 커버 디코딩 실패 ({song.Id}): {ex.Message}");
            return null;
        }
        finally
        {
            am.UnloadAll(true);
        }
    }

    public static (byte[] Bytes, string Ext)? ExtractAudioBytes(SongEntry song)
    {
        if (string.IsNullOrWhiteSpace(song.AudioFilePath) || !File.Exists(song.AudioFilePath))
            return null;

        try
        {
            long audioLen = new FileInfo(song.AudioFilePath).Length;
            if (audioLen <= 0 || audioLen > MaxResourceBytes)
                return null;
            byte[] dec = PiuRiseCrypto.DecryptFile(song.AudioFilePath);
            string ext = "mp3";
            if (dec.Length >= 4)
            {
                if (dec[0] == 'O' && dec[1] == 'g' && dec[2] == 'g' && dec[3] == 'S') ext = "ogg";
                else if (dec[0] == 'R' && dec[1] == 'I' && dec[2] == 'F' && dec[3] == 'F') ext = "wav";
            }
            return (dec, ext);
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"[PiuRiseScanner] 오디오 추출 실패 ({song.Id}): {ex.Message}");
            return null;
        }
    }

    public static void RunVerifyCli(string gameRoot, string songId)
    {
        var songs = ScanSongs(gameRoot);
        Console.WriteLine($"Total songs: {songs.Count}");
        var song = songs.FirstOrDefault(s => s.Id.Equals(songId, StringComparison.OrdinalIgnoreCase)) ?? songs.FirstOrDefault();
        if (song == null)
        {
            Console.WriteLine("No songs found.");
            return;
        }

        Console.WriteLine($"Verifying: {song.Id} ({song.Charts.Count} charts)");
        var cover = LoadCoverBgra(song);
        Console.WriteLine($"  Cover: {(cover is { } c ? $"{c.Width}x{c.Height}" : "NONE")}");
        var audio = ExtractAudioBytes(song);
        Console.WriteLine($"  Audio: {(audio is { } a ? $"{a.Ext} ({a.Bytes.Length:N0} B)" : "NONE")}");

        foreach (var slot in song.Charts.Take(4))
        {
            var chart = LoadChart(song, slot);
            string bms = BmsExporter.ToBms(chart, song.Title);
            Console.WriteLine($"  Chart {slot.Name}: Lanes={chart.LaneCount}, BPM={chart.InitialBpm:0.##}, Notes={chart.Notes.Count} (Tap={chart.TapCount}, Hold={chart.HoldCount}), BMS={bms.Split('\n').Length} lines");
        }
    }
}
