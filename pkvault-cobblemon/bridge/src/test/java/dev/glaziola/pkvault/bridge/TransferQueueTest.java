package dev.glaziola.pkvault.bridge;
import java.util.UUID;
import static dev.glaziola.pkvault.bridge.TransferJournal.Direction;
public final class TransferQueueTest {
    static int n;
    static void check(boolean b){if(!b)throw new AssertionError(n);n++;}
    public static void main(String[] args) {
        var q=new TransferQueue();var p=UUID.randomUUID();var other=UUID.randomUUID();var mon=UUID.randomUUID();var tx=UUID.randomUUID();
        var r=new TransferQueue.Request(tx,Direction.DEPOSIT,mon,0,1);
        check(q.submit(p,r).equals("DISABLED"));q.reset(p);q.enable(p);
        check(q.submit(other,r).equals("DISABLED"));check(q.submit(p,r).equals("PENDING"));check(q.submit(p,r).equals("PENDING"));
        var j=q.poll();check(j.request().equals(r));check(q.poll()==null);
        check(q.submit(p,new TransferQueue.Request(UUID.randomUUID(),Direction.DEPOSIT,mon,0,2)).equals("BUSY"));
        try{q.submit(p,new TransferQueue.Request(tx,Direction.WITHDRAW,mon,0,1));throw new AssertionError();}catch(IllegalArgumentException e){n++;}
        q.finish(j,"COMMITTED");check(q.submit(p,r).equals("COMMITTED"));check(q.poll()==null);
        q.reset(other);q.enable(other);check(q.submit(p,r).equals("DISABLED"));
        check(TransferQueue.Request.parse(tx+" DEPOSIT "+mon+" 0 1").equals(r));
        System.out.println(n+" transfer queue assertions passed");
    }
}
