package dev.glaziola.pkvault.bridge;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.HexFormat;
import static dev.glaziola.pkvault.bridge.TransferJournal.Entry;

/** Binds a saved native receipt to every immutable field of a prepared operation. */
public final class PcReceipt {
    private PcReceipt() {}
    public static String digest(Entry e) {
        try {
            var md=MessageDigest.getInstance("SHA-256");
            var header=e.transaction()+"\n"+e.world()+"\n"+e.player()+"\n"+e.pokemon()+"\n"+e.box()+"\n"+e.slot()+"\n"+e.direction().name()+"\n";
            md.update(header.getBytes(StandardCharsets.UTF_8));
            return HexFormat.of().formatHex(md.digest(e.nativePayload().getBytes(StandardCharsets.UTF_8)));
        } catch(java.security.NoSuchAlgorithmException ex) {throw new AssertionError(ex);}
    }
}
