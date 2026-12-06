package dev.glaziola.pkvault.minecraft;
import net.minecraft.nbt.CompoundTag;
import net.minecraft.nbt.NbtIo;
import java.io.IOException;
import java.nio.channels.FileChannel;
import java.nio.file.*;

/** Only for marked native NBT PC files. Never overwrite the live file in place. */
public final class AtomicNativePcSave {
    private AtomicNativePcSave() {}
    public static void requireDirectoryDurability(Path folder)throws IOException {
        if(!Files.isDirectory(folder))throw new IOException("PC directory unavailable");
        try(var channel=FileChannel.open(folder,StandardOpenOption.READ)){channel.force(true);}
    }
    private static void forceFile(Path p)throws IOException {
        try(var channel=FileChannel.open(p,StandardOpenOption.WRITE)){channel.force(true);}
    }
    public static void save(Path path,CompoundTag nbt)throws IOException {
        path=path.toAbsolutePath();
        Path folder=path.getParent();
        requireDirectoryDurability(folder);
        Path temp=null, backup=null;
        try {
            temp=Files.createTempFile(folder,"pkvault-pc-",".tmp");
            NbtIo.writeCompressed(nbt,temp);forceFile(temp);
            if(Files.exists(path)) {
                backup=Files.createTempFile(folder,"pkvault-pc-backup-",".tmp");
                Files.copy(path,backup,StandardCopyOption.REPLACE_EXISTING);forceFile(backup);
                Files.move(backup,path.resolveSibling(path.getFileName()+".old"),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
                requireDirectoryDurability(folder);
            }
            Files.move(temp,path,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
            requireDirectoryDurability(folder);
        } finally {
            if(temp!=null)Files.deleteIfExists(temp);
            if(backup!=null)Files.deleteIfExists(backup);
        }
    }
}
