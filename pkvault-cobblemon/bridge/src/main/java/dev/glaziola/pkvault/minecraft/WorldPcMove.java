package dev.glaziola.pkvault.minecraft;

import com.cobblemon.mod.common.Cobblemon;
import com.cobblemon.mod.common.api.storage.pc.PCPosition;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import net.minecraft.server.level.ServerPlayer;
import java.io.IOException;
import java.nio.file.*;
import java.util.UUID;

/** Local world-folder request channel. Only exact existing PC moves to empty
 * slots are accepted; no imported payload, parties, or cross-world mutations. */
final class WorldPcMove {
    private WorldPcMove(){}
    static boolean tick(Path folder, UUID session, ServerPlayer player) throws IOException {
        Path request=folder.resolve("pc-move-request.json");
        if(!Files.isRegularFile(request,LinkOption.NOFOLLOW_LINKS))return false;
        if(Files.size(request)>4096){Files.delete(request);return false;}
        // Atomically claim the request before reading. Never process it twice.
        Path claimed=folder.resolve("pc-move-processing-"+UUID.randomUUID()+".json");
        Files.move(request,claimed,StandardCopyOption.ATOMIC_MOVE);
        JsonObject result=new JsonObject();boolean changed=false;
        try {
            var r=JsonParser.parseString(Files.readString(claimed)).getAsJsonObject();
            UUID transaction=UUID.fromString(r.get("transaction").getAsString());
            result.addProperty("transaction",transaction.toString());
            result.addProperty("session",session.toString());
            result.addProperty("status","REJECTED");
            long age=System.currentTimeMillis()-r.get("createdAtUnixMs").getAsLong();
            if(age< -5000||age>30000||!session.toString().equals(r.get("session").getAsString())||
                !player.getUUID().toString().equals(r.get("player").getAsString()))throw new IllegalArgumentException("World session changed or request expired.");
            int sb=r.get("sourceBox").getAsInt(),ss=r.get("sourceSlot").getAsInt(),tb=r.get("targetBox").getAsInt(),ts=r.get("targetSlot").getAsInt();
            var pc=Cobblemon.INSTANCE.getStorage().getPC(player);
            var party=Cobblemon.INSTANCE.getStorage().getParty(player);
            var source=new PCPosition(sb,ss);var target=new PCPosition(tb,ts);
            var ps=new com.cobblemon.mod.common.api.storage.party.PartyPosition(ss);
            var pt=new com.cobblemon.mod.common.api.storage.party.PartyPosition(ts);
            if(sb< -1||tb< -1||(sb==tb&&ss==ts)||(sb==-1?!party.isValidPosition(ps):!pc.isValidPosition(source))||(tb==-1?!party.isValidPosition(pt):!pc.isValidPosition(target)))
                throw new IllegalArgumentException("Invalid storage slot.");
            UUID id=UUID.fromString(r.get("pokemon").getAsString());
            var mon=sb==-1?party.get(ps):pc.get(source);
            var dest=tb==-1?party.get(pt):pc.get(target);
            if(mon==null||!mon.getUuid().equals(id)||dest!=null)
                throw new IllegalArgumentException("Storage changed or target is occupied.");
            if(sb==-1&&tb>=0&&(party.occupied()<=1||pc.get(id)!=null))throw new IllegalArgumentException("Keep at least one Pokémon in your party; duplicate UUIDs are blocked.");
            if(sb>=0&&tb==-1&&party.get(id)!=null)throw new IllegalArgumentException("Duplicate UUID in party.");
            // Same-store moves use the native swap. Cross-store moves mirror
            // Cobblemon's normal removal/insertion path on the server thread.
            result.addProperty("status","UNKNOWN");
            if(sb==-1&&tb==-1)party.swap(ps,pt);
            else if(sb>=0&&tb>=0)pc.swap(source,target);
            else if(sb==-1){
                if(!party.remove(mon))throw new IllegalStateException("Party removal failed.");
                try{pc.set(target,mon);}catch(RuntimeException failure){if(pc.get(id)==null&&party.get(ps)==null)party.set(ps,mon);throw failure;}
            }else{
                if(!pc.remove(mon))throw new IllegalStateException("PC removal failed.");
                try{party.set(pt,mon);}catch(RuntimeException failure){if(party.get(id)==null&&pc.get(source)==null)pc.set(source,mon);throw failure;}
            }
            var moved=tb==-1?party.get(pt):pc.get(target);
            if((sb==-1?party.get(ps):pc.get(source))==null&&moved!=null&&moved.getUuid().equals(id)){
                result.addProperty("status","APPLIED_IN_MEMORY");changed=true;
            }
        } catch(RuntimeException e) {
            result.addProperty("message",e.getMessage()==null?"Native PC move failed.":e.getMessage());
        } finally {
            if(result.has("transaction")){
                Path tmp=Files.createTempFile(folder,"pc-move-result-",".tmp");
                try{Files.writeString(tmp,result.toString());Files.move(tmp,folder.resolve("pc-move-result.json"),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);}
                finally{Files.deleteIfExists(tmp);}
            }
            Files.deleteIfExists(claimed);
        }
        return changed;
    }
}
