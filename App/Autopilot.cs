using OpenCvSharp;

namespace RobAFK;

internal record PilotProgress(int Tables,int Collected,int Growing,int Active,bool Carrying,bool Depositing,bool Returning,int PendingTable,bool Locating,int Fill,bool CanSetStart);

// The learned inputs provide an approach to each target. A matching local
// landmark and a usable prompt must agree before an interaction is allowed.
internal sealed class Autopilot:ICycle
{
    enum State { Locate,Walk,Align,Probe,Harvest,Interact,ReturnAnchor,LeaveStorage,OpenBag,InspectBag,CloseBag,WaitClose,Detour,DetourCheck,CornerTurn,CornerCheck,CornerStep,Look,Done }
    // Losing the way may turn the camera to find it again. Two tries without
    // a harvest or a deposit in between, and six in one pass, then pause.
    const int maxLooks=2,maxPassLooks=6;
    LookAround? look;
    int looks,passLooks;
    bool placed,lostAtStart,lostStorage,lostSetStart;
    string lostWhy="";
    readonly HashSet<RouteLocator.Spot> misleading=[];
    readonly ReturnObstacle? obstacle;
    readonly CornerApproach? corner;
    int turnLeft,cornerVotes;
    bool cornerTried;
    int obstacleVotes,detourStep;
    bool detoured;
    StorageSearch? returnAnchor;
    readonly RoomMap map;
    readonly Dictionary<int,Landmark> extraViews;
    Alignment TableView(Mat thumb,int table,bool selected)
    {
        var primary=map.Legs[table].End.Locate(thumb,selectedTable:selected);
        if(!selected||!extraViews.TryGetValue(table,out var mark))return primary;
        var alternative=mark.Locate(thumb,14);
        return alternative.Aligned&&alternative.Votes>=5&&alternative.Score>=.65&&alternative.Score>primary.Score
            ?alternative:primary;
    }
    readonly PilotSettings options;
    readonly Rooms rooms;
    readonly LiveVision eyes;
    readonly Action<Stroke> send;
    readonly Timeline[] paths;
    readonly RouteLocator locator;
    Landmark? localStart,learningStart;
    bool canSetStart,requestedStart,learning;
    readonly bool fromCorner;
    bool checkingCorner,allowAutoSave;
    Waypoint? entry;
    bool missedStorage;
    bool followedPath;
    int rejoined;
    readonly HashSet<string> held=[];
    readonly Route route;
    readonly bool deposit;
    State state;
    SmartRun? interaction;
    RoomHarvest? sample;
    int candidate=-2,freeSlots=-1,lagVotes;
    long resyncAt;
    bool wrap;
    int growing,repositions,lastPrompt,ambiguous,otherTable=-1,otherVotes;
    bool started;
    TransferReceipt? receipt;
    int pendingTable;
    bool checkBeforeHarvest;
    int previousSpace=-1;
    int index,mask,retries,cameraTries,walkIndex,confirmed,anchorMisses,staticFrames,replays,detours;
    bool carrying,rush,returningFromProbe,requireDeposit;
    long since,readAt,walkStart,lastFrameAt;
    string? probe;
    int probeLength;
    readonly WalkObserver observer=new();
    static readonly string[] directions=["W","A","S","D"];
    bool firstView;
    long seenAt;
    byte[]? lastScene;
    int all=> (1<<route.Tables)-1;
    bool AtStorage=>route.Deposit&&index==route.Tables;
    bool AtEnd=>index==paths.Length-1;
    bool Skip=>!AtEnd&&(AtStorage?(!deposit||!carrying):rush||(mask&(1<<index))!=0);
    public bool Done=>state==State.Done;
    public int Passed{get;private set;}
    public int Failed{get;private set;}
    public int Transferred{get;private set;}
    public int Remaining=>route.Tables-System.Numerics.BitOperations.PopCount((uint)mask);
    public bool Partial{get;private set;}
    public PilotProgress? Progress=>!started?null:new(route.Tables,mask,growing,
        state!=State.Locate&&!Done&&index<route.Tables?index+1:0,carrying,
        AtStorage&&!Skip,AtEnd&&!Done,pendingTable,state==State.Locate,sample?.Percent??0,canSetStart);
    public string ResumeHint=>canSetStart?"Face the starting wall and confirm your corner.":checkingCorner?
        "Return to your corner, close menus and resume.":deposit&&carrying&&(AtStorage||receipt!=null)?
        "Leave the nightstand inventory open or face Open, then resume. RobAFK will recheck the bag.":
        locator.Available?"Hold still on the mapped walk, or face Harvest at a table. Then resume.":
        "Face a mapped table or the starting corner, then resume.";
    public string Problem{get;private set;}="";
    public string Detail=>state switch{
        State.Locate when learning=>"Saving corner · Hold still",
        State.Locate when checkingCorner=>"Checking corner · Hold still",
        State.Locate when locator.Confirming=>"Checking position · Hold still",
        State.Locate when locator.Ambiguous=>"Finding you · Hold still",
        State.Detour or State.DetourCheck=>"Walking past the planter",
        State.CornerTurn or State.CornerCheck or State.CornerStep=>"Lining up with the starting corner",
        State.Look=>"Looking around · "+(lostAtStart?"Start":route.Label(index)),
        State.Locate=>"Finding position",State.Probe=>"Repositioning",State.Walk=>route.Label(index)+" · navigating",
        State.Harvest=>$"Table {index+1} · {sample?.Detail??"Checking harvest"}",
        State.Align when locator.Confirming=>"Recovering position",
        State.Align=>AtEnd?"Verifying return":route.Label(index)+" · lining up",
        State.Interact=>interaction!.Detail,State.LeaveStorage or State.ReturnAnchor=>"Finding the way back",State.Done=>"Back at start",
        _=>"Checking bag space"
    };

    public Autopilot(RoomMap map,PilotSettings options,Rooms rooms,LiveVision eyes,Action<Stroke> send,bool fromCorner=false)
    {
        this.map=map;this.options=options;this.rooms=rooms;this.eyes=eyes;this.send=send;
        this.fromCorner=fromCorner;
        route=map.Route;
        route.Validate();options.Validate();
        deposit=route.Deposit&&options.Deposit;
        if(route.Parts.Length!=map.Legs.Length)throw new InvalidDataException("Learn this room again.");
        paths=route.Parts.Select(p=>SmartRun.Smooth(Timeline.Build(route with{Parts=[p.TakeWhile(s=>s.Key!="E").ToArray()]}))).ToArray();
        locator=new(map,paths,options.Recover);
        localStart=rooms.LocalStart(map.Id);
        if(options.Recover)obstacle=rooms.Obstacle(map.Id);
        if(options.Recover)corner=rooms.Corner(map.Id);
        extraViews=options.Recover?rooms.ExtraViews(map.Id):[];
        foreach(string key in new[]{"hud","harvest"})
            if(!eyes.Has(key))throw new InvalidDataException("Missing learned "+key+" view.");
        if(deposit)foreach(string key in new[]{"container","inventory","bag","grid","bagTitle"})
            if(!eyes.Has(key))throw new InvalidDataException("Missing storage reference. Turn off Auto deposit or map the nightstand.");
    }

    public void Start(long now)
    {
        var previous=rooms.Progress(map.Id);
        // A resume in the middle of a walk must still use the route locator.
        // Never relearn an arbitrary position on an unattended repeat.
        checkingCorner=fromCorner&&(!started||checkingCorner||Done)&&!requestedStart&&
            previous is {Collected:0,Carrying:false,PendingTable:0,Transfer:null};
        allowAutoSave=checkingCorner&&!started&&localStart==null;
        learning=requestedStart;requestedStart=canSetStart=false;learningStart=null;
        detoured=false;obstacleVotes=0;
        cornerTried=false;cornerVotes=0;
        mask=previous.Collected&all;carrying=previous.Carrying;
        receipt=previous.Transfer;pendingTable=previous.PendingTable;
        if(receipt!=null&&!deposit)throw new InvalidOperationException("Finish the interrupted deposit or confirm it in Room options.");
        CancelSample();
        held.Clear();Problem="";Partial=false;interaction=null;wrap=false;candidate=-2;freeSlots=-1;
        started=true;growing=repositions=rejoined=0;checkBeforeHarvest=missedStorage=followedPath=false;entry=null;
        index=detours=cameraTries=0;requireDeposit=false;rush=receipt is {Empty:false};
        look=null;looks=passLooks=0;misleading.Clear();
        Enter(State.Locate,now);
    }
    public void CancelSample(){observer.Reset();locator.Reset();sample?.Dispose();sample=null;}
    public void RequestStart()
    {
        if(!canSetStart)throw new InvalidOperationException("Only set the corner at the start of a fresh pass.");
        requestedStart=true;
    }
    Alignment Home(Mat thumb)
    {
        var original=map.Start.Home(thumb);
        if(original.Aligned||localStart==null)return original;
        var local=localStart.Locate(thumb,14);
        return local.Aligned&&local.Votes>=4&&local.Score>=.60?local:original;
    }
    // The first wall check should not compete with table or walking views.
    // On another PC the wall may look different. Require a familiar bearing
    // and scenery before automatically saving a new local view.
    void CheckCorner(Mat frame,Mat thumb,long now)
    {
        if(!NoPrompt(frame)||eyes.Has("growMenu")&&eyes.Check(frame,"growMenu").Found||
            eyes.Has("bagTitle")&&Vision.Find(frame,eyes.Template("bagTitle") with{Margin=800}).Found)
        {Fail("A prompt or menu is open.");return;}
        var home=Home(thumb);
        if(home.Aligned)
        {
            if(++confirmed>=3)AtStartingCorner(now);
            return;
        }
        confirmed=0;
        if(now-since<450)return;
        if(allowAutoSave&&FamiliarCorner(frame,home))
        {
            learning=true;Enter(State.Locate,now);LearnStart(frame,thumb,now);return;
        }
        if(now-since>=1500)
        {
            canSetStart=true;
            Lost("The corner looks different on this PC.",now);
        }
    }
    bool FamiliarCorner(Mat frame,Alignment home)=>corner!=null&&home.Votes>=2&&
        Math.Abs(home.X)<=22&&Math.Abs(home.Y)<=26&&
        Vision.Find(frame,corner.Compass with{X=corner.Compass.X+corner.CompassShift,Margin=16}).Found;
    void LearnStart(Mat frame,Mat thumb,long now)
    {
        if(mask!=0||carrying||receipt!=null||pendingTable!=0||!NoPrompt(frame)||
           eyes.Has("growMenu")&&eyes.Check(frame,"growMenu").Found||
           eyes.Has("bagTitle")&&Vision.Find(frame,eyes.Template("bagTitle") with{Margin=800}).Found)
        {Fail("Stand at the starting wall with all menus and prompts closed.");return;}
        if(now-since>3500){Fail("Hold the view still at a distinctive corner.");return;}
        if(learningStart==null)
        {
            // Ignore chat, the popup and the lower corners. Keep landmarks
            // distributed across the scene, away from the character.
            var patches=Landmark.Learn(thumb,corner:true).Patches;
            if(patches.Length<4||patches.Max(p=>p.X)-patches.Min(p=>p.X)<96)
            {Fail("Include more of the wall and corner in the view.");return;}
            learningStart=new(patches);confirmed=0;return;
        }
        var fit=learningStart.Locate(thumb,8);
        if(!RouteLocator.Clear(fit)||fit.Score<.82||Math.Abs(fit.X)>2||Math.Abs(fit.Y)>2)
        {learningStart=null;confirmed=0;return;}
        if(++confirmed<3)return;
        if(checkingCorner&&!FamiliarCorner(frame,map.Start.Home(thumb)))
        {
            canSetStart=true;
            Fail("The starting view changed. Hold still in the corner.");return;
        }
        rooms.SaveStart(map.Id,learningStart);
        localStart=learningStart;learningStart=null;learning=false;canSetStart=false;
        Enter(State.Locate,now,150);
    }
    void Mark()=>rooms.Mark(map.Id,mask,carrying,receipt,pendingTable);
    public void ConfirmTable(int table)
    {
        if(table!=pendingTable||table<1||table>route.Tables||receipt!=null)
            throw new InvalidOperationException("Check the interrupted table first.");
        rooms.ConfirmTable(map.Id,table);
        pendingTable=0;carrying=true;mask|=1<<(table-1);growing&=~mask;Passed++;
    }
    void Enter(State next,long now,int delay=0)
    {
        if(state==State.Walk)observer.Reset();
        if(state is State.Locate or State.Align)locator.Reset();
        state=next;since=now;readAt=now+delay;confirmed=lastPrompt=ambiguous=otherVotes=0;
    }
    void Command(Stroke e)
    {
        if(e.Key is "Move" or "Cursor" or "VerifyCursor"){send(e);return;}
        if(e.Down){
            if(e.Key=="E"&&index<route.Tables&&pendingTable!=index+1)
            {
                pendingTable=index+1;Mark();
            }
            if(!held.Contains(e.Key)){send(e);held.Add(e.Key);}
        }else if(held.Contains(e.Key)){send(e);held.Remove(e.Key);}
    }
    void Release()
    {
        foreach(string key in held.ToArray())Command(new(0,key,false));
    }
    void Fail(string why)
    {
        CancelSample();
        string prefix=(state==State.Locate||state==State.Look&&lostAtStart?"Start":route.Label(index))+" · ";
        Problem=why.StartsWith(prefix,StringComparison.Ordinal)?why:prefix+why;
        Failed++;
        if(route.Smart?.Screenshot==true)
            try{Problem+=" Saved "+eyes.Failure();}catch{}
    }
    // Only for not knowing where we are. Anything that could leave a harvest or
    // a transfer half done, a menu, a notice or a lost window still pauses.
    void Lost(string why,long now)
    {
        if(!options.Recover||!placed||!locator.Available||pendingTable!=0||receipt!=null||sample!=null||
           looks>=maxLooks||passLooks>=maxPassLooks){Fail(why);return;}
        Release();
        // The last place it aimed at did not hold up, so try the others.
        if(state==State.Locate&&look?.Target is {} wrong)misleading.Add(wrong);
        looks++;passLooks++;lostWhy=why;
        lostAtStart=state==State.Locate;lostSetStart=canSetStart;canSetStart=false;
        lostStorage=!lostAtStart&&AtStorage&&!Skip;
        if(route.Smart?.Screenshot==true)try{eyes.Failure();}catch{}
        interaction=null;returnAnchor=null;probe=null;
        var view=eyes.Snapshot();
        bool loaded=deposit&&carrying;
        look=new(locator.Landmarks.Where(p=>!misleading.Contains(p)).ToArray(),
            route.Deposit&&eyes.Has("furniture")?eyes.Template("furniture"):null,lostStorage,lostStorage||looks>1,
            frame=>Gameplay(frame)&&(!eyes.Has("bagTitle")||!Vision.Find(frame,eyes.Template("bagTitle") with{Margin=800}).Found),
            frame=>Recognised(frame,view,loaded),Command);
        Enter(State.Look,now);look.Start(now);
    }
    // Runs on the search thread: read only the snapshot and the saved room.
    bool Recognised(Mat frame,LiveVision view,bool loaded)
    {
        if(loaded&&view.Check(frame,"container").Found)return true;
        var prompt=view.Check(frame,"harvest");
        if(prompt.SelectionBlocked||!prompt.Found&&!prompt.Dim)return false;
        using var thumb=Landmark.Thumbnail(frame);
        return ClearTable(thumb,view.SelectedTable(frame,prompt))!=null;
    }
    int Look(long now)
    {
        int delay=look!.Tick(now,eyes.Frame);
        if(look.Error.Length!=0)Fail(look.Error);
        else if(look.Exhausted)
        {
            canSetStart=lostSetStart;Fail(lostWhy);
        }
        else if(look.Found)
        {
            // Aiming proves nothing. Start again from the usual checks.
            learning=checkingCorner=false;
            candidate=-2;cameraTries=retries=replays=repositions=rejoined=0;
            detoured=cornerTried=false;cornerVotes=obstacleVotes=0;
            if(lostStorage&&look.AtCabinet)Enter(State.Align,now,100);
            else Enter(State.Locate,now,100);
        }
        return delay;
    }
    bool Gameplay(Mat f)=>eyes.Check(f,"hud").Found&&
        (!eyes.Has("inventory")||!eyes.Check(f,"inventory").Found);
    void Walk(long now,Waypoint? point=null)
    {
        Enter(State.Walk,now);
        followedPath=false;
        entry=point;
        probe=null;firstView=true;seenAt=walkStart=now;walkIndex=retries=cameraTries=anchorMisses=staticFrames=replays=0;
        lastScene=null;lastFrameAt=0;lagVotes=0;resyncAt=now;
    }
    void Next(long now)
    {
        Release();
        if(!AtEnd){index++;Walk(now);return;}
        if(missedStorage)
        {
            // A join on the return walk must still visit storage if carrying.
            missedStorage=false;wrap=false;rush=true;index=0;Walk(now);return;
        }
        if(rush)
        {
            if(carrying||++detours>route.Tables){Fail("Could not free bag space.");return;}
            rush=false;requireDeposit=false;wrap=false;
            if(mask!=all){index=0;Walk(now);return;}
        }
        if(wrap&&mask!=all){wrap=false;index=0;Walk(now);return;}
        Partial=mask!=all;
        if(!Partial){rooms.Mark(map.Id,0,false);carrying=false;}
        Enter(State.Done,now);
    }
    bool Adjust(Alignment view,long now)
    {
        if(!options.Recover||!view.Reliable||view.Aligned||cameraTries>=4)return false;
        int dx=Math.Clamp(view.X*2,-45,45),dy=Math.Clamp(view.Y*2,-34,34);
        Command(new(0,"Move",true,dx,dy));cameraTries++;
        readAt=now+180;confirmed=0;return true;
    }
    void Probe(long now,bool stuck=false)
    {
        Release();
        if(!options.Recover||retries>=5){Lost("Couldn't confirm the target. Check the route.",now);return;}
        probe=stuck?"S":new[]{"W","A","D","S","W"}[retries];
        probeLength=stuck?170:retries==4?145:75;
        retries++;
        returningFromProbe=false;Command(new(0,probe,true));Enter(State.Probe,now,probeLength);
    }
    void ReverseProbe(long now)
    {
        probe=probe switch{"W"=>"S","A"=>"D","D"=>"A",_=>"W"};
        returningFromProbe=true;Command(new(0,probe,true));Enter(State.Probe,now,probeLength);
    }
    bool RecoverWalk(Mat thumb,long now)
    {
        // Only rejoin the same leg, at most once per leg in this pass.
        // After an interaction the old approach is no longer trustworthy.
        if(!locator.Available||pendingTable!=0||retries!=0||replays!=0||
           (rejoined&(1<<index))!=0||now-since>=1250){locator.Reset();return false;}
        var spot=locator.Observe(thumb,now);
        if(spot!=null)
        {
            locator.Reset();
            if(AtEnd&&spot.Home){Next(now);return true;}
            if(spot.Leg!=index)return false;
            rejoined|=1<<index;
            Walk(now,spot.Point);
            return true;
        }
        if(!locator.Searched||locator.Confirming)return true;
        locator.Reset();return false;
    }
    bool AlongWall(Mat frame)=>corner!=null&&!cornerTried&&mask==all&&!carrying&&receipt==null&&
        pendingTable==0&&corner.Matches(frame)&&NoPrompt(frame);
    bool NoPrompt(Mat frame)=>eyes.Check(frame,"harvest") is {Found:false,Dim:false}&&
        (!eyes.Has("container")||!eyes.Check(frame,"container").Found);
    void Align(long now)
    {
        long before=System.Diagnostics.Stopwatch.GetTimestamp();
        using var frame=eyes.Frame();
        if(state==State.Locate&&deposit&&carrying&&eyes.StorageOpen(frame))
        {
            locator.Reset();
            if(candidate!=-11){candidate=-11;confirmed=0;}
            if(++confirmed>=3)
            {
                if(pendingTable>0){pendingTable=0;Mark();}
                index=route.Tables;wrap=mask!=all;
                BeginStorage(now,true);
            }
            return;
        }
        if(!Gameplay(frame))
        {
            if(state==State.Locate&&deposit&&carrying&&now-since<1700)
            {
                locator.Reset();candidate=-2;confirmed=0;return;
            }
            Fail("Unexpected screen. Close menus first.");return;
        }
        if(state!=State.Locate&&AtStorage&&!Skip){BeginStorage(now);return;}
        using var thumb=Landmark.Thumbnail(frame);
        if(state==State.Locate){Locate(frame,thumb,now);return;}
        var view=AtEnd?Home(thumb):map.Legs[index].End.Locate(thumb);
        if(AtStorage&&Skip)
        {
            if(eyes.Check(frame,"container").Found||view.Aligned)
            {
                if(++confirmed>=2)Next(now);
                return;
            }
            if(options.Recover&&StorageSearch.Nearby(frame,eyes))
            {
                returnAnchor=new StorageSearch(eyes,Command,3);
                returnAnchor.Start(now);Enter(State.ReturnAnchor,now);return;
            }
        }
        if(AtEnd)
        {
            if(!view.Aligned&&AlongWall(frame))
            {
                confirmed=obstacleVotes=0;
                if(++cornerVotes>=3)
                {
                    cornerTried=true;turnLeft=corner!.Turn;Enter(State.CornerTurn,now);
                }
                return;
            }
            cornerVotes=0;
            if(!detoured&&!view.Aligned&&obstacle!=null&&obstacle.Matches(frame))
            {
                confirmed=0;
                if(++obstacleVotes>=3)
                {
                    detoured=true;detourStep=0;Enter(State.DetourCheck,now);
                }
                return;
            }
            obstacleVotes=0;
            if(view.Aligned)locator.Reset();
            else
            {
                confirmed=0;
                if(RecoverWalk(thumb,now))return;
            }
            if(Adjust(view,now))return;
            if(view.Aligned)
            {
                if(++confirmed>=2)Next(now);
            }
            else if(now-since>2300)Lost("Return did not match the starting landmark.",now);
            else confirmed=0;
            return;
        }
        var prompt=eyes.Check(frame,AtStorage?"container":"harvest");
        if(!Skip&&SelectionUnclear(prompt,now))return;
        bool selected=!AtStorage&&eyes.SelectedTable(frame,prompt);
        if(selected)view=TableView(thumb,index,true);
        bool visible=prompt.Found||(!AtStorage&&prompt.Dim);
        if(!view.Aligned&&!visible&&!AtStorage)
        {
            confirmed=otherVotes=0;
            if(RecoverWalk(thumb,now))return;
        }
        else locator.Reset();
        bool onRoute=false;
        if(!AtStorage&&(visible||Skip)&&(view.Aligned||selected||now-since>=400))
        {
            var next=Enumerable.Range(0,route.Tables).Where(n=>n!=index)
                .Select(n=>(Index:n,View:TableView(thumb,n,selected)))
                .Where(x=>x.View.Reliable).OrderByDescending(x=>x.View.Score).ToArray();
            if(next.Length!=0&&next[0].View.Aligned&&next[0].View.Score>=view.Score-.035&&
                !(selected&&ApproachConfirms(thumb,index,view,next)))
            {
                // No action, including skipping an unripe table, until the
                // same physical table wins on consecutive observations.
                confirmed=0;
                var best=next[0];
                double runnerUp=Math.Max(view.Score,next.Length>1?next[1].View.Score:0);
                if(visible&&options.Recover&&repositions<2&&best.View.Score>=.42&&best.View.Score-runnerUp>.075)
                {
                    if(otherTable!=best.Index){otherTable=best.Index;otherVotes=0;}
                    if(++otherVotes>=3)
                    {
                        repositions++;index=best.Index;
                        wrap=(mask&((1<<index)-1))!=((1<<index)-1);
                        probe=null;cameraTries=retries=replays=0;
                        Enter(State.Align,now,140);return;
                    }
                }
                else otherVotes=0;
                if(++ambiguous>=9||now-since>3200)Lost("Table location unclear. Face a distinctive room landmark.",now);
                return;
            }
            // A ready table reached during the recorded walk may look quite
            // different at maturity. Require the actual selected Harvest row,
            // no competing aligned table, and a stable stop before using it.
            onRoute=selected&&followedPath&&!Skip&&options.Recover&&
                !next.Any(x=>x.View.Aligned)&&prompt.Score>=.92&&now-since>=250;
        }
        otherVotes=0;
        long cost=(long)System.Diagnostics.Stopwatch.GetElapsedTime(before).TotalMilliseconds;
        if(cost>260){confirmed=0;if(now-since>3500)Fail("The room view is updating too slowly.");return;}
        now+=cost;
        if(!onRoute&&Adjust(view,now))return;
        if((view.Aligned||onRoute)&&(visible||Skip))
        {
            int kind=Skip?1:prompt.Dim?2:3;
            if(kind!=lastPrompt){lastPrompt=kind;confirmed=0;}
            if(++confirmed<(onRoute&&!view.Aligned?4:kind==2||view.AtPrompt?3:2))
            {
                if(now-since>3500)Fail("Harvest prompt is flickering. Hold the view still.");
                return;
            }
            probe=null;
            if(Skip||prompt.Dim)
            {
                if(!Skip&&pendingTable==index+1)
                {
                    Fail("Harvest is grey, but the bar wasn't confirmed.");return;
                }
                if(!Skip&&prompt.Dim)growing|=1<<index;
                Next(now);return;
            }
            if(deposit&&carrying&&freeSlots<0)
            {
                // An interruption loses the estimate of remaining capacity.
                // Rebuild it before trying to add another full table.
                CheckCapacity(now,true);return;
            }
            if(!AtStorage)
            {
                var hold=route.Parts[index].First(s=>s.Key=="E").Ms;
                sample=new RoomHarvest(frame,prompt,eyes,now,hold);
                Command(new(0,"E",true));
                Enter(State.Harvest,now);
            }
            else BeginStorage(now);
            return;
        }
        confirmed=0;
        if(now-since<520)return;
        if(probe!=null&&!returningFromProbe){ReverseProbe(now);return;}
        Probe(now);
    }
    bool ApproachConfirms(Mat thumb,int expected,Alignment best,(int Index,Alignment View)[] competitors)
    {
        // Only break a near tie when the same leading table also wins by
        // a wide margin at the final saved approach, with the same offset.
        if(!best.Aligned||best.Score<.33||!options.Recover||map.Legs[expected].Waypoints.LastOrDefault() is not {} point)return false;
        var fit=point.View.Locate(thumb);
        if(Math.Abs(fit.X-best.X)>12||Math.Abs(fit.Y-best.Y)>12)return false;
        if(fit.Votes<4||fit.Score<.40)
        {
            // A planted row and its neighbour can have the same wall.
            // Verify both the final approach and the start of the departure.
            if(!fit.Aligned||fit.Score<.33||expected+1>=map.Legs.Length||
               map.Legs[expected+1].Waypoints.FirstOrDefault() is not {} exit||
               exit.At>600||exit.View.Locate(thumb) is not {Votes:>=4,Score:>=.43})return false;
        }
        foreach(var other in competitors.Where(c=>c.View.Score>=best.Score-.075))
        {
            if(best.Score<=other.View.Score+.005||map.Legs[other.Index].Waypoints.LastOrDefault() is not {} rival||
               fit.Score-rival.View.Locate(thumb).Score<.12)return false;
        }
        return true;
    }
    bool SelectionUnclear(Match prompt,long now)
    {
        if(!prompt.SelectionBlocked)return false;
        confirmed=otherVotes=0;candidate=-2;locator.Reset();
        if(now-since>=1500)Fail("Check the Grow Table heading and highlight Harvest before resuming.");
        return true;
    }
    void ConfirmGameplay()
    {
        placed=true;
        if(receipt?.Empty==true)
        {
            // The last verified stack is gone and gameplay is visible.
            receipt=null;carrying=false;Mark();
        }
        if(pendingTable>0)
        {
            // Ordinary resume leaves the unconfirmed table eligible for recheck.
            pendingTable=0;Mark();
        }
    }
    (int Index,Alignment View)? ClearTable(Mat thumb,bool selected)
    {
        var scores=Enumerable.Range(0,route.Tables)
            .Select(n=>(Index:n,View:TableView(thumb,n,selected)))
            .Where(x=>x.View.Reliable).OrderByDescending(x=>x.View.Score).ToArray();
        return scores.Length>0&&(scores[0].View.Score>=.37&&
            (scores.Length==1||scores[0].View.Score-scores[1].View.Score>.065)||
            selected&&ApproachConfirms(thumb,scores[0].Index,scores[0].View,scores[1..]))?scores[0]:null;
    }
    // Require three stable views and a clear lead over the next best match.
    void Locate(Mat frame,Mat thumb,long now)
    {
        if(learning){LearnStart(frame,thumb,now);return;}
        if(checkingCorner){CheckCorner(frame,thumb,now);return;}
        int match=-2;
        var home=Home(thumb);
        var prompt=eyes.Check(frame,"harvest");
        if(SelectionUnclear(prompt,now))return;
        if(prompt.Found||prompt.Dim)
        {
            locator.Reset();
            bool selected=eyes.SelectedTable(frame,prompt);
            if(ClearTable(thumb,selected) is {} best)
            {
                if(best.View.Aligned)match=best.Index;
                else if(best.View.Score>=.45&&options.Recover&&cameraTries<4&&now-since<4600)
                {
                    // Confirm the same off-centre table twice before turning.
                    // Positive candidates are reserved for aligned views.
                    int offset=-3-best.Index;
                    if(candidate!=offset){candidate=offset;confirmed=0;}
                    if(++confirmed>=2)Adjust(best.View,now);
                    return;
                }
            }
        }
        else if(route.Deposit&&eyes.Has("container")&&eyes.Check(frame,"container").Found)
        {
            locator.Reset();
            if(deposit&&carrying||map.Legs[route.Tables].End.Locate(thumb).Aligned||StorageSearch.Nearby(frame,eyes))match=route.Tables;
        }
        else if(home.Aligned){locator.Reset();match=-1;}
        else if(AlongWall(frame)||!carrying&&mask==all&&obstacle!=null&&obstacle.Matches(frame))
        {
            locator.Reset();match=paths.Length-1;
        }
        else if(options.Recover&&route.Deposit&&StorageSearch.Nearby(frame,eyes))
        {
            locator.Reset();match=route.Tables;
        }
        else
        {
            var spot=locator.Observe(thumb,now);
            if(spot!=null)
            {
                ConfirmGameplay();
                if(spot.Home){AtStartingCorner(now);return;}
                index=spot.Leg;
                int earlier=(1<<Math.Min(index,route.Tables))-1;
                wrap=(mask&earlier)!=earlier;
                missedStorage=AtEnd&&deposit&&carrying;
                Walk(now,spot.Point);return;
            }
            if((!locator.Available||locator.Searched&&!locator.Ambiguous&&!locator.Confirming)&&
               home.Reliable&&home.Score>=.42&&options.Recover&&cameraTries<4&&now-since<4600)
            {
                if(candidate!=-10){candidate=-10;confirmed=0;}
                if(++confirmed>=2){locator.Reset();Adjust(home,now);}
                return;
            }
        }
        if(match!=candidate){candidate=match;confirmed=0;}
        if(match!=-2&&++confirmed>=3)
        {
            ConfirmGameplay();
            if(match==-1){AtStartingCorner(now);return;}
            index=match;
            wrap=(mask&((1<<index)-1))!=((1<<index)-1);
            retries=replays=cameraTries=0;probe=null;
            Enter(State.Align,now,100);return;
        }
        if(now-since>=5000)
        {
            canSetStart=mask==0&&!carrying&&receipt==null&&pendingTable==0&&NoPrompt(frame);
            Lost(locator.Ambiguous?"Two different route positions still match.":prompt.Found||prompt.Dim?
                "Harvest is visible but the table is unclear. Try a different table.":"Could not identify the starting view.",now);
        }
    }
    void AtStartingCorner(long now)
    {
        checkingCorner=false;placed=true;
        locator.Reset();
        if(mask==all&&(!deposit||!carrying)){index=paths.Length-1;Next(now);return;}
        index=0;Walk(now);
    }
    void BeginStorage(long now,bool open=false)
    {
        if(!AtStorage||Skip)throw new InvalidOperationException("No pending deposit at this stop.");
        var key=route.Parts[index].First(s=>s.Key=="E");
        var sections=route.Parts.ToArray();sections[index]=[key];
        var part=route with{Parts=sections,Smart=new(true,AtStorage&&options.Recover?3:0,0,0,false)};
        interaction=new SmartRun(part,eyes,Command,index)
        {
            PersistentTransfers=new TransferLog(receipt,value=>
            {
                rooms.Mark(map.Id,mask,true,value,pendingTable);
                receipt=value;
            })
        };
        interaction.Start(now);
        if(open)interaction.BeginTransfer(now);
        Enter(State.Interact,now);
    }
    bool CheckWalk(long now)
    {
        var line=paths[index];
        bool moving=held.Overlaps(directions);
        if(observer.Take() is {} result)
        {
            long age=now-result.Taken;
            if(result.Error.Length!=0){Release();Fail(result.Error);return false;}
            if(age<=260)
            {
                seenAt=result.Taken;
                if(result.Container||result.Arrived)
                {
                    // Recheck the prompt at rest before pressing E.
                    Release();probe=null;cameraTries=0;Enter(State.Align,now,145);return false;
                }
                if(firstView)
                {
                    firstView=false;
                    if(entry==null)walkStart=now;
                    else
                    {
                        SeekWalk(now,entry.At);
                        entry=null;
                    }
                }
                if(result.Scene!=null&&moving&&result.Taken-lastFrameAt>=145)
                {
                    staticFrames=lastScene!=null&&WalkObserver.Still(lastScene,result.Scene)?staticFrames+1:0;
                    lastScene=result.Scene;lastFrameAt=result.Taken;
                    if(staticFrames>=4)
                    {
                        if(!options.Recover||replays>=2){Release();Lost("Movement appears blocked.",now);return false;}
                        replays++;staticFrames=0;Probe(now,true);probeLength=-probeLength;return false;
                    }
                }
                if(!moving){staticFrames=0;lastScene=null;}
                if(result.Fit is {} fit)
                {
                    if(!fit.Reliable)
                    {
                        lagVotes=0;
                        // The long return turns past a blank wall. A missing
                        // waypoint there does not mean we reached the corner.
                        // Finish the bounded walk while the HUD and obstacle
                        // checks remain active. Never extend its duration.
                        if(++anchorMisses>6&&!AtEnd){Release();cameraTries=0;Enter(State.Align,now,200);return false;}
                    }
                    else
                    {
                        anchorMisses=0;
                        if(options.Recover&&moving&&age<=155&&now>=resyncAt)
                        {
                            int dir=result.Offset;
                            lagVotes=dir==0?0:Math.Sign(lagVotes)==dir?lagVotes+dir:dir;
                            if(Math.Abs(lagVotes)>=2)
                            {
                                long nextEvent=walkIndex<line.Events.Count?line.Events[walkIndex].At:line.Duration;
                                walkStart-=dir<0?-45:Math.Clamp(nextEvent-(now-walkStart)-1,0,45);
                                lagVotes=0;resyncAt=now+550;
                            }
                            if(!fit.Aligned&&cameraTries<5)
                            {
                                Command(new(0,"Move",true,Math.Clamp(fit.X,-24,24),Math.Clamp(fit.Y,-18,18)));
                                cameraTries++;resyncAt=now+195;
                            }
                        }
                    }
                }
            }
        }
        if(now-seenAt>(firstView?1600:500))
        {
            Release();Fail("The game view stopped updating. Check the window.");return false;
        }
        if(now>=readAt&&!observer.Busy)
        {
            observer.Schedule(eyes,now,new(map.Legs[index],now-walkStart,line.Duration,
                AtStorage,!AtEnd&&!Skip,moving,options.Recover&&moving&&now>=resyncAt,firstView,entry?.View,
                AtEnd&&walkIndex==line.Events.Count&&held.Count==0));
            readAt=now+(AtStorage&&!Skip?75:line.Duration-(now-walkStart)<1100?95:170);
        }
        return !firstView;
    }
    void SeekWalk(long now,int at)
    {
        var cursor=WalkCursor.Seek(paths[index],at);
        walkIndex=cursor.Next;
        foreach(string key in cursor.Held)Command(new(0,key,true));
        walkStart=now-cursor.At;seenAt=now;probe=null;lastScene=null;
        staticFrames=anchorMisses=lagVotes=0;resyncAt=now+250;
    }
    void AfterInteraction(long now)
    {
        var interaction=this.interaction!;
        if(interaction.Problem.Length>0)
        {
            Release();
            if(!interaction.Done&&interaction.Transferred==0&&StorageSearch.Lost(interaction.Problem))Lost(interaction.Problem,now);
            else Fail(interaction.Problem);
            return;
        }
        if(!interaction.Done)return;
        receipt=null;carrying=false;freeSlots=-1;Mark();
        looks=0;misleading.Clear();
        cameraTries=0;Enter(State.LeaveStorage,now,220);
    }
    void Harvested(long now)
    {
        looks=0;misleading.Clear();
        pendingTable=0;Passed++;mask|=1<<index;growing&=~(1<<index);carrying=true;Mark();
        // Reserve up to one new slot per bush. A previous capacity check
        // can cover multiple tables, avoiding unnecessary inventory toggles.
        if(freeSlots>=0)freeSlots=Math.Max(0,freeSlots-6);
        if(deposit&&index<route.Tables-1&&mask!=all&&freeSlots<6)
            CheckCapacity(now,false);
        else Next(now);
    }
    void CheckCapacity(long now,bool beforeHarvest)
    {
        checkBeforeHarvest=beforeHarvest;
        previousSpace=-1;requireDeposit=false;
        Command(new(0,"Tab",true));Enter(State.OpenBag,now,100);
    }
    void InspectBag(long now)
    {
        using var frame=eyes.Frame();
        if(eyes.Check(frame,"inventory").Found){Fail("Expected the personal Bag. Close the container.");return;}
        var label=eyes.Template("bagTitle");
        var hit=Vision.Find(frame,label with{Margin=Math.Min(frame.Width/2,800)});
        if(!hit.Found)
        {
            previousSpace=-1;
            if(now-since>1700)Fail("Could not verify the personal Bag view.");
            return;
        }
        var grid=eyes.Template("grid");
        int x=grid.X+hit.Dx,y=grid.Y+hit.Dy;
        if(x<0||y<0||x+grid.W>frame.Width||y+grid.H>frame.Height){Fail("Bag layout changed.");return;}
        int spaces=System.Numerics.BitOperations.PopCount(BagLayout.EmptySlots(frame,grid with{X=x,Y=y}));
        if(previousSpace!=spaces)
        {
            previousSpace=spaces;
            if(now-since>2300)Fail("Bag capacity did not settle. Close the Bag and resume.");
            return;
        }
        freeSlots=spaces;
        requireDeposit=spaces<6;
        Command(new(0,"Tab",true));Enter(State.CloseBag,now,100);
    }
    public int Tick(long now)
    {
        if(Done||Problem.Length!=0)return 50;
        try
        {
            if(state==State.Harvest)
            {
                if(sample!.Update(now,eyes,Command,rooms,map))
                {
                    CancelSample();
                    Harvested(now);
                }
                return 8;
            }
            if(state==State.Walk)
            {
                var line=paths[index];
                if(!firstView&&now-walkStart>=line.Duration)
                {
                    Release();probe=null;cameraTries=0;Enter(State.Align,now,140);return 5;
                }
                if(!CheckWalk(now))return 5;
                while(walkIndex<line.Events.Count&&line.Events[walkIndex].At<=now-walkStart)
                {
                    var stroke=line.Events[walkIndex++];
                    if(stroke.Down&&stroke.Key is "W" or "A" or "S" or "D")followedPath=true;
                    Command(stroke);
                }
                return 2;
            }
            if(state==State.Interact)
            {
                int moved=interaction!.Transferred;
                int sleep=interaction!.Tick(now);
                Transferred+=interaction.Transferred-moved;
                AfterInteraction(now);
                return sleep;
            }
            if(state==State.Look)return Look(now);
            if(state==State.ReturnAnchor)
            {
                int delay=returnAnchor!.Tick(now);
                if(returnAnchor.Error is {} error)
                {
                    if(StorageSearch.Lost(error))Lost(error,now);else Fail(error);
                }
                else if(returnAnchor.Found)Next(now);
                return delay;
            }
            if(now<readAt)return 8;
            readAt=now+110;
            switch(state)
            {
                case State.CornerTurn:
                    int delta=Math.Clamp(turnLeft,-29,29);
                    Command(new(0,"Move",true,delta,0));
                    turnLeft-=delta;
                    if(turnLeft==0)Enter(State.CornerCheck,now,200);
                    else readAt=now+8;
                    break;
                case State.CornerCheck:
                    using(var frame=eyes.Frame())
                    {
                        if(!Gameplay(frame)||!NoPrompt(frame)||!corner!.Matches(frame,true))
                        {Fail("Could not verify the turn at the starting wall.");break;}
                        if(++confirmed<2)break;
                        Command(new(0,corner.SideMs<0?"A":"D",true));
                        Enter(State.CornerStep,now,Math.Abs(corner.SideMs));
                    }
                    break;
                case State.CornerStep:
                    Release();cameraTries=0;Enter(State.Align,now,220);
                    break;
                case State.Detour:
                    Release();
                    if(++detourStep==3){cameraTries=0;Enter(State.Align,now,240);}
                    else Enter(State.DetourCheck,now,160);
                    break;
                case State.DetourCheck:
                    using(var frame=eyes.Frame())
                    {
                        if(!Gameplay(frame)||eyes.Check(frame,"harvest") is {Found:true} or {Dim:true}||
                            detourStep==0&&!obstacle!.Matches(frame))
                        {Lost("Return path changed.",now);break;}
                        using var small=Landmark.Thumbnail(frame);
                        if(Home(small).Aligned){Enter(State.Align,now,200);break;}
                        var (key,ms)=detourStep switch{0=>("D",220),1=>("W",500),_=>("A",200)};
                        Command(new(0,key,true));
                        Enter(State.Detour,System.Diagnostics.Stopwatch.GetElapsedTime(0,System.Diagnostics.Stopwatch.GetTimestamp()).Ticks/TimeSpan.TicksPerMillisecond,ms);
                    }
                    break;
                case State.Locate:case State.Align:Align(now);break;
                case State.LeaveStorage:
                    using(var frame=eyes.Frame())
                    {
                        if(!Gameplay(frame))
                        {
                            if(now-since>1500)Fail("Close the inventory before returning.");
                            break;
                        }
                        using var thumb=Landmark.Thumbnail(frame);
                        var view=map.Legs[index].End.Locate(thumb);
                        if(view.Aligned||!options.Recover){Next(now);break;}
                        if(view.Reliable&&view.Score>=.42&&Adjust(view,now))break;
                        if(now-since>1250)Next(now);
                    }
                    break;
                case State.Probe:
                    Release();
                    if(probeLength<0)
                    {
                        int retryAt=(int)Math.Max(0,since-walkStart-420);
                        SeekWalk(now,retryAt);Enter(State.Walk,now);
                    }
                    else{if(returningFromProbe)probe=null;Enter(State.Align,now,170);}
                    break;
                case State.OpenBag:Release();Enter(State.InspectBag,now,300);break;
                case State.InspectBag:InspectBag(now);break;
                case State.CloseBag:Release();Enter(State.WaitClose,now,260);break;
                case State.WaitClose:
                    using(var f=eyes.Frame())
                    {
                        if(!Gameplay(f)||Vision.Find(f,eyes.Template("bagTitle") with{Margin=800}).Found)
                        {
                            if(now-since>1800)Fail("Bag did not close.");
                            break;
                        }
                    }
                    if(requireDeposit)rush=true;
                    if(checkBeforeHarvest&&!requireDeposit)
                    {
                        checkBeforeHarvest=false;Enter(State.Align,now,150);break;
                    }
                    checkBeforeHarvest=false;
                    Next(now);break;
            }
        }
        catch(Exception ex){Fail(ex.Message);}
        return 8;
    }
}
