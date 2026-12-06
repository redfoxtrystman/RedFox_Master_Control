package dev.glaziola.pkvault.bridge;
import java.io.*;
import java.nio.file.*;
import java.util.*;
import static dev.glaziola.pkvault.bridge.TransferJournal.*;
public final class TransferJournalTest {
    static int assertions;
    static void check(boolean x) { assertions++; if(!x) throw new AssertionError(assertions); }
    static Entry entry(UUID pokemon) { return new Entry(UUID.randomUUID(),UUID.randomUUID(),UUID.randomUUID(),pokemon,0,3,Direction.DEPOSIT,Phase.PREPARED,"{\"addon\":{\"opaque\":true}}"); }
    static class Backend implements DurablePc {
        int calls; Outcome result=Outcome.APPLIED, receipt=Outcome.UNKNOWN; boolean crash;
        public Outcome applyOnce(Entry e) throws IOException { calls++; if(crash) throw new IOException("lost acknowledgement"); return result; }
        public Outcome receipt(Entry e) { return receipt; }
    }
    public static void main(String[] args) throws Exception {
        Path dir=Files.createTempDirectory("pkvault-journal-test"); Backend pc=new Backend(); Entry a=entry(UUID.randomUUID()),b=entry(UUID.randomUUID()),c=entry(UUID.randomUUID());
        try {
            try(var j=new TransferJournal(dir)) {
                check(j.execute(a,pc).phase()==Phase.COMMITTED); check(pc.calls==1);
                check(j.execute(a,pc).phase()==Phase.COMMITTED); check(pc.calls==1);
                try { j.execute(new Entry(a.transaction(),a.world(),a.player(),a.pokemon(),0,4,a.direction(),Phase.PREPARED,a.nativePayload()),pc); throw new AssertionError(); } catch(IllegalArgumentException expected) { check(true); }
                pc.crash=true; check(j.execute(b,pc).phase()==Phase.QUARANTINED); check(pc.calls==2);
                try { j.execute(entry(b.pokemon()),pc); throw new AssertionError(); } catch(IllegalStateException expected) { check(true); }
                check(j.execute(b,pc).phase()==Phase.QUARANTINED); check(pc.calls==2);
                pc.crash=false; pc.result=Outcome.NOT_APPLIED; check(j.execute(c,pc).phase()==Phase.REJECTED);
                try(var other=new TransferJournal(dir)) { throw new AssertionError(); } catch(java.nio.channels.OverlappingFileLockException|IOException expected) { check(true); }
            }
            try(var j=new TransferJournal(dir)) {
                check(j.entries().size()==3); check(j.entries().stream().anyMatch(e->e.nativePayload().equals(a.nativePayload())));
                check(j.reconcile(b.transaction(),pc).phase()==Phase.QUARANTINED); pc.receipt=Outcome.APPLIED;
                check(j.reconcile(b.transaction(),pc).phase()==Phase.COMMITTED); check(pc.calls==3);
            }
            try(var j=new TransferJournal(dir)) { check(j.entries().stream().filter(e->e.phase()==Phase.COMMITTED).count()==2); }
            Files.writeString(dir.resolve(UUID.randomUUID()+".txn"),"bad");
            try(var j=new TransferJournal(dir)) { throw new AssertionError(); } catch(IOException expected) { check(true); }
        } finally { try(var paths=Files.walk(dir)) { for(Path p:paths.sorted(Comparator.reverseOrder()).toList()) Files.deleteIfExists(p); } }
        System.out.println(assertions+" transfer journal assertions passed (synthetic backend only)");
    }
}
