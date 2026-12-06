package dev.glaziola.pkvault.bridge;

import java.io.*;
import java.nio.channels.FileChannel;
import java.nio.file.*;
import java.util.*;
import static dev.glaziola.pkvault.bridge.TransferJournal.*;

/** Persistent same-world custody coordinator. A PC backend MUST supply durable
 * receipts; this class never treats a transient in-memory PC mutation as a receipt.
 * All methods are intended for the authoritative server thread. The journal's
 * exclusive lock covers both journal entries and ownership pointers. */
public final class VaultCustody implements AutoCloseable {
    private record Owner(UUID pokemon, UUID world, UUID player, UUID deposit, UUID pending) {}
    private final Path folder;
    private final TransferJournal journal;
    private final Map<UUID,Owner> owners=new HashMap<>();
    private boolean failed;

    public VaultCustody(Path root) throws IOException {
        folder=root.toAbsolutePath().resolve("custody");
        Files.createDirectories(folder);
        journal=new TransferJournal(root.toAbsolutePath().resolve("journal"));
        try {
            try(var paths=Files.list(folder)) {
                for(Path p:paths.filter(x->x.getFileName().toString().endsWith(".owner")).toList()) {
                    try(var in=new DataInputStream(Files.newInputStream(p))) {
                        if(in.readInt()!=0x43555331) throw new IOException("Unknown custody record");
                        var o=new Owner(readId(in),readId(in),readId(in),nullableId(in),nullableId(in));
                        if(in.read()!=-1 || !p.getFileName().toString().equals(o.pokemon()+".owner") || owners.putIfAbsent(o.pokemon(),o)!=null)
                            throw new IOException("Invalid custody identity");
                    }
                }
            }
            var byTx=journalIndex();
            for(var o:owners.values()) {
                if(o.deposit()!=null) {
                    var e=byTx.get(o.deposit());
                    if(e==null||e.phase()!=Phase.COMMITTED||e.direction()!=Direction.DEPOSIT||!matches(o,e))
                        throw new IOException("Missing durable deposit record");
                }
                if(o.pending()!=null) {
                    var e=byTx.get(o.pending());
                    if(e!=null&&!matches(o,e)) throw new IOException("Pending custody identity mismatch");
                }
            }
            for(var e:byTx.values()) {
                var o=owners.get(e.pokemon());
                if(o==null||!matches(o,e)) throw new IOException("Journal record has no matching custody owner");
                if((e.phase()==Phase.PREPARED||e.phase()==Phase.QUARANTINED)&&!e.transaction().equals(o.pending()))
                    throw new IOException("Unreserved pending journal record");
            }
        } catch(IOException|RuntimeException e) { journal.close(); throw e; }
    }
    private static UUID readId(DataInputStream in) throws IOException { return new UUID(in.readLong(),in.readLong()); }
    private static UUID nullableId(DataInputStream in) throws IOException { return in.readBoolean()?readId(in):null; }
    private static void writeId(DataOutputStream out,UUID id) throws IOException { out.writeLong(id.getMostSignificantBits());out.writeLong(id.getLeastSignificantBits()); }
    private static void writeNullable(DataOutputStream out,UUID id) throws IOException { out.writeBoolean(id!=null); if(id!=null) writeId(out,id); }
    private static boolean matches(Owner o, Entry e) { return o.pokemon().equals(e.pokemon())&&o.world().equals(e.world())&&o.player().equals(e.player()); }
    private Map<UUID,Entry> journalIndex() { var m=new HashMap<UUID,Entry>(); for(var e:journal.entries()) m.put(e.transaction(),e); return m; }
    private void ensure() throws IOException { if(failed) throw new IOException("Custody failed; reopen and reconcile"); }
    private void persist(Owner o) throws IOException {
        ensure();
        Path temp=null;
        try {
            temp=Files.createTempFile(folder,"pending-",".tmp");
            try(var file=new FileOutputStream(temp.toFile());var out=new DataOutputStream(file)) {
                out.writeInt(0x43555331);writeId(out,o.pokemon());writeId(out,o.world());writeId(out,o.player());
                writeNullable(out,o.deposit());writeNullable(out,o.pending());out.flush();file.getFD().sync();
            }
            Files.move(temp,folder.resolve(o.pokemon()+".owner"),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
            try(var dir=FileChannel.open(folder,StandardOpenOption.READ)) {dir.force(true);}
            owners.put(o.pokemon(),o);
        } catch(IOException|RuntimeException e) {failed=true;throw e;}
        finally {if(temp!=null) Files.deleteIfExists(temp);}
    }
    /** Only the authoritative source supplies nativePayload, never an editable desktop upload. */
    public synchronized Entry deposit(UUID tx,UUID world,UUID player,UUID pokemon,int box,int slot,String nativePayload,DurablePc pc) throws IOException {
        return transfer(new Entry(tx,world,player,pokemon,box,slot,Direction.DEPOSIT,Phase.PREPARED,nativePayload),pc);
    }
    /** The caller supplies only identities and a target slot. Payload is taken from
     * the committed deposit and is never accepted from the client. */
    public synchronized Entry withdraw(UUID tx,UUID world,UUID player,UUID pokemon,int box,int slot,DurablePc pc) throws IOException {
        ensure();
        var existing=journalIndex().get(tx);
        if(existing!=null) {
            if(existing.direction()!=Direction.WITHDRAW||!existing.world().equals(world)||!existing.player().equals(player)||!existing.pokemon().equals(pokemon)||existing.box()!=box||existing.slot()!=slot)
                throw new IllegalArgumentException("Transaction ID reused");
            return existing;
        }
        var o=owners.get(pokemon);
        if(o==null||!o.world().equals(world)||!o.player().equals(player)||o.deposit()==null||o.pending()!=null)
            throw new IllegalStateException("Pokemon not available in this world's vault");
        var payload=journalIndex().get(o.deposit()).nativePayload();
        return transfer(new Entry(tx,world,player,pokemon,box,slot,Direction.WITHDRAW,Phase.PREPARED,payload),pc);
    }
    private Entry transfer(Entry request,DurablePc pc) throws IOException {
        ensure();Objects.requireNonNull(pc);
        var old=journalIndex().get(request.transaction());
        if(old!=null) {
            if(!old.phase(Phase.PREPARED).equals(request)) throw new IllegalArgumentException("Transaction ID reused");
            return old;
        }
        var o=owners.get(request.pokemon());
        if(o==null) o=new Owner(request.pokemon(),request.world(),request.player(),null,null);
        if(!matches(o,request)||o.pending()!=null||(request.direction()==Direction.DEPOSIT ? o.deposit()!=null : o.deposit()==null))
            throw new IllegalStateException("Custody not available for this operation");
        // Reserve first. If the process dies before journal.prepare, recovery
        // observes no journal record, so no backend mutation could have begun.
        var reserved=new Owner(o.pokemon(),o.world(),o.player(),o.deposit(),request.transaction());
        persist(reserved);
        try {
            var result=journal.execute(request,pc);
            finalizePointer(reserved,result);
            return result;
        } catch(IOException|RuntimeException e) {failed=true;throw e;}
    }
    private void finalizePointer(Owner o,Entry e) throws IOException {
        if(!matches(o,e)||!e.transaction().equals(o.pending())) throw new IOException("Receipt identity mismatch");
        if(e.phase()==Phase.PREPARED||e.phase()==Phase.QUARANTINED) return;
        UUID deposit=o.deposit();
        if(e.phase()==Phase.COMMITTED) deposit=e.direction()==Direction.DEPOSIT?e.transaction():null;
        persist(new Owner(o.pokemon(),o.world(),o.player(),deposit,null));
    }
    /** Reconciliation is explicit, authorized, and never replays a PC mutation. */
    public synchronized void recover(UUID world,UUID player,DurablePc pc) throws IOException {
        ensure();Objects.requireNonNull(pc);
        for(var o:List.copyOf(owners.values())) {
            if(!o.world().equals(world)||!o.player().equals(player)||o.pending()==null) continue;
            var e=journalIndex().get(o.pending());
            if(e==null) persist(new Owner(o.pokemon(),o.world(),o.player(),o.deposit(),null));
            else {
                if(e.phase()==Phase.PREPARED||e.phase()==Phase.QUARANTINED) e=journal.reconcile(e.transaction(),pc);
                finalizePointer(o,e);
            }
        }
    }
    /** Only committed, unreserved deposits are returned. */
    public synchronized List<Entry> available(UUID world,UUID player) throws IOException {
        ensure();
        var index=journalIndex();
        return owners.values().stream().filter(o->o.world().equals(world)&&o.player().equals(player)&&o.deposit()!=null&&o.pending()==null)
            .map(o->index.get(o.deposit())).sorted(Comparator.comparing(Entry::pokemon)).toList();
    }
    @Override public synchronized void close() throws IOException {failed=true;journal.close();}
}
