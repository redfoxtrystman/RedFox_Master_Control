package dev.glaziola.pkvault.mixin;
import com.cobblemon.mod.common.api.storage.factory.FileBackedPokemonStoreFactory;
import com.cobblemon.mod.common.api.storage.adapter.flatfile.FileStoreAdapter;
import java.util.concurrent.ExecutorService;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;
@Mixin(value=FileBackedPokemonStoreFactory.class,remap=false)
public interface StoreFactoryAccess {
    @Accessor("adapter") FileStoreAdapter<?> pkvault$getAdapter();
    @Accessor("saveExecutor") ExecutorService pkvault$getSaveExecutor();
}
