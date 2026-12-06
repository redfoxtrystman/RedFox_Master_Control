package dev.glaziola.pkvault.neoforge;
import dev.glaziola.pkvault.client.NativeIconRenderer;
import net.neoforged.api.distmarker.Dist;
import net.neoforged.bus.api.SubscribeEvent;
import net.neoforged.fml.common.EventBusSubscriber;
import net.neoforged.neoforge.client.event.RenderGuiEvent;
import net.neoforged.neoforge.client.event.ScreenEvent;
@EventBusSubscriber(modid="pkvaultbridge",value=Dist.CLIENT)
public final class NativeIconEvents {
    @SubscribeEvent public static void afterScreen(ScreenEvent.Render.Post event) { NativeIconRenderer.frame(); }
    @SubscribeEvent public static void afterHud(RenderGuiEvent.Post event) { NativeIconRenderer.frame(); }
}
