namespace RobAFK;

// UI-thread scheduling. A single close, resize or focus loss invalidates
// everything in flight, including work for the same Bag opened again.
internal sealed class InventoryWatch
{
    public int Revision {get;private set;}
    public BagLocation? Bag {get;private set;}
    long nextProbe,nextItems,fastUntil;
    int keys;

    public void Reset()
    {
        Revision++;
        Bag=null;
        nextProbe=nextItems=fastUntil=0;
        keys=0;
    }

    // Tab/Esc can dismiss an open inventory. E can open a container.
    // Input is only a hint: all positive detections still require the title.
    public bool KeyChange(long now,int down)
    {
        int pressed=down&~keys;
        keys=down;
        if(pressed==0)return false;
        fastUntil=now+450;
        nextProbe=0;
        if((pressed&3)==0)return false;
        if(Bag==null)
        {
            // A pending heading search may have captured the previous menu.
            Revision++;
            return false;
        }
        Closed(now);
        // Ignore the outgoing animation. A second key press can wake us sooner.
        nextProbe=now+65;
        return true;
    }

    public bool ProbeDue(long now)=>now>=nextProbe;
    public void StartedProbe(long now)
    {
        nextProbe=now+(Bag!=null||now<fastUntil?14:80);
    }
    public void Opened(BagLocation location)
    {
        if(Bag==null)nextProbe=0;
        Bag=location;
    }
    public void Closed(long now)
    {
        Revision++;
        Bag=null;
        nextItems=0;
        fastUntil=now+220;
        nextProbe=now+14;
    }
    public bool StartItems(long now)
    {
        if(Bag==null||now<nextItems)return false;
        nextItems=now+80;
        return true;
    }
}
