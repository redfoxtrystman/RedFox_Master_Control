package dev.glaziola.pkvault.bridge;
import java.io.*;
import java.nio.file.*;
import java.util.*;
import static dev.glaziola.pkvault.bridge.TransferJournal.*;
public final class VaultCustodyTest {
    static int n;
    static void check(boolean x) {if(!x)throw new AssertionError(n);n++;}
    interface Checked {void run() throws Exception;}
    static void reject(Checked r) throws Exception {try{r.run();throw new AssertionError("allowed invalid custody operation");}catch(IllegalArgumentException|IllegalStateException expected){n++;}}
    static class Backend implements DurablePc {
        Outcome next=Outcome.APPLIED, receipt=Outcome.UNKNOWN;
        int calls; String payload;
        public Outcome applyOnce(Entry e){calls++;payload=e.nativePayload();return next;}
        public Outcome receipt(Entry e){return receipt;}
    }
    public static void main(String[] args)throws Exception {
        Path dir=Files.createTempDirectory("pkvault-custody");
        UUID w=UUID.randomUUID(),p=UUID.randomUUID(),other=UUID.randomUUID(),mon=UUID.randomUUID(),d=UUID.randomUUID(),x=UUID.randomUUID();
        Backend pc=new Backend();String nativeData="{\"addon\":{\"variant\":\"custom\"}}";
        try {
            try(var v=new VaultCustody(dir)) {
                reject(()->v.withdraw(x,w,p,mon,0,0,pc));
                check(v.deposit(d,w,p,mon,0,0,nativeData,pc).phase()==Phase.COMMITTED);
                check(v.available(w,p).size()==1);check(v.available(other,p).isEmpty());
                check(v.deposit(d,w,p,mon,0,0,nativeData,pc).phase()==Phase.COMMITTED);check(pc.calls==1);
                reject(()->v.deposit(UUID.randomUUID(),w,p,mon,0,0,nativeData,pc));
                reject(()->v.withdraw(x,other,p,mon,0,0,pc));
                reject(()->v.withdraw(x,w,other,mon,0,0,pc));
                pc.next=Outcome.UNKNOWN;
                check(v.withdraw(x,w,p,mon,1,2,pc).phase()==Phase.QUARANTINED);
                check(pc.payload.equals(nativeData));check(v.available(w,p).isEmpty());
                reject(()->v.withdraw(UUID.randomUUID(),w,p,mon,1,2,pc));
                check(v.withdraw(x,w,p,mon,1,2,pc).phase()==Phase.QUARANTINED);check(pc.calls==2);
            }
            try(var v=new VaultCustody(dir)) {
                check(v.available(w,p).isEmpty());
                v.recover(other,p,pc);check(v.available(w,p).isEmpty());
                pc.receipt=Outcome.NOT_APPLIED;
                v.recover(w,p,pc);check(v.available(w,p).size()==1);
                pc.next=Outcome.APPLIED;
                check(v.withdraw(UUID.randomUUID(),w,p,mon,2,0,pc).phase()==Phase.COMMITTED);
                check(v.available(w,p).isEmpty());
                reject(()->v.withdraw(UUID.randomUUID(),w,p,mon,2,0,pc));
            }
            try(var v=new VaultCustody(dir)) {
                check(v.available(w,p).isEmpty());
                pc.next=Outcome.UNKNOWN;
                check(v.deposit(UUID.randomUUID(),w,p,mon,2,0,nativeData,pc).phase()==Phase.QUARANTINED);
                check(v.available(w,p).isEmpty());
            }
            try(var v=new VaultCustody(dir)) {
                pc.receipt=Outcome.APPLIED;
                v.recover(w,p,pc);check(v.available(w,p).size()==1);check(v.available(w,p).getFirst().nativePayload().equals(nativeData));
            }
        } finally {try(var paths=Files.walk(dir)){for(var f:paths.sorted(Comparator.reverseOrder()).toList())Files.deleteIfExists(f);}}
        System.out.println(n+" vault custody assertions passed (synthetic durable backend)");
    }
}
