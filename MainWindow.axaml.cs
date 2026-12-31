using System.Runtime.InteropServices;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Hwa.Jackets;
using PiuRiseBmsViewer.Models;
using PiuRiseBmsViewer.Services;

namespace PiuRiseBmsViewer;

public partial class MainWindow : Window
{
    private static readonly System.Text.UTF8Encoding Utf8NoBom = new(false);

    private sealed record CachedSongItem(SongEntry Song, SongRow Row, string SearchKey);

    private List<CachedSongItem> _allSongs = [];
    private List<SongEntry> _filteredSongs = [];
    private List<ChartSlot> _currentSlots = [];
    private SongEntry? _currentSong;
    private ParsedChart? _currentChart;
    private WriteableBitmap? _currentCoverBitmap;
    private readonly List<WriteableBitmap> _bitmapsToDispose = [];
    private string _currentBms = string.Empty;
    private string _currentWarning = string.Empty;
    // 늦게 끝난 이전 로드 결과가 현재 선택을 덮어쓰지 않도록 요청 세대 번호로 구분
    private int _scanGeneration;
    private int _songLoadGeneration;
    private int _chartLoadGeneration;
    private bool _exportBusy;
    private bool _isClosed;
    private readonly DispatcherTimer _searchTimer;

    public MainWindow()
    {
        InitializeComponent();
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _searchTimer.Tick += (_, _) =>
        {
            _searchTimer.Stop();
            if (!_isClosed) ApplyFilter();
        };
        var jackets = new JacketLoader("pump-it-up-rise"); // 곡 목록의 자켓을 읽는다.
        Closed += (_, _) => jackets.Dispose();
        InitGuide();
        PathBox.Text = PiuRiseScanner.GetDefaultGamePath();
        _ = ScanAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        _searchTimer.Stop();
        _scanGeneration++;
        _songLoadGeneration++;
        _chartLoadGeneration++;
        CoverImage.Source = null;
        ReplaceCoverBitmap(null);
        if (!_exportBusy)
            DisposeRetiredBitmaps();
        base.OnClosed(e);
    }

    private void OnScanClicked(object? sender, RoutedEventArgs e) => _ = ScanAsync();

    private async Task ScanAsync()
    {
        if (_isClosed) return;
        _searchTimer.Stop();
        string root = PathBox.Text ?? string.Empty;
        StatusText.Text = "스캔 중...";
        int scanGen = ++_scanGeneration;
        _songLoadGeneration++;
        _chartLoadGeneration++;
        SongList.ItemsSource = null;
        ChartCombo.ItemsSource = null;
        _currentSong = null;
        _currentChart = null;
        _currentSlots = [];
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        CoverImage.Source = null;
        ReplaceCoverBitmap(null);
        NoCoverText.IsVisible = true;
        SongTitleText.Text = "곡을 선택하세요";
        ClearChartPreview();
        UpdateExportButtons();

        try
        {
            var songs = await Task.Run(() => PiuRiseScanner.ScanSongs(root));
            if (_isClosed || scanGen != _scanGeneration) return;
            _allSongs = songs.Select(s => new CachedSongItem(
                s,
                new SongRow(s.ListTitle, s.Artist, $"{DescribeLevels(s.Charts)}  ·  {s.Id}", s.Jacket),
                BuildSearchKey(s.Id, s.ListTitle, s.Artist))).ToList();
            ApplyFilter();
            StatusText.Text = $"{_allSongs.Count}곡 발견";
        }
        catch (Exception ex)
        {
            if (!_isClosed && scanGen == _scanGeneration)
                StatusText.Text = $"스캔 실패: {ex.Message}";
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (_isClosed) return;
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            _searchTimer.Stop();
            ApplyFilter();
        }
        else
        {
            _searchTimer.Stop();
            _searchTimer.Start();
        }
    }

    private void ApplyFilter()
    {
        string q = NormalizeSearchKey(SearchBox.Text);
        var matched = string.IsNullOrEmpty(q)
            ? _allSongs
            : _allSongs.Where(item => item.SearchKey.Contains(q, StringComparison.Ordinal)).ToList();
        _filteredSongs = matched.Select(item => item.Song).ToList();
        SongList.ItemsSource = matched.Select(item => item.Row).ToList();
    }

    private static string NormalizeSearchKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string trimmed = value.Trim();
        string nfc = trimmed.IsNormalized(NormalizationForm.FormC) ? trimmed : trimmed.Normalize(NormalizationForm.FormC);
        return nfc.ToLowerInvariant();
    }

    private static string BuildSearchKey(params string?[] fields) =>
        string.Join('\n', fields.Where(f => !string.IsNullOrEmpty(f)).Select(f =>
            (f!.IsNormalized(NormalizationForm.FormC) ? f : f.Normalize(NormalizationForm.FormC)).ToLowerInvariant()));

    /// <summary>"S 3-18  D 7-20"처럼 모드마다 가장 낮은 난이도와 가장 높은 난이도</summary>
    private static string DescribeLevels(IEnumerable<ChartSlot> charts) => string.Join("  ", charts
        .GroupBy(c => c.Mode)
        .Select(g => (Mode: g.Key switch { "Single" => "S", "HalfDouble" => "HD", _ => "D" }, Min: g.Min(c => c.Level), Max: g.Max(c => c.Level)))
        .Select(x => x.Min == x.Max ? $"{x.Mode} {x.Min}" : $"{x.Mode} {x.Min}-{x.Max}"));

    private async void OnSongSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_isClosed) return;
        int idx = SongList.SelectedIndex;
        if (idx < 0 || idx >= _filteredSongs.Count) return;

        var song = _filteredSongs[idx];
        int generation = ++_songLoadGeneration;
        _chartLoadGeneration++;
        _currentSong = song;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        _currentSlots = [];
        UpdateExportButtons();
        CoverImage.Source = null;
        ReplaceCoverBitmap(null);
        SongTitleText.Text = string.IsNullOrWhiteSpace(song.Artist) ? song.ListTitle : $"{song.ListTitle} - {song.Artist}";
        ChartCombo.ItemsSource = null;
        ClearChartPreview();
        NoCoverText.IsVisible = true;

        try
        {
            var cover = await Task.Run(() => PiuRiseScanner.LoadCoverBgra(song));
            if (_isClosed || generation != _songLoadGeneration) return; // 그 사이 다른 곡이 선택됨
            if (cover is { } c)
            {
                var wb = new WriteableBitmap(
                    new PixelSize(c.Width, c.Height),
                    new Vector(96, 96),
                    PixelFormat.Bgra8888,
                    AlphaFormat.Unpremul);
                try
                {
                    using (var fb = wb.Lock())
                    {
                        int srcStride = c.Width * 4;
                        if (fb.RowBytes == srcStride)
                        {
                            Marshal.Copy(c.Bgra, 0, fb.Address, Math.Min(c.Bgra.Length, fb.RowBytes * c.Height));
                        }
                        else
                        {
                            int copyBytes = Math.Min(srcStride, fb.RowBytes);
                            for (int y = 0; y < c.Height; y++)
                            {
                                int srcOffset = y * srcStride;
                                if (srcOffset + copyBytes > c.Bgra.Length) break;
                                Marshal.Copy(c.Bgra, srcOffset, fb.Address + y * fb.RowBytes, copyBytes);
                            }
                        }
                    }
                }
                catch
                {
                    wb.Dispose();
                    throw;
                }
                ReplaceCoverBitmap(wb);
                CoverImage.Source = wb;
                NoCoverText.IsVisible = false;
            }

            _currentSlots = song.Charts.ToList();
            ChartCombo.ItemsSource = _currentSlots.Select(s => s.Name).ToList();
            if (_currentSlots.Count > 0)
                ChartCombo.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            if (!_isClosed && generation == _songLoadGeneration)
                StatusText.Text = $"로드 실패: {ex.Message}";
        }
    }

    private async void OnChartSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_isClosed) return;
        var song = _currentSong;
        int chartIdx = ChartCombo.SelectedIndex;
        if (song == null || chartIdx < 0 || chartIdx >= _currentSlots.Count) return;

        var slot = _currentSlots[chartIdx];
        int generation = ++_chartLoadGeneration;
        _currentChart = null;
        _currentBms = string.Empty;
        _currentWarning = string.Empty;
        ClearChartPreview();
        UpdateExportButtons();
        StatusText.Text = $"{song.Id} / {slot.Name} 복호화 및 변환 중...";

        try
        {
            var (chart, export) = await Task.Run(() =>
            {
                var c = PiuRiseScanner.LoadChart(song, slot);
                return (c, BmsExporter.Export(c, song.Title));
            });
            if (_isClosed || generation != _chartLoadGeneration) return; // 그 사이 다른 곡/차트가 선택됨
            string bms = export.Text;
            _currentChart = chart;
            _currentBms = bms;
            _currentWarning = export.WarningText;

            ChartInfoText.Text =
                $"BPM {chart.InitialBpm:0.##}  |  노트 {chart.Notes.Count} (탭 {chart.TapCount}, 롱 {chart.HoldCount})  |  길이 {chart.DurationSec:0.0}초  |  {chart.LaneCount}키";
            BmsPreviewBox.Text = bms;
            RawPreviewBox.Text = chart.RawPreviewText;
            UpdateExportButtons();
            StatusText.Text = WithWarning("로드 완료", _currentWarning);
        }
        catch (Exception ex)
        {
            if (!_isClosed && generation == _chartLoadGeneration)
                StatusText.Text = $"차트 파싱 실패: {ex.Message}";
        }
    }

    private async void OnExportBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentChart == null || string.IsNullOrEmpty(_currentBms) || _exportBusy) return;
        var chart = _currentChart;
        string bms = _currentBms;
        string warning = _currentWarning;
        BeginExport();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "BMS 파일 저장",
                SuggestedFileName = FileNameSanitizer.Sanitize($"{chart.SongId}_{chart.ChartName}", "chart") + ".bms",
                DefaultExtension = "bms",
            });
            if (_isClosed || file == null) return;
            await using var stream = await file.OpenWriteAsync();
            if (stream.CanSeek) stream.SetLength(0); // 더 긴 기존 파일을 덮어쓸 때 뒷부분이 남지 않게
            await using var writer = new StreamWriter(stream, Utf8NoBom);
            await writer.WriteAsync(bms);
            if (!_isClosed)
                StatusText.Text = WithWarning($"저장됨: {file.Name}", warning);
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"저장 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnCopyBmsClicked(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentBms) || Clipboard == null || _exportBusy) return;
        string bms = _currentBms;
        BeginExport();
        try
        {
            await Clipboard.SetTextAsync(bms);
            if (!_isClosed)
                StatusText.Text = "BMS 텍스트를 클립보드에 복사했습니다.";
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"복사 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private async void OnExportPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (_currentSong == null || _currentSlots.Count == 0 || _exportBusy) return;

        var song = _currentSong;
        var slots = _currentSlots.ToList();
        var coverBmp = _currentCoverBitmap;
        BeginExport();
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "추출할 상위 폴더 선택",
                AllowMultiple = false
            });
            if (_isClosed || folders.Count == 0) return;
            string? parentDir = folders[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(parentDir)) return;

            StatusText.Text = $"{song.Id} 추출 중 (mp3 + 커버 + BMS)...";

            string outDir = Path.Combine(parentDir, FileNameSanitizer.Sanitize(song.Id, "song"));

            int bmsSaved = 0;
            int mergedNotes = 0;
            var warnings = new List<string>();
            bool audioSaved = false;
            bool coverSaved = false;
            await Task.Run(() =>
            {
                Directory.CreateDirectory(outDir);
                var audio = PiuRiseScanner.ExtractAudioBytes(song);
                if (audio is { } a)
                {
                    string safeExt = FileNameSanitizer.Sanitize(a.Ext.TrimStart('.'), "mp3");
                    File.WriteAllBytes(Path.Combine(outDir, $"music.{safeExt}"), a.Bytes);
                    audioSaved = true;
                }

                if (coverBmp != null)
                {
                    using var ms = new MemoryStream();
                    coverBmp.Save(ms, new PngBitmapEncoderOptions());
                    File.WriteAllBytes(Path.Combine(outDir, "cover.png"), ms.ToArray());
                    coverSaved = true;
                }

                var usedNames = FileNameSanitizer.CreateNameSet();
                foreach (var slot in slots)
                {
                    var chart = PiuRiseScanner.LoadChart(song, slot);
                    var export = BmsExporter.Export(chart, song.Title);
                    string fileName = FileNameSanitizer.MakeUniqueFileName(slot.Name, ".bms", usedNames, "chart");
                    File.WriteAllText(Path.Combine(outDir, fileName), export.Text, Utf8NoBom);
                    bmsSaved++;
                    mergedNotes += export.MergedNotes;
                    warnings.AddRange(export.Warnings);
                }
            });

            if (_isClosed) return; // 창이 닫히면서 coverBmp가 이미 Dispose됨

            StatusText.Text = WithWarning(
                $"추출 완료: {outDir} (BMS {bmsSaved}개, 오디오 {(audioSaved ? "O" : "X")}, 커버 {(coverSaved ? "O" : "X")})",
                BmsExportResult.FormatWarnings(mergedNotes, warnings));
        }
        catch (Exception ex)
        {
            if (!_isClosed)
                StatusText.Text = $"추출 실패: {ex.Message}";
        }
        finally
        {
            EndExport();
        }
    }

    private void BeginExport()
    {
        _exportBusy = true;
        UpdateExportButtons();
    }

    private void EndExport()
    {
        _exportBusy = false;
        DisposeRetiredBitmaps();
        if (!_isClosed)
            UpdateExportButtons();
    }

    private void ReplaceCoverBitmap(WriteableBitmap? next)
    {
        if (_currentCoverBitmap != null)
        {
            if (_exportBusy)
                _bitmapsToDispose.Add(_currentCoverBitmap);
            else
                _currentCoverBitmap.Dispose();
        }
        _currentCoverBitmap = next;
    }

    private void DisposeRetiredBitmaps()
    {
        foreach (var bmp in _bitmapsToDispose)
            bmp.Dispose();
        _bitmapsToDispose.Clear();
    }

    private void ClearChartPreview()
    {
        ChartInfoText.Text = "곡과 차트를 선택하면 커버와 BMS가 표시됩니다.";
        BmsPreviewBox.Text = string.Empty;
        RawPreviewBox.Text = string.Empty;
    }

    /// <summary>내보내기 중에는 버튼을 잠그고, 끝나면 현재 로드 상태에 맞춰 다시 켠다.</summary>
    private void UpdateExportButtons()
    {
        bool chartReady = !_exportBusy && _currentChart != null && !string.IsNullOrEmpty(_currentBms);
        ExportBmsBtn.IsEnabled = chartReady;
        CopyBmsBtn.IsEnabled = chartReady;
        ExportPkgBtn.IsEnabled = chartReady && _currentSong != null && _currentSlots.Count > 0;
    }

    private static string WithWarning(string message, string warning) =>
        string.IsNullOrEmpty(warning) ? message : $"{message} — 경고: {warning}";
}
