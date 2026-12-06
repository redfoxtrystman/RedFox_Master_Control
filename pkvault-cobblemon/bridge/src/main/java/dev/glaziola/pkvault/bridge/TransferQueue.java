package dev.glaziola.pkvault.bridge;
import java.util.*;

/** Session-local queue. HTTP threads never access game state. A repeated
 * transaction UUID polls the same request; it cannot enqueue a second mutation. */
public final class TransferQueue {
    public record Request(UUID transaction, TransferJournal.Direction direction, UUID pokemon, int box, int slot) {
        public Request {
            Objects.requireNonNull(transaction); Objects.requireNonNull(direction); Objects.requireNonNull(pokemon);
            if(box<0 || box>100000 || slot<0 || slot>=30) throw new IllegalArgumentException("Invalid slot");
        }
        public static Request parse(String body) {
            var a=body.trim().split(" ",-1);
            if(a.length!=5)throw new IllegalArgumentException("Invalid transfer");
            return new Request(UUID.fromString(a[0]),TransferJournal.Direction.valueOf(a[1]),UUID.fromString(a[2]),Integer.parseInt(a[3]),Integer.parseInt(a[4]));
        }
    }
    public record Job(UUID player, Request request) {}
    private static final class Pending {
        final Request request; boolean started; String result;
        Pending(Request request){this.request=request;}
    }
    private final LinkedHashMap<UUID,Pending> items=new LinkedHashMap<>();
    private UUID player; private boolean enabled;
    public synchronized void reset(UUID player) { this.player=player; enabled=false; items.clear(); }
    public synchronized void enable(UUID player) {if(Objects.equals(this.player,player)&&player!=null)enabled=true;}
    public synchronized String submit(UUID player,Request request) {
        if(!enabled||!Objects.equals(this.player,player))return "DISABLED";
        var old=items.get(request.transaction());
        if(old!=null) {
            if(!old.request.equals(request))throw new IllegalArgumentException("Transaction UUID reused");
            return old.result==null?"PENDING":old.result;
        }
        if(items.size()>=4096||items.values().stream().anyMatch(p->p.result==null))return "BUSY";
        items.put(request.transaction(),new Pending(request)); return "PENDING";
    }
    public synchronized Job poll() {
        if(!enabled||player==null)return null;
        for(var p:items.values())if(!p.started&&p.result==null){p.started=true;return new Job(player,p.request);}
        return null;
    }
    public synchronized void finish(Job job,String result) {
        if(!Objects.equals(player,job.player()))return;
        var p=items.get(job.request().transaction());
        if(p!=null&&p.started&&p.request.equals(job.request())&&p.result==null)p.result=Objects.requireNonNull(result);
    }
}
