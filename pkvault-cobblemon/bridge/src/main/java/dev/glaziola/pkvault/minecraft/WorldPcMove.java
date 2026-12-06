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
            var source=new PCPosition(r.get("sourceBox").getAsInt(),r.get("sourceSlot").getAsInt());
            var target=new PCPosition(r.get("targetBox").getAsInt(),r.get("targetSlot").getAsInt());
            var pc=Cobblemon.INSTANCE.getStorage().getPC(player);
            if(source.equals(target)||!pc.isValidPosition(source)||!pc.isValidPosition(target))
                throw new IllegalArgumentException("Invalid PC slot.");
            UUID id=UUID.fromString(r.get("pokemon").getAsString());
            var mon=pc.get(source);
            if(mon==null||!mon.getUuid().equals(id)||pc.get(target)!=null)
                throw new IllegalArgumentException("PC changed or target is occupied.");
            // Native Cobblemon operation updates storage and its observers.
            // Once called, exceptions are UNKNOWN rather than retryable.
            result.addProperty("status","UNKNOWN");
            pc.swap(source,target);
            var moved=pc.get(target);
            if(pc.get(source)==null&&moved!=null&&moved.getUuid().equals(id)){
                result.addProperty("status","APPLIED_IN_MEMORY");
                changed=true;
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
