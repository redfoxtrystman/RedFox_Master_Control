package dev.glaziola.pkvault.minecraft;
import java.util.UUID;
public interface NativePcReceiptCarrier {
    String RECEIPT_TAG="pkvault_bridge_receipts_v1";
    void pkvault$record(UUID transaction,String digest);
    String pkvault$receipt(UUID transaction);
}
