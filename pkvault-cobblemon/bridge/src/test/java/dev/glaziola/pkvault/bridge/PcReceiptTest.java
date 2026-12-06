package dev.glaziola.pkvault.bridge;
import java.util.UUID;
import static dev.glaziola.pkvault.bridge.TransferJournal.*;
public final class PcReceiptTest {
    public static void main(String[] args) {
        var e=new Entry(UUID.randomUUID(),UUID.randomUUID(),UUID.randomUUID(),UUID.randomUUID(),0,1,Direction.DEPOSIT,Phase.PREPARED,"{\"native\":true}");
        String digest=PcReceipt.digest(e);
        if(!digest.matches("[0-9a-f]{64}")||!digest.equals(PcReceipt.digest(e.phase(Phase.COMMITTED))))throw new AssertionError();
        if(digest.equals(PcReceipt.digest(new Entry(e.transaction(),e.world(),e.player(),e.pokemon(),0,2,e.direction(),e.phase(),e.nativePayload()))))throw new AssertionError();
        if(digest.equals(PcReceipt.digest(new Entry(e.transaction(),e.world(),e.player(),e.pokemon(),0,1,Direction.WITHDRAW,e.phase(),e.nativePayload()))))throw new AssertionError();
        if(digest.equals(PcReceipt.digest(new Entry(e.transaction(),e.world(),e.player(),e.pokemon(),0,1,e.direction(),e.phase(),"{\"native\":false}"))))throw new AssertionError();
        System.out.println("5 native receipt digest assertions passed");
    }
}
