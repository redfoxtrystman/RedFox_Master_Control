using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;

namespace PKVault.Core.Cobblemon;

internal static class CobblemonOfflineMove
{
    private const int Max = 32 * 1024 * 1024;
    internal static readonly SemaphoreSlim Gate = new(1,1);

    public static async Task Move(string worldPath, Guid player, Guid pokemon, int sourceBox, int sourceSlot, int targetBox, int targetSlot)
    {
        if (!Path.IsPathFullyQualified(worldPath) || player == Guid.Empty || pokemon == Guid.Empty ||
            sourceBox < 0 || targetBox < 0 || sourceSlot is < 0 or >= 30 || targetSlot is < 0 or >= 30 ||
            (sourceBox == targetBox && sourceSlot == targetSlot))
            throw new ArgumentException("Invalid native PC move.");
        var world = Path.GetFullPath(worldPath);
        if (!File.Exists(Path.Combine(world,"level.dat")) || !File.Exists(Path.Combine(world,"session.lock")))
            throw new InvalidOperationException("Select an existing Minecraft world folder.");
        await Gate.WaitAsync();
        try
        {
            // Minecraft uses an exclusive file lock on session.lock. Opening the
            // existing file does not truncate or write its lock marker.
            using var worldLock = new FileStream(Path.Combine(world,"session.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite);
            try { worldLock.Lock(0,1); }
            catch (IOException) { throw new InvalidOperationException("Minecraft is running. Offline editing is blocked until the world closes."); }
            try
            {
                string id=player.ToString("D");
                var pc=Path.Combine(world,"pokemon","pcstore");
                string[] candidates=[Path.Combine(pc,id+".dat"),Path.Combine(pc,id[..2],id+".dat"),
                    Path.Combine(pc,id+".json"),Path.Combine(pc,id[..2],id+".json")];
                var files=candidates.Where(File.Exists).ToArray();
                if(files.Length!=1)throw new InvalidOperationException("Cannot identify a unique native PC file for the selected player.");
                string file=files[0];
                for(var current=new FileInfo(file).Directory;current!=null&&current.FullName!=world;current=current.Parent)
                    if((current.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked PC folders are not supported for offline editing.");
                if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked PC files cannot be edited.");
                byte[] before=await ReadBounded(file);
                byte[] after;
                if(Path.GetExtension(file)==".json")
                    after=MoveJson(before,pokemon,sourceBox,sourceSlot,targetBox,targetSlot);
                else
                {
                    using var input=new MemoryStream(before);
                    using var gzip=new GZipStream(input,CompressionMode.Decompress);
                    using var raw=new MemoryStream();
                    var buf=new byte[8192];int n;
                    while((n=gzip.Read(buf))>0){if(raw.Length+n>Max)throw new InvalidDataException("Native NBT is too large.");raw.Write(buf,0,n);}
                    var changed=MoveNbt(raw.ToArray(),pokemon,sourceBox,sourceSlot,targetBox,targetSlot);
                    using var output=new MemoryStream();
                    using(var zip=new GZipStream(output,CompressionLevel.Optimal,true))zip.Write(changed);
                    after=output.ToArray();
                }
                // Recheck source immediately before replacement, while world is locked.
                var currentBytes=await ReadBounded(file);
                if(!before.AsSpan().SequenceEqual(currentBytes))throw new InvalidOperationException("PC changed during editing; reload before retrying.");
                string backup=file+".pkvault-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff")+"-"+Guid.NewGuid().ToString("N")+".bak";
                string temp=file+".pkvault-"+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    await WriteDurable(backup,before);
                    await WriteDurable(temp,after);
                    File.Move(temp,file,true);
                }
                finally { if(File.Exists(temp))File.Delete(temp); }
            }
            finally { worldLock.Unlock(0,1); }
        }
        finally {Gate.Release();}
    }
    internal static async Task<byte[]> ReadBounded(string path)
    {
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length>Max)throw new InvalidDataException("Native PC exceeds size limit.");
        var data=new byte[(int)file.Length];await file.ReadExactlyAsync(data);return data;
    }
    internal static async Task WriteDurable(string path,byte[] data)
    {
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,8192,FileOptions.WriteThrough);
        await file.WriteAsync(data);file.Flush(true);
    }

    internal static byte[] MoveJson(byte[] data,Guid uuid,int sb,int ss,int tb,int ts)
    {
        var root=JsonNode.Parse(data)!.AsObject();
        int count=root["BoxCount"]?.GetValue<int>()??-1;
        if(sb>=count||tb>=count)throw new InvalidDataException("Invalid PC box.");
        var source=root["Box"+sb]!.AsObject();var target=root["Box"+tb]!.AsObject();
        var sourceKey="Slot"+ss;var targetKey="Slot"+ts;
        if(source[sourceKey] is not JsonObject mon || !Matches(mon["UUID"],uuid))
            throw new InvalidOperationException("Source Pokémon changed; reload your PC.");
        if(target.ContainsKey(targetKey))throw new InvalidOperationException("Target slot is occupied.");
        source.Remove(sourceKey);target[targetKey]=mon;
        return Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(root));
    }

    internal static bool Matches(JsonNode? value,Guid uuid)
    {
        if(value is JsonValue v&&v.TryGetValue<string>(out var s))return Guid.TryParse(s,out var id)&&id==uuid;
        if(value is JsonArray a&&a.Count==4)
        {
            Span<byte> bytes=stackalloc byte[16];
            for(int i=0;i<4;i++)BinaryPrimitives.WriteInt32BigEndian(bytes[(i*4)..],a[i]!.GetValue<int>());
            return new Guid(bytes,bigEndian:true)==uuid;
        }
        return false;
    }
    // Parse only structural tag boundaries; preserve each complete tag payload
    // exactly, including unknown tags and numeric widths.
    private sealed record Tag(int Type,string Name,int Start,int Payload,int End);
    private sealed class Scanner(byte[] bytes)
    {
        public int Pos;
        private int nodes;
        private void Advance(int n){if(n<0||n>bytes.Length-Pos)throw new InvalidDataException("Truncated NBT.");Pos+=n;}
        private int Byte(){int p=Pos;Advance(1);return bytes[p];}
        private int Int(){int p=Pos;Advance(4);return BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(p,4));}
        private string Name(){int p=Pos;Advance(2);int n=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(p,2));p=Pos;Advance(n);return Encoding.UTF8.GetString(bytes,p,n);}
        private int Count(){int n=Int();if(n<0||n>1_000_000)throw new InvalidDataException("Invalid NBT list.");return n;}
        private void Skip(int type,int depth)
        {
            if(depth>64||++nodes>1_000_000)throw new InvalidDataException("NBT complexity limit.");
            switch(type)
            {
                case 1:Advance(1);break;case 2:Advance(2);break;
                case 3:case 5:Advance(4);break;case 4:case 6:Advance(8);break;
                case 7:Advance(Count());break;case 8:Name();break;
                case 9:{int tag=Byte(),n=Count();for(int i=0;i<n;i++)Skip(tag,depth+1);break;}
                case 10:{int tag;while((tag=Byte())!=0){Name();Skip(tag,depth+1);}break;}
                case 11:Advance(checked(Count()*4));break;case 12:Advance(checked(Count()*8));break;
                default:throw new InvalidDataException("Unsupported NBT tag.");
            }
        }
        public List<Tag> Compound(int payload)
        {
            Pos=payload;var tags=new List<Tag>();var names=new HashSet<string>();
            while(true){int start=Pos,type=Byte();if(type==0)return tags;
                string name=Name();if(!names.Add(name))throw new InvalidDataException("Duplicate NBT key.");
                int at=Pos;Skip(type,0);tags.Add(new(type,name,start,at,Pos));}
        }
        public int Root(){Pos=0;if(Byte()!=10)throw new InvalidDataException("Expected NBT compound.");Name();return Pos;}
    }
    internal static byte[] Decompress(byte[] data)
    {
        using var input=new MemoryStream(data);using var gzip=new GZipStream(input,CompressionMode.Decompress);
        using var output=new MemoryStream();var buffer=new byte[8192];int n;
        while((n=gzip.Read(buffer))>0){if(output.Length+n>Max)throw new InvalidDataException("Native NBT is too large.");output.Write(buffer,0,n);}
        return output.ToArray();
    }
    internal static byte[] Compress(byte[] data)
    {
        using var output=new MemoryStream();using(var gzip=new GZipStream(output,CompressionLevel.Optimal,true))gzip.Write(data);return output.ToArray();
    }
    private static bool TagUuid(byte[] bytes,Tag id,Guid uuid)
    {
        if(id.Type==11&&id.End-id.Payload==20&&BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(id.Payload,4))==4)
            return new Guid(bytes.AsSpan(id.Payload+4,16),bigEndian:true)==uuid;
        return id.Type==8&&id.End-id.Payload>=2&&Guid.TryParse(Encoding.UTF8.GetString(bytes,id.Payload+2,id.End-id.Payload-2),out var actual)&&actual==uuid;
    }
    internal static (byte[] Pc,byte[] Payload) ExtractNbt(byte[] data,Guid uuid,int box,int slot)
    {
        var bytes=Decompress(data);var scanner=new Scanner(bytes);var root=scanner.Compound(scanner.Root());
        var b=box==-1?null:root.SingleOrDefault(t=>t.Name=="Box"+box&&t.Type==10)??throw new InvalidDataException("Missing PC box.");
        var mon=(b==null?root:scanner.Compound(b.Payload)).SingleOrDefault(t=>t.Name=="Slot"+slot&&t.Type==10)??throw new InvalidOperationException("Empty source slot.");
        var id=scanner.Compound(mon.Payload).SingleOrDefault(t=>t.Name=="UUID")??throw new InvalidDataException("Missing UUID.");
        if(!TagUuid(bytes,id,uuid))throw new InvalidOperationException("Source Pokémon changed.");
        using var result=new MemoryStream();result.Write(bytes,0,mon.Start);result.Write(bytes,mon.End,bytes.Length-mon.End);
        return (Compress(result.ToArray()),bytes[mon.Payload..mon.End]);
    }
    internal static byte[] InsertNbt(byte[] data,byte[] payload,Guid uuid,int box,int slot)
    {
        var monScanner=new Scanner(payload);var mon=monScanner.Compound(0);
        if(monScanner.Pos!=payload.Length||!mon.Any(t=>t.Name=="UUID"&&TagUuid(payload,t,uuid)))throw new InvalidDataException("Invalid stored Pokémon payload.");
        var bytes=Decompress(data);var scanner=new Scanner(bytes);var root=scanner.Compound(scanner.Root());
        var b=box==-1?null:root.SingleOrDefault(t=>t.Name=="Box"+box&&t.Type==10)??throw new InvalidDataException("Missing PC box.");
        if((b==null?root:scanner.Compound(b.Payload)).Any(t=>t.Name=="Slot"+slot))throw new InvalidOperationException("Target slot is occupied.");
        // Check every native PC box for an existing UUID before restoring.
        if(box==-1&&root.Where(t=>t.Type==10&&t.Name.StartsWith("Slot",StringComparison.Ordinal)).Any(t=>scanner.Compound(t.Payload).Any(v=>v.Name=="UUID"&&TagUuid(bytes,v,uuid))))throw new InvalidOperationException("Pokémon UUID already exists in the party.");
        foreach(var record in root.Where(t=>t.Type==10&&t.Name.StartsWith("Box",StringComparison.Ordinal)))
        foreach(var candidate in scanner.Compound(record.Payload).Where(t=>t.Type==10&&t.Name.StartsWith("Slot",StringComparison.Ordinal)))
            if(scanner.Compound(candidate.Payload).Any(t=>t.Name=="UUID"&&TagUuid(bytes,t,uuid)))throw new InvalidOperationException("Pokémon UUID is already in this PC.");
        var name=Encoding.UTF8.GetBytes("Slot"+slot);
        using var result=new MemoryStream();int pos=b==null?bytes.Length-1:b.End-1;result.Write(bytes,0,pos);
        result.WriteByte(10);result.WriteByte((byte)(name.Length>>8));result.WriteByte((byte)name.Length);result.Write(name);result.Write(payload);
        result.Write(bytes,pos,bytes.Length-pos);return Compress(result.ToArray());
    }
    internal static byte[] MoveNbt(byte[] bytes,Guid uuid,int sb,int ss,int tb,int ts)
    {
        var scanner=new Scanner(bytes);var root=scanner.Compound(scanner.Root());
        Tag Box(int n)=>root.SingleOrDefault(t=>t.Name=="Box"+n&&t.Type==10)??throw new InvalidDataException("Missing PC box.");
        var source=Box(sb);var target=Box(tb);
        var sourceTags=scanner.Compound(source.Payload);var targetTags=scanner.Compound(target.Payload);
        var mon=sourceTags.SingleOrDefault(t=>t.Name=="Slot"+ss&&t.Type==10)??throw new InvalidOperationException("Source slot is empty.");
        if(targetTags.Any(t=>t.Name=="Slot"+ts))throw new InvalidOperationException("Target slot is occupied.");
        var id=scanner.Compound(mon.Payload).SingleOrDefault(t=>t.Name=="UUID")??throw new InvalidDataException("Missing Pokémon UUID.");
        bool matches=false;
        if(id.Type==11&&id.End-id.Payload==20&&BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(id.Payload,4))==4)
            matches=new Guid(bytes.AsSpan(id.Payload+4,16),bigEndian:true)==uuid;
        else if(id.Type==8&&id.End-id.Payload>=2)
            matches=Guid.TryParse(Encoding.UTF8.GetString(bytes,id.Payload+2,id.End-id.Payload-2),out var actual)&&actual==uuid;
        if(!matches)throw new InvalidOperationException("Source Pokémon changed; reload your PC.");
        // Build the target's named compound tag. Its payload is identical to
        // the original Pokémon's complete native NBT compound.
        var name=Encoding.UTF8.GetBytes("Slot"+ts);
        using var record=new MemoryStream();record.WriteByte(10);
        record.WriteByte((byte)(name.Length>>8));record.WriteByte((byte)name.Length);
        record.Write(name);record.Write(bytes,mon.Payload,mon.End-mon.Payload);
        int insertion=target.End-1;
        var changes=new[]{(start:mon.Start,end:mon.End,add:Array.Empty<byte>()),(start:insertion,end:insertion,add:record.ToArray())}.OrderBy(x=>x.start).ThenBy(x=>x.end);
        using var result=new MemoryStream();int cursor=0;
        foreach(var c in changes){if(c.start<cursor)throw new InvalidDataException("Overlapping NBT edit.");result.Write(bytes,cursor,c.start-cursor);result.Write(c.add);cursor=c.end;}
        result.Write(bytes,cursor,bytes.Length-cursor);return result.ToArray();
    }
}
