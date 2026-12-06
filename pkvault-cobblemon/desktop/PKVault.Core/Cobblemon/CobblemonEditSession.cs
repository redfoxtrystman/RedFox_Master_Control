using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;

namespace PKVault.Core.Cobblemon;

// One native operation per session until a multi-store transactional batch is
// supported. Uses PKVault's real action list, save command and reset lifecycle.
// Nothing is written by the drag handler. The original native writers remain
// responsible for lock acquisition, identity checks and durable backups.
internal static class CobblemonEditSession
{
    internal sealed record Change(string World,Guid Player,Guid Pokemon,string Kind,int SourceBox,int SourceSlot,int TargetBox,int TargetSlot,string? SharedBox,int? SharedSlot,JsonObject Entry,Func<Task> Commit);
    private static Change? pending;
    internal static bool HasPending=>pending!=null;
    internal static void Reset()=>pending=null;
    private static string Normalize(string path)
    {
        var p=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return string.Equals(Path.GetFileName(p),"level.dat",StringComparison.OrdinalIgnoreCase)?Path.GetDirectoryName(p)!:p;
    }
    private static bool SameWorld(string a,string b)=>string.Equals(Normalize(a),Normalize(b),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    private static JsonArray Slots(JsonObject snapshot,int box)=>box==-1
        ?snapshot["party"]!.AsArray()
        :snapshot["boxes"]!.AsArray().SingleOrDefault(n=>n?["index"]?.GetValue<int>()==box)?["slots"]?.AsArray()??throw new InvalidOperationException("Native box no longer exists.");
    private static bool IsPokemon(JsonNode? n,Guid pokemon)=>string.Equals(n?["id"]?.GetValue<string>(),pokemon.ToString("D"),StringComparison.OrdinalIgnoreCase);
    internal static JsonObject Source(JsonObject snapshot,int box,int slot,Guid pokemon)
        =>Slots(snapshot,box).SingleOrDefault(n=>IsPokemon(n,pokemon)&&n!["index"]!.GetValue<int>()==slot)?.AsObject()??throw new InvalidOperationException("Source Pokémon changed. Reload the save.");
    internal static void Empty(JsonObject snapshot,int box,int slot)
    {
        if(box< -1||slot<0||slot>=(box==-1?6:30)||Slots(snapshot,box).Any(n=>n?["index"]?.GetValue<int>()==slot))
            throw new InvalidOperationException("Target slot is invalid or occupied.");
    }
    internal static async Task Stage(ISessionService session,Change change)
    {
        await session.EnsureSessionCreated();
        if(HasPending||!session.HasEmptyActionList())throw new InvalidOperationException("Save or discard pending PKVault changes before staging another native move.");
        string name=change.Entry["speciesId"]?.GetValue<string>()??"Cobblemon";
        string from=change.Kind=="WITHDRAW"?"PKVault":"Minecraft";
        string to=change.Kind=="DEPOSIT"?"PKVault":"Minecraft";
        string box=change.Kind=="DEPOSIT"?"Bank":change.TargetBox==-1?"Party":"Box "+(change.TargetBox+1);
        int slot=change.Kind=="DEPOSIT"?change.SharedSlot??0:change.TargetSlot;
        var payload=new DataActionPayload(DataActionType.MOVE_PKM,[name,null,null,box,slot+1,false,null,"COBBLEMON_NATIVE",from,to]);
        pending=change;
        session.Actions.Add(new SessionService.ActionRecord((scope,flags)=>{
            pending=change;
            return Task.FromResult(payload);
        },payload));
    }
    internal static async Task Commit()
    {
        var action=pending??throw new InvalidOperationException("No pending native action.");
        await action.Commit();
        pending=null;
    }
    private static JsonObject BankEntry(Change c)
    {
        var item=c.Entry.DeepClone().AsObject();item.Remove("native");item.Remove("index");item.Remove("payload");
        item["sourceBox"]=c.SourceBox;item["sourceSlot"]=c.SourceSlot;
        item["sharedBoxId"]=c.SharedBox;item["sharedSlot"]=c.SharedSlot.HasValue?JsonValue.Create(c.SharedSlot.Value):null;
        item["worldPath"]=Normalize(c.World);item["playerId"]=c.Player.ToString("D");
        item["pending"]=true;return item;
    }
    internal static JsonArray ProjectBank(JsonArray bank)
    {
        var c=pending;if(c==null)return bank;
        if(c.Kind=="DEPOSIT"&&c.SharedBox!=null&&!bank.Any(n=>IsPokemon(n,c.Pokemon)))bank.Add(BankEntry(c));
        if(c.Kind=="WITHDRAW")foreach(var item in bank.Where(n=>IsPokemon(n,c.Pokemon)).ToArray())bank.Remove(item);
        return bank;
    }
    internal static void ProjectWorld(string path,JsonObject snapshot)
    {
        var c=pending;if(c==null)return;
        snapshot["pendingNativeEdit"]=true;
        if(!SameWorld(path,c.World)||snapshot["playerId"]?.GetValue<string>()!=c.Player.ToString("D"))return;
        var bank=snapshot["nativeBank"] as JsonArray??new JsonArray();
        if(snapshot["nativeBank"]==null)snapshot["nativeBank"]=bank;
        if(c.Kind is "MOVE" or "DEPOSIT")
        {
            var source=Slots(snapshot,c.SourceBox);
            var item=source.FirstOrDefault(n=>IsPokemon(n,c.Pokemon)&&n!["index"]!.GetValue<int>()==c.SourceSlot);
            if(item==null){snapshot["worldNotice"]="The native save changed since staging. Discard or retry Save after checking the source.";return;}
            if(c.Kind=="MOVE"&&Slots(snapshot,c.TargetBox).Any(n=>n?["index"]?.GetValue<int>()==c.TargetSlot)){snapshot["worldNotice"]="The target changed since staging.";return;}
            source.Remove(item);
        }
        if(c.Kind=="DEPOSIT")
        {
            if(!bank.Any(n=>IsPokemon(n,c.Pokemon)))bank.Add(BankEntry(c));
        }
        else
        {
            var target=Slots(snapshot,c.TargetBox);
            if(target.Any(n=>n?["index"]?.GetValue<int>()==c.TargetSlot))return;
            var item=c.Entry.DeepClone().AsObject();item["index"]=c.TargetSlot;
            target.Add(item);
            if(c.Kind=="WITHDRAW")foreach(var row in bank.Where(n=>IsPokemon(n,c.Pokemon)).ToArray())bank.Remove(row);
        }
    }
}
