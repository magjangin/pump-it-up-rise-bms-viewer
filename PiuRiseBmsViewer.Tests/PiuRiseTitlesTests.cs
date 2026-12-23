using System.Text;
using PiuRiseBmsViewer.Services;
using Xunit;

namespace PiuRiseBmsViewer.Tests;

public sealed class PiuRiseTitlesTests
{
    /// <summary>곡 두 개가 든 배열. 두 번째 곡은 첫 곡의 모양과 아티스트 글자를 번호로 가리킨다.</summary>
    private static byte[] Songs()
    {
        var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8);
        w.Write((byte)0); w.Write(1); w.Write(-1); w.Write(1); w.Write(0);
        w.Write((byte)12); w.Write(9); w.Write("Assembly-CSharp");
        w.Write((byte)16); w.Write(1); w.Write(3);
        string[] members = ["ID", "TitleEng", "TitleKor", "ArtistKor", "ArtistEng", "BPM"];
        w.Write((byte)5); w.Write(2); w.Write("Data.Song"); w.Write(members.Length);
        foreach (string member in members) w.Write(member);
        w.Write(new byte[] { 1, 1, 1, 1, 1, 0 });
        w.Write((byte)8); // BPM = Int32
        w.Write(9);
        Text(10, "10001"); Text(11, "Cynical"); Text(12, "시니컬"); Text(13, "한국 가수"); Text(14, "Singer"); w.Write(150);
        w.Write((byte)1); w.Write(3); w.Write(2);
        Text(20, "10002"); Text(21, "Only English"); w.Write((byte)10); w.Write((byte)10); w.Write((byte)9); w.Write(13); w.Write(200);
        w.Write((byte)10);
        w.Write((byte)11);
        w.Write(new byte[7]); // 암호화 자리 맞춤
        return stream.ToArray();

        void Text(int id, string value) { w.Write((byte)6); w.Write(id); w.Write(value); }
    }

    [Fact]
    public void Parse_ReadsSongsAndResolvesReferences()
    {
        var titles = PiuRiseTitles.Parse(Songs());

        Assert.Equal(2, titles.Count);
        Assert.Equal(new SongTitle("시니컬", "Cynical", "한국 가수"), titles["10001"]);
        Assert.Equal(new SongTitle("Only English", "Only English", "한국 가수"), titles["10002"]);
    }

    [Fact]
    public void Parse_RejectsOtherData()
    {
        Assert.Throws<InvalidDataException>(() => PiuRiseTitles.Parse(Encoding.ASCII.GetBytes("not a table at all")));
        Assert.ThrowsAny<IOException>(() => PiuRiseTitles.Parse(Songs()[..60]));
    }
}
