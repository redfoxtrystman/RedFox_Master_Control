package dev.glaziola.pkvault.mixin;

import com.cobblemon.mod.common.api.storage.pc.PCStore;
import com.cobblemon.mod.common.api.storage.PokemonStore;
import com.cobblemon.mod.common.api.storage.pc.PCPosition;
import dev.glaziola.pkvault.minecraft.NativePcReceiptCarrier;
import net.minecraft.core.RegistryAccess;
import net.minecraft.nbt.CompoundTag;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;
import java.util.UUID;

@Mixin(value=PCStore.class, remap=false)
public abstract class PcReceiptMixin implements NativePcReceiptCarrier {
    @Unique private CompoundTag pkvault$receipts=new CompoundTag();
    @Override public void pkvault$record(UUID transaction,String digest) {
        if (!digest.matches("[0-9a-f]{64}")) throw new IllegalArgumentException("Invalid receipt digest");
        String key=transaction.toString();
        if(pkvault$receipts.contains(key) && !pkvault$receipts.getString(key).equals(digest))
            throw new IllegalStateException("Transaction receipt collision");
        if(!pkvault$receipts.contains(key)&&pkvault$receipts.size()>=100000)
            throw new IllegalStateException("Receipt capacity exceeded");
        pkvault$receipts.putString(key,digest);
    }
    @Override public String pkvault$receipt(UUID transaction) {
        return pkvault$receipts.getString(transaction.toString());
    }
    @Inject(method="saveToNBT",at=@At("RETURN"),remap=false)
    private void pkvault$serialize(CompoundTag nbt,RegistryAccess registry,CallbackInfoReturnable<CompoundTag> cir) {
        if(!pkvault$receipts.isEmpty()) cir.getReturnValue().put(RECEIPT_TAG,pkvault$receipts.copy());
    }
    @Inject(method="loadFromNBT",at=@At("RETURN"),remap=false)
    private void pkvault$deserialize(CompoundTag nbt,RegistryAccess registry,CallbackInfoReturnable<PokemonStore<PCPosition>> cir) {
        pkvault$receipts=nbt.getCompound(RECEIPT_TAG).copy();
    }
}
