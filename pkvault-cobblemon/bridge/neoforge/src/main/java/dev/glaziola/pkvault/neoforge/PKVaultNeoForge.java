package dev.glaziola.pkvault.neoforge;

import dev.glaziola.pkvault.minecraft.MinecraftPcBridge;
import net.neoforged.fml.common.Mod;
import net.neoforged.neoforge.common.NeoForge;
import net.neoforged.neoforge.event.RegisterCommandsEvent;
import net.neoforged.neoforge.event.server.ServerStoppingEvent;
import net.neoforged.neoforge.event.tick.ServerTickEvent;

@Mod("pkvaultbridge")
public final class PKVaultNeoForge {
    private final MinecraftPcBridge bridge = new MinecraftPcBridge();
    public PKVaultNeoForge() {
        NeoForge.EVENT_BUS.addListener(this::registerCommands);
        NeoForge.EVENT_BUS.addListener(this::serverStopping);
        NeoForge.EVENT_BUS.addListener(this::serverTick);
    }
    private void registerCommands(RegisterCommandsEvent event) { bridge.registerCommands(event.getDispatcher()); }
    private void serverStopping(ServerStoppingEvent event) { bridge.stop(event.getServer()); }
    private void serverTick(ServerTickEvent.Post event) { bridge.tick(event.getServer()); }
}
