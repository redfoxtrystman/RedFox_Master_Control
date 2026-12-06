using System.Text;
using System.Text.Json.Nodes;

namespace PKVault.Core.Cobblemon;

internal static class CobblemonLiveMove
{
    private static readonly SemaphoreSlim Gate=new(1,1);
    public static async Task Move(string worldPath,Guid session,Guid player,Guid pokemon,int sb,int ss,int tb,int ts)
    {
        if(!Path.IsPathFullyQualified(worldPath)||session==Guid.Empty||player==Guid.Empty||pokemon==Guid.Empty||
            sb< -1||tb< -1||ss<0||ss>=(sb==-1?6:30)||ts<0||ts>=(tb==-1?6:30)||(sb==tb&&ss==ts))throw new ArgumentException("Invalid live PC move.");
        var world=Path.GetFullPath(worldPath);
        var folder=Path.Combine(world,"pkvault");
        if(!File.Exists(Path.Combine(world,"level.dat"))||!Directory.Exists(folder)||
            (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidOperationException("Select a world with the updated bridge.");
        await Gate.WaitAsync();
        try
        {
            var current=await CobblemonWorldReader.Read(world);
            if(current["worldLive"]?.GetValue<bool>()!=true||
               current["worldSession"]?.GetValue<string>()!=session.ToString()||
               current["playerId"]?.GetValue<string>()!=player.ToString())
                throw new InvalidOperationException("The Minecraft world session changed. Reload your world.");
            var request=Path.Combine(folder,"pc-move-request.json");
            if(File.Exists(request))throw new InvalidOperationException("A PC move is still pending in Minecraft.");
            var tx=Guid.NewGuid();
            var payload=new JsonObject{["transaction"]=tx.ToString(),["session"]=session.ToString(),["player"]=player.ToString(),
                ["pokemon"]=pokemon.ToString(),["sourceBox"]=sb,["sourceSlot"]=ss,["targetBox"]=tb,["targetSlot"]=ts,
                ["createdAtUnixMs"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
            var temp=Path.Combine(folder,"pc-move-"+tx.ToString("N")+".tmp");
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {await stream.WriteAsync(Encoding.UTF8.GetBytes(CobblemonWorldReader.Serialize(payload)));stream.Flush(true);}
                File.Move(temp,request,false);
            }finally{if(File.Exists(temp))File.Delete(temp);}
            var resultPath=Path.Combine(folder,"pc-move-result.json");
            for(var i=0;i<40;i++)
            {
                await Task.Delay(250);
                if(!File.Exists(resultPath))continue;
                JsonObject? result;
                try{
                    using var file=new FileStream(resultPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
                    if(file.Length>8192)continue;
                    result=(await JsonNode.ParseAsync(file))?.AsObject();
                }catch(IOException){continue;}catch(System.Text.Json.JsonException){continue;}
                if(result?["transaction"]?.GetValue<string>()!=tx.ToString()||result["session"]?.GetValue<string>()!=session.ToString())continue;
                if(result["status"]?.GetValue<string>()=="APPLIED_IN_MEMORY")return;
                throw new InvalidOperationException(result["message"]?.GetValue<string>()??"Native move rejected or uncertain. Reload before trying again.");
            }
            throw new InvalidOperationException("Minecraft has not confirmed this move. Unpause the world and refresh before retrying; the request expires after 30 seconds.");
        }
        finally{Gate.Release();}
    }
}
