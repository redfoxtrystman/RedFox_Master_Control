using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace PKVault.Core.Cobblemon;

/// <summary>Native, world-scoped PKVault bank. Offline only, with exact native
/// payloads, source identity checks, a transaction journal and PC backups.
/// The journal is retained whenever either file has an unexpected hash.</summary>
internal static class CobblemonOfflineBank
{
    private const int MaxBank = 64*1024*1024;
    private static string Key(string path,Guid player)
    {
        var world=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if(OperatingSystem.IsWindows())world=world.ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(world+"\n"+player.ToString("D"))));
    }
    private static string BankFolder(string storage,string world,Guid player)=>Path.Combine(storage,"cobblemon",Key(world,player));
    private static string Digest(byte[] data)=>Convert.ToHexString(SHA256.HashData(data));
    private static async Task<byte[]> ReadBank(string path)
    {
        if(!File.Exists(path))return Encoding.UTF8.GetBytes("[]");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length>MaxBank)throw new InvalidDataException("Native bank is too large.");
        byte[] data=new byte[(int)file.Length];await file.ReadExactlyAsync(data);return data;
    }
    private static async Task Replace(string path,byte[] bytes)
    {
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{await CobblemonOfflineMove.WriteDurable(tmp,bytes);File.Move(tmp,path,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    private static string PcPath(string world,Guid player)
    {
        string id=player.ToString("D");string pc=Path.Combine(world,"pokemon","pcstore");
        string[] candidates=[Path.Combine(pc,id+".dat"),Path.Combine(pc,id[..2],id+".dat"),Path.Combine(pc,id+".json"),Path.Combine(pc,id[..2],id+".json")];
        var files=candidates.Where(File.Exists).ToArray();
        if(files.Length!=1)throw new InvalidOperationException("Cannot identify one native PC file.");
        if((File.GetAttributes(files[0])&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked PC files are not supported.");
        for(var dir=new FileInfo(files[0]).Directory;dir!=null&&dir.FullName!=world;dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked PC directories are not supported.");
        return files[0];
    }
    private static int CountPokemonUuid(JsonNode? node,Guid id)
    {
        if(node is JsonObject obj)
            return (obj.ContainsKey("Species")&&CobblemonOfflineMove.Matches(obj["UUID"],id)?1:0)+obj.Sum(x=>CountPokemonUuid(x.Value,id));
        if(node is JsonArray array)return array.Sum(x=>CountPokemonUuid(x,id));
        return 0;
    }
    private static async Task EnsureNoPartyDuplicate(string world,Guid player,Guid pokemon)
    {
        string id=player.ToString("D");
        foreach(var name in new[]{"playerpartystore","partystore"})
        {
            var folder=Path.Combine(world,"pokemon",name);
            foreach(var extension in new[]{".dat",".json"})
            foreach(var file in new[]{Path.Combine(folder,id+extension),Path.Combine(folder,id[..2],id+extension)})
            {
                if(!File.Exists(file))continue;
                var data=await CobblemonOfflineMove.ReadBounded(file);
                if(CountPokemonUuid(CobblemonWorldReader.ReadNative(data,extension),pokemon)>0)
                    throw new InvalidOperationException("That Pokémon UUID already exists in the party.");
            }
        }
    }
    private static JsonArray ParseBank(byte[] bytes)=>JsonNode.Parse(bytes)?.AsArray()??throw new InvalidDataException("Invalid native bank.");
    private static async Task Recover(string folder,string pc)
    {
        var journal=Path.Combine(folder,"pending.json");if(!File.Exists(journal))return;
        var raw=await ReadBank(journal);
        var j=JsonNode.Parse(raw)!.AsObject();
        var bank=Path.Combine(folder,"vault.json");var pcHash=Digest(await CobblemonOfflineMove.ReadBounded(pc));
        var bankHash=Digest(await ReadBank(bank));
        var beforePc=j["pcBefore"]!.GetValue<string>();var afterPc=j["pcAfter"]!.GetValue<string>();
        var beforeBank=j["bankBefore"]!.GetValue<string>();var afterBank=j["bankAfter"]!.GetValue<string>();
        if(pcHash==beforePc&&bankHash==beforeBank){File.Delete(journal);return;}
        if(pcHash==afterPc&&bankHash==afterBank){File.Delete(journal);return;}
        if(pcHash==afterPc&&bankHash==beforeBank)
        {
            var staged=Convert.FromBase64String(j["nextBank"]!.GetValue<string>());
            if(Digest(staged)!=afterBank)throw new InvalidDataException("Bank journal payload is damaged.");
            await Replace(pc+".old",await CobblemonOfflineMove.ReadBounded(pc));
            await Replace(bank,staged);File.Delete(journal);return;
        }
        throw new InvalidOperationException("An interrupted native bank transaction needs manual recovery. The journal and PC backup are retained; no Pokémon were overwritten.");
    }
    public static async Task Attach(JsonObject snapshot,string world,string storage)
    {
        if(!Guid.TryParse(snapshot["playerId"]?.GetValue<string>(),out var player))return;
        var folder=BankFolder(storage,world,player);var bank=Path.Combine(folder,"vault.json");
        snapshot["offlineBankEnabled"]=snapshot["worldLive"]?.GetValue<bool>()!=true && snapshot["pcAvailable"]?.GetValue<bool>()!=false;
        if(File.Exists(Path.Combine(folder,"pending.json")))
        {
            snapshot["offlineBankEnabled"]=false;
            snapshot["bankProblem"]="Interrupted bank transfer. Close Minecraft and select Recover bank in Saves.";
            return;
        }
        var entries=ParseBank(await ReadBank(bank));
        // Never publish the payload through the frontend. Only the metadata.
        var visible=new JsonArray();
        foreach(var node in entries)
        {
            var item=node!.DeepClone().AsObject();item.Remove("payload");visible.Add(item);
        }
        snapshot["nativeBank"]=visible;
        // If the original world contains a deposited UUID, do not permit
        // another custody change until that conflict is resolved.
        var ids=visible.Select(n=>n!["id"]!.GetValue<string>()).ToHashSet();
        if(snapshot["boxes"] is JsonArray boxes&&boxes.SelectMany(b=>b!["slots"]!.AsArray()).Any(s=>ids.Contains(s!["id"]!.GetValue<string>())))
        {
            snapshot["offlineBankEnabled"]=false;snapshot["bankProblem"]="A native bank UUID also exists in the PC. Resolve the conflict before moving Pokémon.";
        }
    }
    public static async Task Transfer(string path,string storage,Guid player,Guid pokemon,string direction,int box,int slot)
    {
        if(!Path.IsPathFullyQualified(path)||player==Guid.Empty||pokemon==Guid.Empty||direction is not ("DEPOSIT" or "WITHDRAW" or "RECOVER")||
            box<0||slot is <0 or >=30)throw new ArgumentException("Invalid native bank transfer.");
        string world=Path.GetFullPath(path);
        if(!File.Exists(Path.Combine(world,"level.dat"))||!File.Exists(Path.Combine(world,"session.lock")))throw new InvalidOperationException("Select a Minecraft world.");
        await CobblemonOfflineMove.Gate.WaitAsync();
        try
        {
            using var worldLock=new FileStream(Path.Combine(world,"session.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite);
            try{worldLock.Lock(0,1);}catch(IOException){throw new InvalidOperationException("Close Minecraft before transferring between the PC and native bank.");}
            try
            {
                var pc=PcPath(world,player);var folder=BankFolder(storage,world,player);Directory.CreateDirectory(folder);
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked native bank directory is not supported.");
                // A second desktop process must not alter this bank concurrently.
                using var bankLock=new FileStream(Path.Combine(folder,"bank.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                await Recover(folder,pc);
                if(direction=="RECOVER")return;
                var bankPath=Path.Combine(folder,"vault.json");byte[] beforeBank=await ReadBank(bankPath);var vault=ParseBank(beforeBank);
                var id=pokemon.ToString("D");var stored=vault.SingleOrDefault(n=>n!["id"]!.GetValue<string>()==id);
                var snapshot=await CobblemonWorldReader.Read(world,true);
                if(snapshot["playerId"]?.GetValue<string>()!=player.ToString("D"))throw new InvalidOperationException("The selected PC belongs to a different player.");
                var slots=snapshot["boxes"]!.AsArray().SelectMany(b=>b!["slots"]!.AsArray().Select(s=>(box:b!["index"]!.GetValue<int>(),slot:s!))).ToArray();
                if(vault.Any(n=>slots.Any(s=>s.slot["id"]!.GetValue<string>()==n!["id"]!.GetValue<string>())))throw new InvalidOperationException("Native bank UUID conflict.");
                byte[] beforePc=await CobblemonOfflineMove.ReadBounded(pc),afterPc;
                var format=Path.GetExtension(pc)==".dat"?"nbt":"json";
                int nativeCount=CountPokemonUuid(CobblemonWorldReader.ReadNative(beforePc,Path.GetExtension(pc)),pokemon);
                if(nativeCount!=(direction=="DEPOSIT"?1:0))throw new InvalidOperationException("Pokémon UUID conflict in the PC or its backup store.");
                await EnsureNoPartyDuplicate(world,player,pokemon);
                if(direction=="DEPOSIT")
                {
                    if(stored!=null)throw new InvalidOperationException("That Pokémon is already in the bank.");
                    var source=slots.SingleOrDefault(s=>s.box==box&&s.slot["index"]!.GetValue<int>()==slot&&s.slot["id"]!.GetValue<string>()==id).slot;
                    if(source==null)throw new InvalidOperationException("PC changed. Reload before depositing.");
                    byte[] payload;
                    if(format=="nbt"){var result=CobblemonOfflineMove.ExtractNbt(beforePc,pokemon,box,slot);afterPc=result.Pc;payload=result.Payload;}
                    else
                    {
                        var root=JsonNode.Parse(beforePc)!.AsObject();var b=root["Box"+box]!.AsObject();
                        var mon=b["Slot"+slot]!.AsObject();
                        if(!CobblemonOfflineMove.Matches(mon["UUID"],pokemon))throw new InvalidOperationException("Source UUID changed.");
                        payload=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(mon));b.Remove("Slot"+slot);afterPc=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(root));
                    }
                    var entry=source.DeepClone().AsObject();entry.Remove("native");entry.Remove("index");
                    entry["sourceBox"]=box;entry["sourceSlot"]=slot;entry["format"]=format;entry["payload"]=Convert.ToBase64String(payload);
                    vault.Add(entry);
                }
                else
                {
                    if(stored==null||stored["format"]?.GetValue<string>()!=format)throw new InvalidOperationException("No compatible native Pokémon in this bank.");
                    if(slots.Any(s=>s.slot["id"]!.GetValue<string>()==id))throw new InvalidOperationException("Pokémon already exists in the PC.");
                    var payload=Convert.FromBase64String(stored["payload"]!.GetValue<string>());
                    if(format=="nbt")afterPc=CobblemonOfflineMove.InsertNbt(beforePc,payload,pokemon,box,slot);
                    else
                    {
                        var root=JsonNode.Parse(beforePc)!.AsObject();var b=root["Box"+box]!.AsObject();
                        if(b.ContainsKey("Slot"+slot))throw new InvalidOperationException("Target slot occupied.");
                        var mon=JsonNode.Parse(payload)!.AsObject();if(!CobblemonOfflineMove.Matches(mon["UUID"],pokemon))throw new InvalidDataException("Stored UUID changed.");
                        b["Slot"+slot]=mon;afterPc=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(root));
                    }
                    vault.Remove(stored);
                }
                byte[] afterBank=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(vault));
                if(afterBank.Length>MaxBank/2)throw new InvalidOperationException("Native bank exceeds the transaction size limit.");
                var verify=await CobblemonOfflineMove.ReadBounded(pc);
                if(Digest(verify)!=Digest(beforePc))throw new InvalidOperationException("PC changed during transfer.");
                string backup=pc+".pkvault-bank-"+Guid.NewGuid().ToString("N")+".bak";
                await CobblemonOfflineMove.WriteDurable(backup,beforePc);
                await CobblemonOfflineMove.WriteDurable(Path.Combine(folder,"vault-before-"+Guid.NewGuid().ToString("N")+".bak"),beforeBank);
                var journal=new JsonObject{["pcBefore"]=Digest(beforePc),["pcAfter"]=Digest(afterPc),["bankBefore"]=Digest(beforeBank),["bankAfter"]=Digest(afterBank),["nextBank"]=Convert.ToBase64String(afterBank),["backup"]=backup};
                await Replace(Path.Combine(folder,"pending.json"),Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(journal)));
                await Replace(pc,afterPc);
                // Keep Cobblemon's automatic fallback consistent with the new PC.
                await Replace(pc+".old",afterPc);
                await Replace(bankPath,afterBank);
                File.Delete(Path.Combine(folder,"pending.json"));
            }
            finally{worldLock.Unlock(0,1);}
        }
        finally{CobblemonOfflineMove.Gate.Release();}
    }
}
