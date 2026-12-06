using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PKVault.Core.Cobblemon;

/// <summary>Direct read-only stock Cobblemon PC folder reader. Never writes native files.</summary>
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonArray))]
internal partial class CobblemonJsonContext : JsonSerializerContext { }

internal static class CobblemonWorldReader
{
    private const int Limit = 32 * 1024 * 1024;
    internal static string Serialize(JsonNode node)=>node.ToJsonString(CobblemonJsonContext.Default.Options);
    public static async Task<JsonObject> Read(string path,bool ignoreLiveCache=false)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException("Select an absolute Minecraft world folder.");
        var world = Path.GetFullPath(path);
        if(string.Equals(Path.GetFileName(world),"level.dat",StringComparison.OrdinalIgnoreCase))world=Path.GetDirectoryName(world)!;
        if (!File.Exists(Path.Combine(world, "level.dat")))
            throw new ArgumentException("Select the world itself (the folder containing level.dat).");
        var cachePath = Path.Combine(world, "pkvault", "snapshot.json");
        JsonObject? cache = null;
        if (File.Exists(cachePath))
        {
            cache = JsonNode.Parse(await ReadLimited(cachePath))?.AsObject();
            if (cache?["schema"]?.GetValue<int>() != 1) cache = null;
        }
        if (!ignoreLiveCache && cache != null && cache["party"] is JsonArray && DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath) < TimeSpan.FromSeconds(12))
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
        if (selected.Length == 0 && string.IsNullOrEmpty(owner)) selected = files.ToArray();
        // A valid Minecraft world is a save even before Cobblemon creates a PC.
        // Never guess the owner or write a fabricated store.
        var filePath = selected.Length == 1 ? selected[0] : null;
        if (filePath != null) owner = Path.GetFileNameWithoutExtension(filePath);
        var partyFiles = new List<string>();
        foreach(var name in new[]{"playerpartystore","partystore"})
        {
            var dir=Path.Combine(world,"pokemon",name);
            if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
            foreach(var folder in Directory.EnumerateDirectories(dir).Where(d=>Path.GetFileName(d).Length==2 && (File.GetAttributes(d)&FileAttributes.ReparsePoint)==0).Take(256).Prepend(dir))
            foreach(var file in Directory.EnumerateFiles(folder))
            {
                if(Guid.TryParse(Path.GetFileNameWithoutExtension(file),out _) && Path.GetExtension(file) is ".dat" or ".json" && (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0)partyFiles.Add(file);
                if(partyFiles.Count>2048)throw new InvalidDataException("Too many party files.");
            }
        }
        if(string.IsNullOrEmpty(owner) && selected.Length==0 && partyFiles.Count==1)owner=Path.GetFileNameWithoutExtension(partyFiles[0]);
        var matchingParty=partyFiles.Where(f=>string.Equals(Path.GetFileNameWithoutExtension(f),owner,StringComparison.OrdinalIgnoreCase)).ToArray();
        var pc = filePath==null ? new JsonObject { ["BoxCount"]=0 } : ReadNative(await ReadLimited(filePath),Path.GetExtension(filePath));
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
                    ["level"]=native["Level"]?.DeepClone(), ["shiny"]=shiny, ["iconKey"]="owned:"+uuid.ToString("D"), ["native"]=native.DeepClone() });
            }
            boxes.Add(new JsonObject { ["index"]=b, ["name"]=box["BoxName"]?.DeepClone(), ["slots"]=slots });
        }
        // Preserve empty box descriptors, never stale cached Pokemon.
        if(filePath==null && selected.Length==0 && cache?["boxes"] is JsonArray cachedBoxes)
        {
            foreach(var box in cachedBoxes)
                if(box?["index"] is JsonValue v && v.TryGetValue<int>(out var index) && index>=0 && index<10000)
                    boxes.Add(new JsonObject{["index"]=index,["name"]=box["name"]?.DeepClone(),["slots"]=new JsonArray()});
        }
        var partySlots=new JsonArray();
        if(matchingParty.Length==1)
        {
            var party=ReadNative(await ReadLimited(matchingParty[0]),Path.GetExtension(matchingParty[0]));
            for(var i=0;i<6;i++)
            {
                if(party["Slot"+i] is not JsonObject mon)continue;
                var uuid=ReadUuid(mon["UUID"]);
                if(!ids.Add(uuid))throw new InvalidDataException("Duplicate Pokémon UUID across PC and party.");
                var species=mon["Species"]?.GetValue<string>()??throw new InvalidDataException("Missing party species.");
                var shiny=mon["Shiny"] is JsonValue val&&(val.TryGetValue<bool>(out var flag)?flag:val.TryGetValue<int>(out var num)&&num!=0);
                partySlots.Add(new JsonObject{["id"]=uuid.ToString(),["index"]=i,["speciesId"]=species,["form"]=mon["FormId"]?.DeepClone(),["gender"]=mon["Gender"]?.DeepClone(),["level"]=mon["Level"]?.DeepClone(),["shiny"]=shiny,["iconKey"]="owned:"+uuid.ToString("D"),["native"]=mon.DeepClone()});
            }
        }
        return new JsonObject { ["schema"]=1, ["mode"]="read-only", ["worldLive"]=false,
            ["playerId"]=owner??"", ["boxes"]=boxes, ["party"]=partySlots, ["pcAvailable"]=filePath!=null, ["partyAvailable"]=matchingParty.Length==1,
            ["worldNotice"]=selected.Length>1?"Multiple PC owners found; launch the world with the bridge to identify your player.":filePath==null?"PC file not created yet. Party data is still available; PC slots refresh when the game creates them.":null,
            ["speciesRegistry"]=cache?["speciesRegistry"]?.DeepClone() ?? new JsonArray(),
            ["icons"]=cache?["icons"]?.DeepClone() ?? new JsonArray(),
            ["iconFiles"]=cache?["iconFiles"]?.DeepClone() ?? new JsonObject(),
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
                case 11:{int n=Length();var a=new JsonArray();for(int i=0;i<n;i++)a.Add(JsonValue.Create(Int()));return a;}
                case 12:{int n=Length();var a=new JsonArray();for(int i=0;i<n;i++)a.Add(JsonValue.Create(Long()));return a;}
                default:throw new InvalidDataException("Unsupported NBT tag.");
            }
        }
    }
}
