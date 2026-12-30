namespace RobAFK;

// UI-thread scheduling. A single close, resize or focus loss invalidates
// everything in flight, including work for the same Bag opened again.
internal sealed class InventoryWatch
{
    public int Revision {get;private set;}
    public BagLocation? Bag {get;private set;}
    public StackMatches? Matches {get;private set;}
    // The Bag has moved off its top rows at least once since it opened.
    public bool Scrolled {get;private set;}
    long nextProbe,nextItems,fastUntil,scrollUntil;
    long missedSince=-1;
    int keys;

    public void Reset()
    {
        Revision++;
        Bag=null;
        Matches=null;
        nextProbe=nextItems=fastUntil=scrollUntil=0;
        missedSince=-1;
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
        nextItems=0;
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
        nextProbe=now+(Bag!=null||now<fastUntil||(keys&4)!=0?14:40);
    }
    public void Opened(BagLocation location,long now)
    {
        if(Bag==null)
        {
            Scrolled=false;
            Matches=new();
            nextProbe=nextItems=0;
            fastUntil=Math.Max(fastUntil,now+250);
        }
        Bag=location;
        missedSince=-1;
    }

    // One unreadable frame is not a closed Bag. Look at the items at once,
    // since they can confirm it. True when nothing did for long enough.
    public bool Missed(long now,bool reading=false)
    {
        if(Bag==null)return false;
        if(missedSince<0)
        {
            missedSince=now;
            nextItems=0;
        }
        return now-missedSince>=(reading?250:90);
    }
    public void Confirmed()=>missedSince=-1;
    public void Scroll(long now)
    {
        if(Bag==null)return;
        Scrolled=true;
        // Drop work from before a burst. Coalesce successive wheel messages
        // so sustained scrolling can't starve the one active reader.
        if(now>=scrollUntil)Revision++;
        scrollUntil=now+210;
        nextItems=nextProbe=0;
    }
    public void Closed(long now)
    {
        Revision++;
        Bag=null;
        Matches=null;
        nextItems=scrollUntil=0;
        missedSince=-1;
        fastUntil=now+220;
        nextProbe=now+14;
    }
    public bool StartItems(long now)
    {
        if(Bag==null||now<nextItems)return false;
        nextItems=now+(now<scrollUntil||now<fastUntil?14:40);
        return true;
    }
}
