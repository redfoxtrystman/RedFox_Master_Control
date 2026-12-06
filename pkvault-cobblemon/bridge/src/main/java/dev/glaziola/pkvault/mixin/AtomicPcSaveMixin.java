package dev.glaziola.pkvault.mixin;
import com.cobblemon.mod.common.api.storage.PokemonStore;
import com.cobblemon.mod.common.api.storage.pc.PCStore;
import com.cobblemon.mod.common.api.storage.adapter.flatfile.OneToOneFileStoreAdapter;
import com.cobblemon.mod.common.api.storage.adapter.flatfile.NBTStoreAdapter;
import dev.glaziola.pkvault.minecraft.AtomicNativePcSave;
import dev.glaziola.pkvault.minecraft.NativePcReceiptCarrier;
import java.io.File;
import java.io.UncheckedIOException;
import java.util.UUID;
import net.minecraft.nbt.CompoundTag;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Shadow;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(value=OneToOneFileStoreAdapter.class,remap=false)
public abstract class AtomicPcSaveMixin {
    @Shadow public abstract File getFile(Class<? extends PokemonStore<?>> storeClass,UUID uuid);
    @Inject(method="save(Ljava/lang/Class;Ljava/util/UUID;Ljava/lang/Object;)V",at=@At("HEAD"),cancellable=true,remap=false)
    private void pkvault$saveMarkedPc(Class<? extends PokemonStore<?>> type,UUID uuid,Object serialized,CallbackInfo ci) {
        if(type!=PCStore.class || !((Object)this instanceof NBTStoreAdapter) ||
            !(serialized instanceof CompoundTag tag) || !tag.contains(NativePcReceiptCarrier.RECEIPT_TAG))return;
        try {
            AtomicNativePcSave.save(getFile(type,uuid).toPath(),tag);
            ci.cancel();
        } catch(java.io.IOException e) {throw new UncheckedIOException("Native PC transaction persistence failed",e);}
    }
}
