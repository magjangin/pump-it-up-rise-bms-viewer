using PiuRiseBmsViewer.Parsers;
using PiuRiseBmsViewer.Services;
using Xunit;

namespace PiuRiseBmsViewer.Tests;

public sealed class PiuRiseScannerTests
{
    [Fact]
    public void ScanSongs_SortsMixedIdsAndSkipsEmptyPreviewBundle()
    {
        string root = Path.Combine(Path.GetTempPath(), "piu-scan-" + Guid.NewGuid().ToString("N"));
        string data = Path.Combine(root, "PUMP IT UP RISE_Data");
        string charts = Path.Combine(data, "DataAssets");
        string bundles = Path.Combine(data, "StreamingAssets", "aa", "StandaloneWindows64");
        try
        {
            Directory.CreateDirectory(charts);
            foreach (string id in new[] { "13a3", "1001", "204", "15d0" })
            {
                string dir = Path.Combine(bundles, "preview_assets_" + id);
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "preview_a.bundle"), new byte[10]);
                File.WriteAllBytes(Path.Combine(dir, "previewvideo_a.bundle"), new byte[300]);
                if (id == "13a3") File.WriteAllBytes(Path.Combine(dir, "preview1_b.bundle"), new byte[200]);
                File.WriteAllBytes(Path.Combine(charts, PiuRiseCrypto.GetHashStr("STEP", id + "_Single_5")), [0]);
            }

            var songs = PiuRiseScanner.ScanSongs(root);

            Assert.Equal(["204", "1001", "13a3", "15d0"], songs.Select(s => s.Id));
            Assert.Equal("preview1_b.bundle", Path.GetFileName(songs[2].CoverBundlePath));
            Assert.Equal("preview_a.bundle", Path.GetFileName(songs[0].CoverBundlePath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
