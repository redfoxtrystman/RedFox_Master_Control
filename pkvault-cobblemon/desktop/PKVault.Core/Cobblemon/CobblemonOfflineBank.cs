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
    private static string StorePath(string world,Guid player,int box)
    {
        string id=player.ToString("D");
        var roots=(box==-1?new[]{"playerpartystore","partystore"}:new[]{"pcstore"}).Select(n=>Path.Combine(world,"pokemon",n));
        var candidates=roots.SelectMany(pc=>new[]{Path.Combine(pc,id+".dat"),Path.Combine(pc,id[..2],id+".dat"),Path.Combine(pc,id+".json"),Path.Combine(pc,id[..2],id+".json")});
        var files=candidates.Where(File.Exists).ToArray();
        if(files.Length!=1)throw new InvalidOperationException("Cannot identify one native party or PC file.");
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
        if(j["storePath"] is JsonValue recorded&&!string.Equals(recorded.GetValue<string>(),pc,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))throw new InvalidOperationException("Interrupted transaction belongs to another native store. Keep its journal and recover that store first.");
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
    // Native payloads keep their original format and owner. Their shared box
    // coordinate is in the same namespace as PKVault's normal BoxEntity IDs.
    // Include staged journal records when checking reservations, so an
    // interrupted two-file move cannot free a slot prematurely.
    public static async Task<JsonArray> SharedSlots(string storage,bool reservations=false)
    {
        var result=new JsonArray();
        var root=Path.Combine(storage,"cobblemon");
        if(!Directory.Exists(root))return result;
        if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked native bank root.");
        foreach(var folder in Directory.EnumerateDirectories(root))
        {
            if(Path.GetFileName(folder).Length!=64)continue;
            if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Linked native bank folder.");
            var entries=ParseBank(await ReadBank(Path.Combine(folder,"vault.json")));
            var pending=Path.Combine(folder,"pending.json");
            var interrupted=File.Exists(pending);
            if(reservations&&interrupted)
            {
                var journal=JsonNode.Parse(await ReadBank(pending))!.AsObject();
                var staged=Convert.FromBase64String(journal["nextBank"]!.GetValue<string>());
                if(Digest(staged)!=journal["bankAfter"]!.GetValue<string>())throw new InvalidDataException("Damaged native bank journal.");
                foreach(var node in ParseBank(staged))entries.Add(node!.DeepClone());
            }
            foreach(var node in entries)
            {
                if(node?["sharedBoxId"] is not JsonValue box||!box.TryGetValue<string>(out var boxId)||node["sharedSlot"] is not JsonValue pos||!pos.TryGetValue<int>(out var slot))continue;
                if(string.IsNullOrWhiteSpace(boxId)||slot<0||slot>=300)throw new InvalidDataException("Invalid shared native slot.");
                var item=node.DeepClone().AsObject();
                item.Remove("payload");item["pending"]=interrupted;
                result.Add(item);
            }
        }
        return result;
    }
    public static async Task GuardSharedSlot(string storage,string boxId,int slot)
    {
        if((await SharedSlots(storage,true)).Any(n=>n!["sharedBoxId"]!.GetValue<string>()==boxId&&n["sharedSlot"]!.GetValue<int>()==slot))
            throw new InvalidOperationException("This PKVault slot contains a native Cobblemon Pokémon.");
    }
    public static async Task GuardSharedBox(string storage,string boxId,int? slotCount=null)
    {
        if((await SharedSlots(storage,true)).Any(n=>n!["sharedBoxId"]!.GetValue<string>()==boxId&&(!slotCount.HasValue||n["sharedSlot"]!.GetValue<int>()>=slotCount.Value)))
            throw new InvalidOperationException("Move the native Cobblemon Pokémon before deleting or resizing this box.");
    }
    public static async Task Attach(JsonObject snapshot,string world,string storage)
    {
        if(!Guid.TryParse(snapshot["playerId"]?.GetValue<string>(),out var player))return;
        var folder=BankFolder(storage,world,player);var bank=Path.Combine(folder,"vault.json");
        snapshot["offlineBankEnabled"]=snapshot["worldLive"]?.GetValue<bool>()!=true && (snapshot["pcAvailable"]?.GetValue<bool>()!=false || snapshot["partyAvailable"]?.GetValue<bool>()==true);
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
        foreach(var item in await SharedSlots(storage))
            if(item?["playerId"]?.GetValue<string>()==player.ToString("D")&&item["pending"]?.GetValue<bool>()!=true&&!visible.Any(n=>n!["id"]!.GetValue<string>()==item["id"]!.GetValue<string>()))visible.Add(item.DeepClone());
        snapshot["nativeBank"]=visible;
        if(snapshot["icons"] is JsonArray icons)
            foreach(var entry in visible)
                if(entry?["storedIcon"] is JsonObject icon&&!icons.Any(n=>n?["id"]?.GetValue<string>()==icon["id"]?.GetValue<string>()))icons.Add(icon.DeepClone());
        // If the original world contains a deposited UUID, do not permit
        // another custody change until that conflict is resolved.
        var ids=visible.Select(n=>n!["id"]!.GetValue<string>()).ToHashSet();
        if(snapshot["boxes"] is JsonArray boxes&&boxes.SelectMany(b=>b!["slots"]!.AsArray()).Concat(snapshot["party"] as JsonArray??new JsonArray()).Any(s=>ids.Contains(s!["id"]!.GetValue<string>())))
        {
            snapshot["offlineBankEnabled"]=false;snapshot["bankProblem"]="A native bank UUID also exists in the PC. Resolve the conflict before moving Pokémon.";
        }
    }
    public static async Task Transfer(string path,string storage,Guid player,Guid pokemon,string direction,int box,int slot,string? sharedBoxId=null,int? sharedSlot=null)
    {
        if(!Path.IsPathFullyQualified(path)||player==Guid.Empty||pokemon==Guid.Empty||direction is not ("DEPOSIT" or "WITHDRAW" or "RECOVER")||
            box< -1||slot<0||slot>=(box==-1?6:30))throw new ArgumentException("Invalid native bank transfer.");
        string world=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if(string.Equals(Path.GetFileName(world),"level.dat",StringComparison.OrdinalIgnoreCase))world=Path.GetDirectoryName(world)!;
        if(!File.Exists(Path.Combine(world,"level.dat"))||!File.Exists(Path.Combine(world,"session.lock")))throw new InvalidOperationException("Select a Minecraft world.");
        await CobblemonOfflineMove.Gate.WaitAsync();
        try
        {
            using var worldLock=new FileStream(Path.Combine(world,"session.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite);
            try{worldLock.Lock(0,1);}catch(IOException){throw new InvalidOperationException("Close Minecraft before transferring between the PC and native bank.");}
            try
            {
                var pc=StorePath(world,player,box);var folder=BankFolder(storage,world,player);
                // A shared bank record belongs to the player, not the source
                // world. Use its original custody file in the destination
                // transaction, never copy the Pokémon into a second bank.
                if(direction=="WITHDRAW")
                {
                    var matches=(await SharedSlots(storage,true)).Where(n=>n!["id"]!.GetValue<string>()==pokemon.ToString("D")).ToArray();
                    if(matches.Length>0)
                    {
                        if(matches.Length!=1||matches[0]!["playerId"]?.GetValue<string>()!=player.ToString("D")||matches[0]!["pending"]?.GetValue<bool>()==true)
                            throw new InvalidOperationException("Native custody is ambiguous, pending, or belongs to another player.");
                        folder=BankFolder(storage,matches[0]!["worldPath"]!.GetValue<string>(),player);
                    }
                }
                Directory.CreateDirectory(folder);
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("Linked native bank directory is not supported.");
                // A second desktop process must not alter this bank concurrently.
                using var bankLock=new FileStream(Path.Combine(folder,"bank.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                await Recover(folder,pc);
                if(direction=="RECOVER")return;
                var bankPath=Path.Combine(folder,"vault.json");byte[] beforeBank=await ReadBank(bankPath);var vault=ParseBank(beforeBank);
                var id=pokemon.ToString("D");var stored=vault.SingleOrDefault(n=>n!["id"]!.GetValue<string>()==id);
                var snapshot=await CobblemonWorldReader.Read(world,true);
                if(snapshot["playerId"]?.GetValue<string>()!=player.ToString("D"))throw new InvalidOperationException("The selected PC belongs to a different player.");
                var slots=snapshot["boxes"]!.AsArray().SelectMany(b=>b!["slots"]!.AsArray().Select(s=>(box:b!["index"]!.GetValue<int>(),slot:s!))).Concat((snapshot["party"] as JsonArray??new JsonArray()).Select(s=>(box:-1,slot:s!))).ToArray();
                if(vault.Any(n=>slots.Any(s=>s.slot["id"]!.GetValue<string>()==n!["id"]!.GetValue<string>())))throw new InvalidOperationException("Native bank UUID conflict.");
                byte[] beforePc=await CobblemonOfflineMove.ReadBounded(pc),afterPc;
                var format=Path.GetExtension(pc)==".dat"?"nbt":"json";
                int nativeCount=CountPokemonUuid(CobblemonWorldReader.ReadNative(beforePc,Path.GetExtension(pc)),pokemon);
                if(nativeCount!=(direction=="DEPOSIT"?1:0))throw new InvalidOperationException("Pokémon UUID conflict in the PC or its backup store.");
                if(box>=0)await EnsureNoPartyDuplicate(world,player,pokemon);
                else
                {
                    try {
                        var other=StorePath(world,player,0);
                        if(CountPokemonUuid(CobblemonWorldReader.ReadNative(await CobblemonOfflineMove.ReadBounded(other),Path.GetExtension(other)),pokemon)>0)
                            throw new InvalidDataException("Pokémon UUID already exists in the PC.");
                    } catch(InvalidOperationException) when(snapshot["pcAvailable"]?.GetValue<bool>()==false) { }
                    if(slots.Count(s=>s.slot["id"]!.GetValue<string>()==id)!=(direction=="DEPOSIT"?1:0))
                        throw new InvalidOperationException("Native party UUID conflict.");
                }
                if(direction=="DEPOSIT")
                {
                    if(stored!=null||(await SharedSlots(storage,true)).Any(n=>n!["id"]!.GetValue<string>()==id))throw new InvalidOperationException("That Pokémon is already in the bank.");
                    if(sharedBoxId!=null)
                    {
                        if(!sharedSlot.HasValue||sharedSlot.Value<0||sharedSlot.Value>=300)throw new ArgumentException("Invalid shared bank slot.");
                        await GuardSharedSlot(storage,sharedBoxId,sharedSlot.Value);
                    }
                    var source=slots.SingleOrDefault(s=>s.box==box&&s.slot["index"]!.GetValue<int>()==slot&&s.slot["id"]!.GetValue<string>()==id).slot;
                    if(source==null)throw new InvalidOperationException("PC changed. Reload before depositing.");
                    byte[] payload;
                    if(format=="nbt"){var result=CobblemonOfflineMove.ExtractNbt(beforePc,pokemon,box,slot);afterPc=result.Pc;payload=result.Payload;}
                    else
                    {
                        var root=JsonNode.Parse(beforePc)!.AsObject();var b=box==-1?root:root["Box"+box]!.AsObject();
                        var mon=b["Slot"+slot]!.AsObject();
                        if(!CobblemonOfflineMove.Matches(mon["UUID"],pokemon))throw new InvalidOperationException("Source UUID changed.");
                        payload=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(mon));b.Remove("Slot"+slot);afterPc=Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(root));
                    }
                    var entry=source.DeepClone().AsObject();entry.Remove("native");entry.Remove("index");
                    var iconKey=entry["iconKey"]?.GetValue<string>()??"owned:"+id;
                    if(snapshot["icons"] is JsonArray icons&&icons.FirstOrDefault(n=>n?["id"]?.GetValue<string>()==iconKey) is JsonObject icon)entry["storedIcon"]=icon.DeepClone();
                    if(snapshot["iconFiles"] is JsonObject iconFiles&&iconFiles[iconKey] is JsonValue file)entry["storedIconFile"]=file.DeepClone();
                    entry["sourceBox"]=box;entry["sourceSlot"]=slot;entry["format"]=format;entry["payload"]=Convert.ToBase64String(payload);
                    if(sharedBoxId!=null)
                    {
                        entry["sharedBoxId"]=sharedBoxId;entry["sharedSlot"]=sharedSlot!.Value;
                        entry["worldPath"]=world;entry["playerId"]=player.ToString("D");
                    }
                    vault.Add(entry);
                }
                else
                {
                    if(stored==null||stored["format"]?.GetValue<string>()!=format)throw new InvalidOperationException("No compatible native Pokémon in this bank.");
                    if(folder!=BankFolder(storage,world,player))
                    {
                        var species=stored["speciesId"]!.GetValue<string>();
                        var registry=snapshot["speciesRegistry"] as JsonArray;
                        var targetSpecies=registry?.FirstOrDefault(n=>n?["id"]?.GetValue<string>()==species&&n["implemented"]?.GetValue<bool>()==true);
                        if(targetSpecies==null)throw new InvalidOperationException("Open the destination world with the bridge and install the Pokémon's species add-on before withdrawing.");
                        var form=stored["form"]?.GetValue<string>();
                        if(!string.IsNullOrWhiteSpace(form)&&form!="normal"&&form!="standard"&&!(targetSpecies["forms"] as JsonArray??new JsonArray()).Any(f=>string.Equals(f?["name"]?.GetValue<string>(),form,StringComparison.OrdinalIgnoreCase)))
                            throw new InvalidOperationException("The destination world does not support this Pokémon's form.");
                    }
                    if(slots.Any(s=>s.slot["id"]!.GetValue<string>()==id))throw new InvalidOperationException("Pokémon already exists in the PC.");
                    var payload=Convert.FromBase64String(stored["payload"]!.GetValue<string>());
                    if(format=="nbt")afterPc=CobblemonOfflineMove.InsertNbt(beforePc,payload,pokemon,box,slot);
                    else
                    {
                        var root=JsonNode.Parse(beforePc)!.AsObject();var b=box==-1?root:root["Box"+box]!.AsObject();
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
                var journal=new JsonObject{["storePath"]=pc,["pcBefore"]=Digest(beforePc),["pcAfter"]=Digest(afterPc),["bankBefore"]=Digest(beforeBank),["bankAfter"]=Digest(afterBank),["nextBank"]=Convert.ToBase64String(afterBank),["backup"]=backup};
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
