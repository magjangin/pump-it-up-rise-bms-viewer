using System.Diagnostics;
using System.Text;
using Hwa.Jackets;

namespace PiuRiseBmsViewer.Services;

public sealed record SongTitle(string Korean, string English, string Artist);

/// <summary>
/// 게임의 곡 표(<c>defaultlocalgroup_assets_db_*</c> 번들의 TextAsset <c>db</c>)에서 제목과 아티스트를 읽는다.
/// 채보와 같은 방식으로 잠겨 있고, 풀면 .NET BinaryFormatter로 저장한 <c>Dictionary&lt;string, Data.Song&gt;</c>이다.
/// 같은 번들의 <c>acdb</c>는 오락실판 표라서 RISE 곡이 일부 빠져 있다.
/// </summary>
public static class PiuRiseTitles
{
    public static IReadOnlyDictionary<string, SongTitle> Load(string aaDir)
    {
        try
        {
            string? path = Directory.EnumerateFiles(aaDir, "defaultlocalgroup_assets_db_*.bundle").FirstOrDefault();
            if (path != null)
            {
                using var file = new UnityAssetFile(path);
                if (file.ReadText("db") is { } encrypted) return Parse(PiuRiseCrypto.Decrypt(encrypted));
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[PiuRiseBmsViewer] 곡 표를 읽지 못했습니다: {ex.Message}"); // 제목 없이 곡 번호로 보여 준다.
        }
        return new Dictionary<string, SongTitle>();
    }

    public static IReadOnlyDictionary<string, SongTitle> Parse(byte[] data)
    {
        var titles = new Dictionary<string, SongTitle>(StringComparer.Ordinal);
        using var reader = new NrbfReader(data);
        foreach (var song in reader.ReadObjects("Data.Song"))
        {
            string id = Text("ID"), english = Text("TitleEng"), korean = Text("TitleKor");
            if (id.Length == 0 || (korean.Length == 0 && english.Length == 0)) continue;
            string artist = Text("ArtistKor");
            titles.TryAdd(id, new SongTitle(korean.Length > 0 ? korean : english, english, artist.Length > 0 ? artist : Text("ArtistEng")));

            string Text(string name) => (song.GetValueOrDefault(name) as string)?.Trim() ?? string.Empty;
        }
        return titles;
    }

    /// <summary>
    /// BinaryFormatter 자료를 값으로만 읽는다. BinaryFormatter처럼 자료가 시키는 형식을 만들어 내지 않으므로 안전하다(MS-NRBF).
    /// </summary>
    private sealed class NrbfReader(byte[] data) : IDisposable
    {
        private sealed record Layout(string Name, string[] Members, (byte Kind, byte Primitive)[] Types);
        private sealed record Reference(int Id);
        private sealed record Nulls(int Count);

        private readonly BinaryReader _r = new(new MemoryStream(data, writable: false), Encoding.UTF8);

        public void Dispose() => _r.Dispose();
        private readonly Dictionary<int, Layout> _layouts = [];
        private readonly Dictionary<int, object?> _objects = [];
        private readonly List<(string Type, Dictionary<string, object?> Members)> _classes = [];

        public IEnumerable<Dictionary<string, object?>> ReadObjects(string typeName)
        {
            if (_r.ReadByte() != 0) throw new InvalidDataException("BinaryFormatter 자료가 아닙니다.");
            _r.BaseStream.Position += 16; // 뿌리·머리말 번호, 버전
            while (_r.PeekChar() != 11) Value(); // 11 = 끝. 뒤에는 암호화 자리 맞춤이 남아 있을 수 있다.
            foreach (var (type, members) in _classes)
            {
                if (type != typeName) continue;
                foreach (var key in members.Keys.ToList())
                    if (members[key] is Reference { Id: var id }) members[key] = _objects.GetValueOrDefault(id);
                yield return members;
            }
        }

        private object? Value()
        {
            byte record = _r.ReadByte();
            while (record == 12) // 어셈블리 이름
            {
                _r.ReadInt32();
                _r.ReadString();
                record = _r.ReadByte();
            }
            switch (record)
            {
                case 1:
                {
                    int id = _r.ReadInt32();
                    return Members(id, _layouts[_r.ReadInt32()]);
                }
                case 4 or 5:
                {
                    int id = _r.ReadInt32();
                    string name = _r.ReadString();
                    var members = new string[Count()];
                    for (int i = 0; i < members.Length; i++) members[i] = _r.ReadString();
                    var layout = new Layout(name, members, Types(members.Length));
                    if (record == 5) _r.ReadInt32();
                    _layouts[id] = layout;
                    return Members(id, layout);
                }
                case 6:
                {
                    int id = _r.ReadInt32();
                    return _objects[id] = _r.ReadString();
                }
                case 7:
                {
                    int id = _r.ReadInt32();
                    if (_r.ReadByte() > 2) throw new InvalidDataException("시작 번호가 따로 있는 배열은 읽지 않습니다.");
                    long length = 1;
                    for (int rank = _r.ReadInt32(); rank > 0; rank--) length *= Count();
                    return Items(id, length, Types(1)[0]);
                }
                case 8: return Primitive(_r.ReadByte());
                case 9: return new Reference(_r.ReadInt32());
                case 10: return null;
                case 13: return new Nulls(_r.ReadByte());
                case 14: return new Nulls(_r.ReadInt32());
                case 15:
                {
                    int id = _r.ReadInt32(), length = Count();
                    return Items(id, length, (0, _r.ReadByte()));
                }
                case 16 or 17:
                {
                    int id = _r.ReadInt32();
                    return Items(id, Count(), (2, 0));
                }
                default: throw new InvalidDataException($"모르는 기록 종류 {record}");
            }
        }

        private int Count()
        {
            int n = _r.ReadInt32();
            return n >= 0 && n <= _r.BaseStream.Length ? n : throw new InvalidDataException($"개수가 이상합니다: {n}");
        }

        private (byte Kind, byte Primitive)[] Types(int count)
        {
            var kinds = _r.ReadBytes(count);
            var types = new (byte, byte)[count];
            for (int i = 0; i < count; i++)
            {
                byte primitive = 0;
                if (kinds[i] is 0 or 7) primitive = _r.ReadByte();
                else if (kinds[i] is 3 or 4) _r.ReadString();
                if (kinds[i] == 4) _r.ReadInt32();
                types[i] = (kinds[i], primitive);
            }
            return types;
        }

        private Dictionary<string, object?> Members(int id, Layout layout)
        {
            var values = new Dictionary<string, object?>(layout.Members.Length);
            _objects[id] = values;
            _classes.Add((layout.Name, values));
            for (int i = 0; i < layout.Members.Length; i++)
                values[layout.Members[i]] = layout.Types[i].Kind == 0 ? Primitive(layout.Types[i].Primitive) : Value();
            return values;
        }

        private object?[] Items(int id, long length, (byte Kind, byte Primitive) type)
        {
            if (length > _r.BaseStream.Length) throw new InvalidDataException($"배열이 너무 깁니다: {length}");
            var items = new List<object?>();
            while (items.Count < length)
            {
                object? item = type.Kind == 0 ? Primitive(type.Primitive) : Value();
                if (item is Nulls { Count: var n }) items.AddRange(Enumerable.Repeat<object?>(null, n));
                else items.Add(item);
            }
            var array = items.ToArray();
            _objects[id] = array;
            return array;
        }

        private object? Primitive(byte type) => type switch
        {
            1 => _r.ReadBoolean(),
            2 => _r.ReadByte(),
            3 => _r.ReadChar(),
            5 or 18 => _r.ReadString(),
            6 => _r.ReadDouble(),
            7 => _r.ReadInt16(),
            8 => _r.ReadInt32(),
            9 or 12 or 13 => _r.ReadInt64(),
            10 => _r.ReadSByte(),
            11 => _r.ReadSingle(),
            14 => _r.ReadUInt16(),
            15 => _r.ReadUInt32(),
            16 => _r.ReadUInt64(),
            17 => null,
            _ => throw new InvalidDataException($"모르는 값 종류 {type}"),
        };
    }
}
