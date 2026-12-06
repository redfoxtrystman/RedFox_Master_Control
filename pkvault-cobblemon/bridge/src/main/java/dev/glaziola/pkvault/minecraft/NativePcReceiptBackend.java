package dev.glaziola.pkvault.minecraft;

import com.cobblemon.mod.common.Cobblemon;
import com.cobblemon.mod.common.api.storage.factory.FileBackedPokemonStoreFactory;
import com.cobblemon.mod.common.api.storage.adapter.flatfile.NBTStoreAdapter;
import com.cobblemon.mod.common.api.storage.pc.PCStore;
import com.cobblemon.mod.common.api.storage.pc.PCPosition;
import com.cobblemon.mod.common.pokemon.Pokemon;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import com.mojang.serialization.JsonOps;
import dev.glaziola.pkvault.bridge.PcReceipt;
import dev.glaziola.pkvault.bridge.TransferJournal;
import dev.glaziola.pkvault.mixin.StoreFactoryAccess;
import dev.glaziola.pkvault.mixin.StoreManagerAccess;
import net.minecraft.nbt.NbtAccounter;
import net.minecraft.nbt.NbtIo;
import net.minecraft.server.level.ServerPlayer;
import java.io.IOException;
import java.nio.file.Path;
import java.util.UUID;
import java.util.concurrent.TimeUnit;
import static dev.glaziola.pkvault.bridge.TransferJournal.*;

/** Experimental receipt-backed mutation adapter. Not registered in commands/HTTP yet.
 * Supported scope: single authoritative stock NBT factory, exact native PC, same world.
 * A missing receipt is UNKNOWN, never permission to retry a mutation. */
public final class NativePcReceiptBackend implements TransferJournal.DurablePc {
    private final ServerPlayer player;
    private final UUID world;
    private final PCStore pc;
    private final FileBackedPokemonStoreFactory<?> factory;
    private final StoreFactoryAccess access;
    private final NativePcReceiptCarrier carrier;
    private final Path path;

    public NativePcReceiptBackend(ServerPlayer player,UUID world)throws IOException {
        this.player=player;this.world=world;
        if(!player.getServer().isSameThread() || player.getServer().isDedicatedServer() ||
            !player.getServer().isSingleplayerOwner(player.getGameProfile()))
            throw new IOException("Requires authoritative local owner server thread");
        var manager=Cobblemon.INSTANCE.getStorage();
        if(!((Object)manager instanceof StoreManagerAccess m))throw new IOException("Receipt manager mixin unavailable");
        var iterator=m.pkvault$getFactories().iterator();
        if(!iterator.hasNext()||!(iterator.next() instanceof FileBackedPokemonStoreFactory<?> f)||iterator.hasNext())
            throw new IOException("Requires one standard file-backed storage factory");
        factory=f;
        if(!((Object)factory instanceof StoreFactoryAccess a)||!(a.pkvault$getAdapter() instanceof NBTStoreAdapter nbt)||nbt.getClass()!=NBTStoreAdapter.class)
            throw new IOException("Custom or non-NBT backend is not supported");
        access=a;
        pc=manager.getPC(player);
        if(pc.getClass()!=PCStore.class||!((Object)pc instanceof NativePcReceiptCarrier c)||!factory.isCached(pc))
            throw new IOException("Native receipt-capable PC unavailable");
        carrier=c;
        path=nbt.getFile(PCStore.class,pc.getUuid()).toPath().toAbsolutePath();
        // Fail before mutation if the host cannot guarantee the journal/PC
        // directory flush. In particular this is not yet a Windows solution.
        AtomicNativePcSave.requireDirectoryDurability(path.getParent());
    }

    private void ensureIdentity(Entry e)throws IOException {
        if(!player.getServer().isSameThread()||!world.equals(e.world())||!player.getUUID().equals(e.player())||
            !pc.getUuid().equals(e.player())||Cobblemon.INSTANCE.getStorage().getPC(player)!=pc)
            throw new IOException("Native PC identity changed");
    }
    private void waitForSaves()throws IOException {
        try {access.pkvault$getSaveExecutor().submit(()->{}).get(15,TimeUnit.SECONDS);}
        catch(InterruptedException e){Thread.currentThread().interrupt();throw new IOException("PC save interrupted",e);}
        catch(Exception e){throw new IOException("PC save barrier failed",e);}
    }
    @Override public Outcome receipt(Entry e)throws IOException {
        ensureIdentity(e);
        waitForSaves();
        if(!java.nio.file.Files.isRegularFile(path))return Outcome.UNKNOWN;
        var saved=NbtIo.readCompressed(path,NbtAccounter.unlimitedHeap());
        String expected=PcReceipt.digest(e);
        return expected.equals(saved.getCompound(NativePcReceiptCarrier.RECEIPT_TAG).getString(e.transaction().toString()))
            && expected.equals(carrier.pkvault$receipt(e.transaction())) ? Outcome.APPLIED : Outcome.UNKNOWN;
    }
    @Override public Outcome applyOnce(Entry e)throws IOException {
        ensureIdentity(e);
        if(!carrier.pkvault$receipt(e.transaction()).isEmpty())return receipt(e);
        var position=new PCPosition(e.box(),e.slot());
        if(!pc.isValidPosition(position))return Outcome.NOT_APPLIED;
        var payload=JsonParser.parseString(e.nativePayload()).getAsJsonObject();
        var existing=pc.get(position);
        if(e.direction()==Direction.DEPOSIT) {
            if(existing==null||!existing.getUuid().equals(e.pokemon())||
                !existing.saveToJSON(player.registryAccess(),new JsonObject()).equals(payload))return Outcome.NOT_APPLIED;
            // Party is never exposed or mutated: check duplicate UUID only.
            if(Cobblemon.INSTANCE.getStorage().getParty(player).get(e.pokemon())!=null||
                pc.getBackupStore().get(e.pokemon())!=null)return Outcome.NOT_APPLIED;
            if(!pc.remove(existing))return Outcome.UNKNOWN;
        } else {
            if(existing!=null||pc.get(e.pokemon())!=null||pc.getBackupStore().get(e.pokemon())!=null||
                Cobblemon.INSTANCE.getStorage().getParty(player).get(e.pokemon())!=null)return Outcome.NOT_APPLIED;
            // Strict codec result, not the instance loader that can ignore
            // decode failures. Reject any native payload that changes on roundtrip.
            Pokemon restored=Pokemon.getCODEC().parse(player.registryAccess().createSerializationContext(JsonOps.INSTANCE),payload).getOrThrow();
            if(!restored.getUuid().equals(e.pokemon())||
                !restored.saveToJSON(player.registryAccess(),new JsonObject()).equals(payload))return Outcome.NOT_APPLIED;
            pc.set(position,restored);
            if(pc.get(position)!=restored)return Outcome.UNKNOWN;
        }
        carrier.pkvault$record(e.transaction(),PcReceipt.digest(e));
        factory.save(pc,player.registryAccess());
        return receipt(e);
    }
}
