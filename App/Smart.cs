namespace RobAFK;

// Smart mode deliberately separates recorded approach movement from interaction.
// Only a visual gate may press E, transfer items, or advance a checkpoint.
internal interface ICycle
{
    bool Done {get;}
    string Problem {get;}
    string Detail {get;}
    int Passed {get;}
    int Failed {get;}
    int Transferred {get;}
    void Start(long now);
    int Tick(long now);
}

internal sealed class SmartRun : ICycle
{
    enum Stage { Start, Walk, Search, Prompt, Correct, Begin, Harvest, Transfer, Close, Verify, Done }
    record Leg(string Label,Timeline Approach,bool Deposit,bool Return,int Hold);
    readonly List<Leg> legs=[];
    readonly IRecognition vision;
    readonly SmartOptions options;
    readonly Action<Stroke> emit;
    readonly bool sectionOnly;
    readonly StorageSearch? search;
    readonly bool allowEmpty;
    internal TransferLog? PersistentTransfers{get;init;}
    TransferLog? Tracking;
    int trackedSlot;
    ulong selectedMask;
    long trackingSince;
    bool banner;
    bool neutral;
    Stage state;
    long entered,readAt,unstable,releaseAt;
    int index,eventIndex,tries,hits,progressFrames;
    long firstProgress;
    Stroke? reset;
    bool resetting;
    string? correction;
    Leg Current=>legs[index];
    public int Passed {get;private set;}
    public int Failed {get;private set;}
    public string Problem {get;private set;}="";
    public bool Done=>state==Stage.Done;
    public string Detail=>state switch{
        Stage.Start=>"Checking start",Stage.Verify=>"Checking return",Stage.Done=>"Route complete",
        Stage.Search=>search!.Detail,
        Stage.Correct=>Current.Label+" · adjusting",Stage.Prompt=>Current.Label+" · looking",
        Stage.Begin=>Current.Label+" · confirming",Stage.Harvest=>Current.Label+" · harvesting",
        Stage.Transfer when banner=>"Waiting for server banner",
        Stage.Transfer=>Tracking?.Resuming==true?"Checking saved transfer":phase==3?"Verifying transfer":"Depositing items",
        Stage.Close=>"Checking inventory closed",
        _=>Current.Label
    };
    public SmartRun(Route route,IRecognition vision,Action<Stroke> emit,int section=-1,bool allowEmpty=false)
    {
        options=route.Smart??new();this.vision=vision;this.emit=emit;
        sectionOnly=section>=0;
        this.allowEmpty=allowEmpty;
        void Need(string key){
            if(!vision.Has(key))throw new InvalidOperationException($"Calibrate {key} in Smart farming first.");
        }
        Need("hud");
        if(!sectionOnly || section==route.Parts.Length-1)Need("start");
        for(int i=0;i<route.Parts.Length;i++)
        {
            if(sectionOnly&&section!=i)continue;
            var steps=route.Parts[i];
            bool deposit=i==route.Tables&&route.Deposit,ret=i==route.Parts.Length-1;
            var label=route.Label(i);
            var all=Timeline.Build(route with{Parts=[steps]});
            if(ret)
            {
                if(all.Events.Any(e=>!WalkKey(e.Key)))throw new InvalidDataException("Return should contain only movement. Put the container actions in Deposit.");
                legs.Add(new(label,Smooth(all),false,true,0));continue;
            }
            Need(deposit?"container":"harvest");
            Need(deposit?"inventory":"progress");
            var inter=all.Events.FirstOrDefault(e=>e.Key=="E"&&e.Down)
                ??throw new InvalidDataException($"Add an E interaction to {label} or use Auto-split.");
            var approach=all.Events.Where(e=>e.At<inter.At && e.Down&&WalkKey(e.Key)).ToList();
            if(all.Events.Any(e=>e.At<inter.At&&!WalkKey(e.Key)))
                throw new InvalidDataException($"Remove non-movement actions before E in {label}.");
            var move=all.Events.Where(e=>e.At<inter.At).ToList();
            foreach(var key in approach.Where(e=>e.Key!="Move").Select(e=>e.Key).Distinct())
                if(move.Last(e=>e.Key==key).Down)move.Add(new(inter.At,key,false));
            int hold=all.Events.First(e=>e.Key=="E"&&!e.Down).At-inter.At;
            if(deposit)
            {
                Need("bag");Need("grid");
                if(vision is LiveVision live)search=new StorageSearch(live,emit,options.Retries);
                hold=Math.Clamp(hold,120,250);
                if(all.Events.Any(e=>e.At>inter.At+200 && e.Down && WalkKey(e.Key) && e.Key!="Move" && e.Key!="Ctrl"))
                    throw new InvalidDataException("Move the walk back into Return before starting.");
            }
            else if(all.Events.Any(e=>e.At>inter.At+100 && e.Down && e.Key is not ("E" or "Move")))
                throw new InvalidDataException($"Move actions after the harvest into the next section of {label}. Smart mode expects one harvest per table.");
            legs.Add(new(label,Smooth(new(move,[],inter.At)),deposit,false,Math.Clamp(hold,110,6000)));
        }
        if(legs.Count==0)throw new InvalidDataException("Choose a valid route section.");
    }
    static bool WalkKey(string k)=>k is "Move" or "W" or "A" or "S" or "D" or "Shift" or "Ctrl" or "Space" or "Left" or "Right" or "Up" or "Down";
    // Older routes grouped mouse deltas into ~16 ms packets. Distribute those
    // packets over the original sample interval, preserving integer totals.
    internal static Timeline Smooth(Timeline raw)
    {
        var events=raw.Events.Where(e=>e.Key!="Move").ToList();
        var samples=raw.Events.Where(e=>e.Key=="Move").ToList();
        for(int i=0;i<samples.Count;i++)
        {
            var e=samples[i];
            int gap=i+1<samples.Count?samples[i+1].At-e.At:raw.Duration-e.At;
            bool isolated=gap>80&&(i==0||e.At-samples[i-1].At>80);
            if(isolated&&Math.Abs((long)e.X)+Math.Abs((long)e.Y)<=1)continue;
            int pieces=Math.Clamp(gap/3,1,5);
            int x=0,y=0;
            for(int j=1;j<=pieces;j++)
            {
                int cx=(int)Math.Round(e.X*(double)j/pieces),cy=(int)Math.Round(e.Y*(double)j/pieces);
                if(cx!=x||cy!=y)events.Add(new(e.At+(j-1)*3,"Move",true,cx-x,cy-y));
                x=cx;y=cy;
            }
        }
        return raw with{Events=events.OrderBy(e=>e.At).ToList()};
    }
    public void Start(long now)
    {
        index=0;releaseAt=0;Problem="";reset=null;resetting=false;tries=0;sentStack=false;
        Enter(sectionOnly?Stage.Walk:Stage.Start,now);
    }
    void Enter(Stage value,long now,int wait=0)
    {
        state=value;entered=now;readAt=now+wait;hits=0;unstable=0;eventIndex=0;
    }
    bool Stable(bool yes,int count=2){hits=yes?hits+1:0;return hits>=count;}
    void Fail(string why)
    {
        Problem=Current.Label+" · "+why;Failed++;
        if(options.Screenshot)
            try{Problem+=" Saved "+vision.Failure();}catch{Problem+=" No screenshot available.";}
    }
    void Next(long now)
    {
        reset=null;
        if(++index==legs.Count)
        {
            index--;
            Enter(sectionOnly&&!Current.Return?Stage.Done:Stage.Verify,now,350);
        }
        else{tries=0;Enter(Stage.Walk,now,0);}
    }
    void Correct(Stroke e,long now)
    {
        emit(e);correction=e.Key;
        releaseAt=now+(e.Key=="Move"?0:options.Nudge);
        Enter(Stage.Correct,now);
    }
    void Retry(long now)
    {
        // Return from a missed probe before trying another direction. Keep a
        // successful correction rather than reintroducing the initial error.
        if(reset!=null)
        {
            var stroke=reset;
            reset=null;resetting=true;
            Correct(stroke,now);
            return;
        }
        if(tries>=options.Retries){Fail("Expected prompt missing. Check position before restarting.");return;}
        int attempt=tries++;
        resetting=false;
        string[] directions=["W","A","D","S","A","D"];
        string[] opposite=["S","D","A","W","D","A"];
        if((attempt>=4 || attempt==2 && options.Retries==3) && options.Turn>0)
        {
            int dx=attempt<=4?-options.Turn:options.Turn;
            reset=new(0,"Move",true,-dx);
            Correct(new(0,"Move",true,dx),now);
        }
        else if(options.Nudge>0)
        {
            reset=new(0,opposite[attempt],true);
            Correct(new(0,directions[attempt],true),now);
        }
        else Enter(Stage.Prompt,now,150);
    }
    bool Play(Timeline line,long now)
    {
        while(eventIndex<line.Events.Count && line.Events[eventIndex].At<=now-entered)
            emit(line.Events[eventIndex++]);
        return now-entered>=line.Duration;
    }
    void Search(long now)
    {
        // Release movement already pressed and skip the unplayed approach.
        foreach(var group in Current.Approach.Events.Take(eventIndex).Where(e=>e.Key!="Move").GroupBy(e=>e.Key))
        {
            int down=group.Sum(e=>e.Down?1:-1);
            for(int j=0;j<down;j++)emit(new(0,group.Key,false));
        }
        search!.Start(now);
        Enter(Stage.Search,now);
    }
    void Open(long now)
    {
        emit(new(0,"E",true));releaseAt=now+Current.Hold;Enter(Stage.Begin,now,90);
    }
    Point target;
    int phase,count,checks,unchanged,inventoryMisses,verifiedCount=-1;
    public int Transferred {get;private set;}
    internal void BeginTransfer(long now)
    {
        if(!Current.Deposit)throw new InvalidOperationException("Storage section required.");
        Tracking=PersistentTransfers??(vision is LiveVision { TracksSlots:true }?new TransferLog(null,_=>{}):null);
        phase=count=checks=unchanged=inventoryMisses=0;verifiedCount=-1;sentStack=false;
        banner=neutral=false;trackingSince=now;
        Enter(Stage.Transfer,now,300);
    }
    void ClearHover(LiveVision live)
    {
        var grid=live.Template("grid");
        emit(new(0,"Cursor",true,grid.X+grid.W/2,Math.Max(1,grid.Y-18)));
    }
    bool WaitForBanner(OpenCvSharp.Mat frame,long now)
    {
        if(!LiveVision.InventoryBanner(frame))
        {
            if(banner)trackingSince=now;
            banner=false;
            return false;
        }
        if(phase==4)
        {
            // Ctrl was pressed, but no click has been sent yet.
            emit(new(0,"Ctrl",false));phase=1;
        }
        banner=true;verifiedCount=-1;checks=0;
        Tracking?.ResetView();
        readAt=now+240;
        return true;
    }
    int Deposit(long now)
    {
        if(now<readAt)return 10;
        if(now-entered>90000){Fail("Timed out depositing.");return 20;}
        if(phase==4)
        {
            // Let the game observe Ctrl on a separate frame before mouse-down.
            if(vision is LiveVision gameView)
            {
                using var screen=gameView.Frame();
                if(!gameView.Check(screen,"inventory").Found){Fail("The container closed before the click.");return 10;}
                if(WaitForBanner(screen,now))return 10;
            }
            emit(new(0,"VerifyCursor",true,target.X,target.Y));
            emit(new(0,"Left click",true));phase=2;readAt=now+95;return 10;
        }
        if(phase==2)
        {
            emit(new(0,"Left click",false));
            if(vision is LiveVision){phase=5;readAt=now+115;return 10;}
            phase=5;
        }
        if(phase==5)
        {
            emit(new(0,"Ctrl",false));
            // Leave the highlighted slot so hover effects cannot be
            // mistaken for a successfully moved stack.
            if(vision is LiveVision live && live.Read("inventory")["inventory"].Found)
            {
                ClearHover(live);
            }
            phase=3;readAt=now+450;
            return 10;
        }
        if(Tracking==null&&!vision.Read("inventory")["inventory"].Found)
        {
            if(++inventoryMisses>=3)Fail("Lost the container inventory.");
            readAt=now+150;return 20;
        }
        BagLayout? layout=null;
        if(Tracking!=null)
        {
            var observer=(LiveVision)vision;
            if(!neutral)
            {
                using var frame=observer.Frame();
                if(!observer.StorageOpen(frame)){Fail("Cannot confirm both storage and Bag titles.");return 20;}
                ClearHover(observer);neutral=true;readAt=now+180;return 10;
            }
            try
            {
                using var screen=observer.Frame();
                if(WaitForBanner(screen,now))return 10;
                layout=observer.Layout(screen);
            }
            catch(InvalidOperationException) when(++inventoryMisses<3)
            {
                verifiedCount=-1;readAt=now+160;return 10;
            }
        }
        inventoryMisses=0;
        if(phase==1)
        {
            bool same=layout!=null?layout.Mask==selectedMask&&Near(layout.Centers[trackedSlot]):SameLegacySlot();
            bool Near(Point p)=>Math.Abs(p.X-target.X)<5&&Math.Abs(p.Y-target.Y)<5;
            bool SameLegacySlot(){var icons=vision.Bags();return icons.Count==count&&icons.Any(Near);}
            if(!same)
            {
                if(++unchanged>=4)Fail("Bag contents changed. Check the selected stack.");
                readAt=now+145;return 20;
            }
            Tracking?.Prepare(selectedMask,trackedSlot);
            emit(new(0,"VerifyCursor",true,target.X,target.Y));
            emit(new(0,"Ctrl",true));
            if(vision is LiveVision){unchanged=0;phase=4;readAt=now+125;return 10;}
            emit(new(0,"Left click",true));
            unchanged=0;phase=2;readAt=now+65;return 10;
        }
        var slots=layout==null?vision.Bags():layout.Centers.Where(p=>!p.IsEmpty).ToList();
        if(phase==0&&Tracking!=null)
        {
            var saved=Tracking.Receipt;
            if(!Tracking.Ready(layout!,now))
            {
                if(now-trackingSince>4200)Fail("Bag slots differ from the saved transfer. Check storage, then use Room options.");
                readAt=now+150;return 10;
            }
            if(saved is {Target:>0}&&saved.Before!=layout!.Mask)Transferred++;
            if(Tracking.Receipt?.Empty==true)sentStack=true;
        }
        if(phase==3)
        {
            // One Ctrl-click moves one stack. A disappearing grid or a
            // transient tooltip can hide several icons at once.
            ulong moved=1UL<<trackedSlot;
            if(slots.Count!=count-1||layout!=null&&
                (layout.Mask!=(selectedMask&~moved)||!layout.Cleared(moved)))
            {
                verifiedCount=-1;
                if(++unchanged>=8)Fail(slots.Count>=count
                    ?"The stack did not move. Check storage capacity and the Ctrl-click binding."
                    :"Cannot confirm the selected slot is empty. Check the container.");
                readAt=now+300;return 10;
            }
            if(verifiedCount!=slots.Count){verifiedCount=slots.Count;readAt=now+180;return 10;}
            if(Tracking!=null)
            {
                Tracking.Confirm(layout!.Mask);
                trackingSince=now;
            }
            Transferred+=count-slots.Count;
            verifiedCount=-1;
            phase=0;
            if(Tracking!=null){readAt=now+130;return 10;}
        }
        count=slots.Count;
        if(count==0)
        {
            if(++checks<3){readAt=now+200;return 10;}
            if(!sentStack&&!allowEmpty){Fail("No recognized harvest bags. Check bag calibration.");return 20;}
            emit(new(0,"Tab",true));releaseAt=now+120;Enter(Stage.Close,now,300);
            return 10;
        }
        checks=unchanged=0;
        if(layout!=null)
        {
            // Taking the last occupied slot also tolerates grids which pack
            // remaining icons forward after a removal.
            selectedMask=layout.Mask;
            trackedSlot=System.Numerics.BitOperations.Log2(selectedMask);
            target=layout.Centers[trackedSlot];
        }
        else target=slots.OrderBy(x=>x.Y).ThenBy(x=>x.X).First();
        emit(new(0,"Cursor",true,target.X,target.Y));
        sentStack=true;phase=1;readAt=now+110;
        return 10;
    }
    bool sentStack;
    public int Tick(long now)
    {
        try{return Advance(now);}
        catch(Exception ex){Fail(ex.Message);return 50;}
    }
    int Advance(long now)
    {
        if(Problem.Length>0 || Done)return 20;
        if(releaseAt!=0 && state is Stage.Begin or Stage.Harvest && now>=releaseAt)
        {
            emit(new(0,"E",false));releaseAt=0;
        }
        if(state==Stage.Correct)
        {
            if(now>=releaseAt){
                if(correction!="Move")emit(new(0,correction!,false));
                releaseAt=0;
                if(resetting)Retry(now);else Enter(Stage.Prompt,now,160);
            }
            return 5;
        }
        if(state==Stage.Close && releaseAt!=0 && now>=releaseAt){emit(new(0,"Tab",false));releaseAt=0;}
        var leg=Current;
        if(state==Stage.Transfer)return Deposit(now);
        if(state==Stage.Search)
        {
            int delay=search!.Tick(now);
            if(search.Error!=null)Fail(search.Error);
            else if(search.Found)Open(now);
            return delay;
        }
        if(state==Stage.Walk)
        {
            if(now>=readAt)
            {
                var view=leg.Deposit?vision.Read("hud","inventory","container"):vision.Read("hud","inventory");
                if(!view["hud"].Found||view.GetValueOrDefault("inventory")?.Found==true)
                {Fail("Game view changed.");return 20;}
                if(leg.Deposit&&search!=null&&view["container"].Found){Search(now);return 5;}
                readAt=now+(leg.Deposit?75:250);
            }
            if(Play(leg.Approach,now))
            {
                if(leg.Return)Next(now);
                else if(leg.Deposit&&search!=null)Search(now);
                else Enter(Stage.Prompt,now,180);
            }
            return 2;
        }
        if(now<readAt)return 10;
        readAt=now+100;
        var prompt=leg.Deposit?"container":"harvest";
        var effect=leg.Deposit?"inventory":"progress";
        var check=state is Stage.Start or Stage.Verify?"start":state==Stage.Close?"inventory":effect;
        var results=vision.Read("hud",check,prompt,"inventory");
        bool hud=results["hud"].Found,seen=results[check].Found;
        if(results.GetValueOrDefault("inventory")?.Found==true && state!=Stage.Close && !(leg.Deposit&&state==Stage.Begin))
        {Fail("Unexpected inventory screen.");return 20;}
        if(state is Stage.Start or Stage.Verify)
        {
            if(Stable(hud&&seen))
                Enter(state==Stage.Start?Stage.Walk:Stage.Done,now);
            else if(now-entered>=1800)Fail(state==Stage.Start?"Starting landmark not found.":"Return did not match the starting landmark.");
            return 10;
        }
        if(state==Stage.Close)
        {
            if(Stable(hud&&!seen))Next(now);
            else if(now-entered>2300)Fail("Could not confirm the inventory closed.");
            return 10;
        }
        bool found=results[prompt].Found;
        if(!hud&&!seen)
        {
            if(unstable==0)unstable=now;
            if(now-unstable>750)Fail("Unrecognized screen.");
            return 15;
        }
        unstable=0;
        if(state==Stage.Prompt)
        {
            if(seen){Fail("Unexpected interaction already active.");return 20;}
            if(!leg.Deposit&&results[prompt].SelectionBlocked)
            {
                hits=0;
                if(now-entered>1500)Fail("Check the Grow Table heading and highlight Harvest.");
                return 10;
            }
            if(Stable(hud&&found))
            {
                Open(now);
            }
            else if(now-entered>=650)
            {
                if(!leg.Deposit&&results[prompt].Dim)Fail("Harvest is greyed out. Wait for the table to grow.");
                else Retry(now);
            }
        }
        else if(state==Stage.Begin)
        {
            if(Stable(seen))
            {
                if(leg.Deposit)
                {
                    if(releaseAt!=0){emit(new(0,"E",false));releaseAt=0;}
                    BeginTransfer(now);
                }
                else{progressFrames=2;firstProgress=now;Enter(Stage.Harvest,now);}
            }
            else if(now-entered>(leg.Deposit?3000:1800))
            {
                if(releaseAt!=0){emit(new(0,"E",false));releaseAt=0;}
                if(tries>=Math.Min(leg.Deposit?2:6,options.Retries))Fail("No confirmed response to E.");
                else if(leg.Deposit&&search!=null){tries++;Search(now);}
                else{tries++;Enter(Stage.Prompt,now,250);}
            }
        }
        else if(state==Stage.Harvest)
        {
            if(seen)progressFrames++;
            if(Stable(!seen&&hud,3))
            {
                if(releaseAt!=0){emit(new(0,"E",false));releaseAt=0;}
                if(progressFrames<8||now-firstProgress<4400||found)Fail("Harvest ended early or prompt still visible.");
                else{Passed++;Next(now);}
            }
            else if(now-entered>8500)Fail("Harvest bar did not clear.");
        }
        return 10;
    }
}
