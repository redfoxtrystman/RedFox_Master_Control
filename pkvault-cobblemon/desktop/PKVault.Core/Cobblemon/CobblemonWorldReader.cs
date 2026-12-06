using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace PKVault.Core.Cobblemon;

/// <summary>Direct read-only stock Cobblemon PC folder reader. Never writes native files.</summary>
internal static class CobblemonWorldReader
{
    private const int Limit = 32 * 1024 * 1024;
    public static async Task<JsonObject> Read(string path,bool ignoreLiveCache=false)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Select an absolute Minecraft world folder.");
        var world = Path.GetFullPath(path);
        if (!File.Exists(Path.Combine(world, "level.dat")))
            throw new ArgumentException("Select the world itself (the folder containing level.dat).");
        var cachePath = Path.Combine(world, "pkvault", "snapshot.json");
        JsonObject? cache = null;
        if (File.Exists(cachePath))
        {
            cache = JsonNode.Parse(await ReadLimited(cachePath))?.AsObject();
            if (cache?["schema"]?.GetValue<int>() != 1) cache = null;
        }
        if (!ignoreLiveCache && cache != null && DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath) < TimeSpan.FromSeconds(12))
        {
            cache["worldLive"] = true;
            cache["transfersEnabled"] = false;
            return cache;
        }
        var pcRoot = Path.Combine(world, "pokemon", "pcstore");
        var files = new List<string>();
        if (Directory.Exists(pcRoot))
        {
            var dirs = Directory.EnumerateDirectories(pcRoot).Where(x => Path.GetFileName(x).Length == 2 &&
                (File.GetAttributes(x) & FileAttributes.ReparsePoint) == 0).Take(257).ToArray();
            if (dirs.Length > 256) throw new InvalidDataException("Too many PC directories.");
            foreach (var dir in dirs.Prepend(pcRoot))
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                if (Guid.TryParse(Path.GetFileNameWithoutExtension(file), out _) &&
                    Path.GetExtension(file) is ".dat" or ".json" &&
                    (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0) files.Add(file);
                if (files.Count > 2048) throw new InvalidDataException("Too many PC files.");
            }
        }
        var owner = cache?["playerId"]?.GetValue<string>();
        var selected = files.Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), owner, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (selected.Length == 0) selected = files.ToArray();
        if (selected.Length != 1)
            throw new InvalidOperationException(selected.Length == 0 ? "No stock Cobblemon PC file found in pokemon/pcstore. Open this world once with the updated bridge." : "Multiple PC files found. Open this world with the updated bridge to identify the local player's PC.");
        var filePath = selected[0];
        var bytes = await ReadLimited(filePath);
        var pc = ReadNative(bytes,Path.GetExtension(filePath));
        var count = pc["BoxCount"]?.GetValue<int>() ?? throw new InvalidDataException("Missing PC BoxCount.");
        if (count < 0 || count > 10000) throw new InvalidDataException("Invalid PC box count.");
        var boxes = new JsonArray();
        var ids = new HashSet<Guid>();
        for (var b=0; b<count; b++)
        {
            var box = pc["Box"+b]?.AsObject() ?? throw new InvalidDataException("Missing PC box.");
            var slots = new JsonArray();
            for (var s=0; s<30; s++)
            {
                if (box["Slot"+s] is not JsonObject native) continue;
                var uuid = ReadUuid(native["UUID"]);
                if (!ids.Add(uuid)) throw new InvalidDataException("Duplicate Pokémon UUID.");
                var species = native["Species"]?.GetValue<string>() ?? throw new InvalidDataException("Missing species.");
                var shiny = native["Shiny"] is JsonValue val && (val.TryGetValue<bool>(out var flag) ? flag : val.TryGetValue<int>(out var num) && num != 0);
                slots.Add(new JsonObject { ["id"]=uuid.ToString(), ["index"]=s, ["speciesId"]=species,
                    ["form"]=native["FormId"]?.DeepClone(), ["gender"]=native["Gender"]?.DeepClone(),
                    ["level"]=native["Level"]?.DeepClone(), ["shiny"]=shiny, ["native"]=native.DeepClone() });
            }
            boxes.Add(new JsonObject { ["index"]=b, ["name"]=box["BoxName"]?.DeepClone(), ["slots"]=slots });
        }
        return new JsonObject { ["schema"]=1, ["mode"]="read-only", ["worldLive"]=false,
            ["playerId"]=Path.GetFileNameWithoutExtension(filePath), ["boxes"]=boxes,
            ["speciesRegistry"]=cache?["speciesRegistry"]?.DeepClone() ?? new JsonArray(),
            ["icons"]=cache?["icons"]?.DeepClone() ?? new JsonArray(),
            ["grassBlockIconUrl"]=cache?["grassBlockIconUrl"]?.DeepClone(),
            ["vault"]=new JsonArray(),
            ["transfersEnabled"]=false, ["transferProblem"]="Offline native PC inspection; writes not yet supported." };
    }
    private static Guid ReadUuid(JsonNode? value)
    {
        if (value is JsonValue v && v.TryGetValue<string>(out var str) && Guid.TryParse(str,out var id)) return id;
        if (value is JsonArray a && a.Count==4)
        {
            var bytes=new byte[16];
            for(var i=0;i<4;i++) BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(i*4),a[i]!.GetValue<int>());
            return new Guid(bytes,bigEndian:true);
        }
        throw new InvalidDataException("Invalid Pokémon UUID.");
    }
    private static async Task<byte[]> ReadLimited(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if(file.Length>Limit)throw new InvalidDataException("PC data exceeds size limit.");
        using var ms=new MemoryStream();
        var buf=new byte[8192];
        int n;
        while((n=await file.ReadAsync(buf))>0){if(ms.Length+n>Limit)throw new InvalidDataException("PC data exceeds size limit.");ms.Write(buf,0,n);}
        return ms.ToArray();
    }
    internal static JsonObject ReadNative(byte[] data,string extension)=>extension==".json"?JsonNode.Parse(data)!.AsObject():Nbt.Read(data);
    private sealed class Nbt
    {
        private readonly Stream stream; private int remaining=Limit; private int nodes=0;
        private Nbt(Stream stream)=>this.stream=stream;
        public static JsonObject Read(byte[] data)
        {
            using var input=new MemoryStream(data);
            using var gzip=new GZipStream(input,CompressionMode.Decompress);
            var r=new Nbt(gzip);
            if(r.Byte()!=10)throw new InvalidDataException("Expected NBT compound.");
            r.Str();
            return r.Value(10,0)!.AsObject();
        }
        private byte[] Bytes(int n){if(n<0||n>remaining)throw new InvalidDataException("NBT size limit.");remaining-=n;var b=new byte[n];stream.ReadExactly(b);return b;}
        private int Byte()=>Bytes(1)[0];
        private int Short()=>BinaryPrimitives.ReadInt16BigEndian(Bytes(2));
        private int Int()=>BinaryPrimitives.ReadInt32BigEndian(Bytes(4));
        private long Long()=>BinaryPrimitives.ReadInt64BigEndian(Bytes(8));
        private string Str()=>Encoding.UTF8.GetString(Bytes(BinaryPrimitives.ReadUInt16BigEndian(Bytes(2))));
        private int Length(){int n=Int();if(n<0||n>1_000_000)throw new InvalidDataException("Invalid NBT list length.");return n;}
        private JsonNode? Value(int type,int depth)
        {
            if(depth>64||++nodes>1_000_000)throw new InvalidDataException("NBT complexity limit.");
            switch(type){
                case 1:return JsonValue.Create((int)unchecked((sbyte)Byte()));
                case 2:return JsonValue.Create(Short());
                case 3:return JsonValue.Create(Int());
                case 4:return JsonValue.Create(Long());
                case 5:return JsonValue.Create(BitConverter.Int32BitsToSingle(Int()));
                case 6:return JsonValue.Create(BitConverter.Int64BitsToDouble(Long()));
                case 7:return new JsonArray(Bytes(Length()).Select(x=>(JsonNode?)JsonValue.Create((int)unchecked((sbyte)x))).ToArray());
                case 8:return JsonValue.Create(Str());
                case 9:{int tag=Byte(),n=Length();var a=new JsonArray();for(int i=0;i<n;i++)a.Add(Value(tag,depth+1));return a;}
                case 10:{var o=new JsonObject();int tag;while((tag=Byte())!=0){var k=Str();if(o.ContainsKey(k))throw new InvalidDataException("Duplicate NBT key.");o[k]=Value(tag,depth+1);}return o;}
                case 11:{int n=Length();var a=new JsonArray();for(int i=0;i<n;i++)a.Add(Int());return a;}
                case 12:{int n=Length();var a=new JsonArray();for(int i=0;i<n;i++)a.Add(Long());return a;}
                default:throw new InvalidDataException("Unsupported NBT tag.");
            }
        }
    }
}
