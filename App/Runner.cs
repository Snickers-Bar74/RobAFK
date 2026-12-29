namespace RobAFK;

internal record Status(string Phase,string Detail,int Seconds,int Completed,bool Paused,string Message,
    int Passed=0,int Failed=0,bool Guided=false,int Transferred=0,bool DepositOnly=false,PilotProgress? Pilot=null,int Jumps=0);

internal sealed class Runner
{
    readonly Timeline line;
    readonly Route route;
    readonly Func<bool> focus;
    readonly Action<Stroke> send;
    readonly bool afk,once,only;
    readonly string jump;
    readonly ICycle? smart;
    readonly IRecognition? observer;
    readonly int section;
    readonly int routeLength;
    public bool Precise=>playing&&!paused&&!finished;
    readonly HashSet<string> held=[];
    readonly Dictionary<string,int> depth=new();
    long due,started,nextJump,releaseJump,last,delayLeft;
    int i,completed,emptyPasses,passedAtStart;
    bool playing,paused,finished;
    int jumps;
    readonly DateTimeOffset? cutoff;
    bool focusPause,waitingForIdle;
    long focusRestoredAt;
    const int FocusDelayMs=5000,IdleDelayMs=300000;
    readonly Func<uint> idle;
    string reason="";
    public Runner(Route route,long now,Func<bool> focus,Action<Stroke> send,bool afk,string jump,bool once=false,bool only=false,IRecognition? vision=null,int section=-1,
        RoomMap? room=null,PilotSettings? settings=null,Rooms? rooms=null,DateTimeOffset? cutoff=null,Func<uint>? idle=null)
    {
        route.Validate();
        this.cutoff=cutoff;
        this.idle=idle??Input.IdleMilliseconds;
        this.section=section;
        line=Timeline.Build(section>=0?Checkpoints.Section(route,section):route);
        routeLength=line.Duration;
        if(!only && line.Events.Count==0)throw new InvalidDataException("Record or add a game action first.");
        this.route=route;this.focus=focus;this.send=send;this.afk=afk&&!once;this.jump=jump;this.once=once;this.only=only;
        bool depositOnly=room==null&&route.Smart?.Enabled!=true&&route.AutoDeposit&&route.Deposit&&(section<0||section==route.Tables);
        if(only&&cutoff!=null)observer=vision??throw new InvalidOperationException("Missing overnight HUD reference.");
        if((route.Smart?.Enabled==true||depositOnly)&&!only)
        {
            observer=vision;
            void Forward(Stroke e){
                if(!focus())throw new InvalidOperationException("Focus changed. Recheck position before starting.");
                Emit(vision is LiveVision live?live.Project(e):e);
            }
            smart=depositOnly
                ?new DepositMacro(route,vision??throw new InvalidOperationException("Missing deposit references."),Forward,section)
                :room==null
                ?new SmartRun(route,vision??throw new InvalidOperationException("Calibrate visual recognition first."),Forward,section)
                :new Autopilot(room,settings!,rooms!,(LiveVision)vision!,Forward,fromCorner:true);
        }
        last=now;
        due=now+(once?5000:route.Delay<0?Interval:route.Delay*1000L);
        nextJump=now+120000;
    }
    long Interval=>(long)Math.Round(route.Minutes*60000);
    void Release()
    {
        (smart as Autopilot)?.CancelSample();
        foreach(var key in held.ToArray())
        {
            try{send(new(0,key,false));held.Remove(key);}catch{reason="Windows could not release "+key+". Tap it once in game.";}
        }
        depth.Clear();
        releaseJump=0;
    }
    public void Stop(string message="")
    {
        finished=true;reason=message;Release();
    }
    public void Pause(long now,string message="")
    {
        if(finished||paused)return;
        paused=true;
        reason=playing?(string.IsNullOrEmpty(message)?"":message+" ")+(smart is Autopilot pilot?
            pilot.ResumeHint:"Reset your position. Resume starts over."):message;
        delayLeft=playing?5000:Math.Max(5000,due-now);
        playing=false;
        Release();
    }
    public void Resume(long now,int harvested=0,bool setStart=false)
    {
        if(!paused||finished)return;
        if(held.Count!=0){Stop("Check held keys before restarting.");return;}
        if(setStart&&smart is Autopilot room)room.RequestStart();
        if(harvested!=0&&smart is Autopilot pilot)pilot.ConfirmTable(harvested);
        if(waitingForIdle)delayLeft=Math.Max(5000,due-now);
        paused=focusPause=waitingForIdle=false;focusRestoredAt=0;reason="";
        due=now+delayLeft;nextJump=now+120000;last=now;
    }
    bool Safe(long now)
    {
        if(focus())return true;
        focusPause=true;waitingForIdle=cutoff!=null&&!playing&&!only;
        Pause(now,"Paused when ROB RUN lost focus.");
        return false;
    }
    string PauseReason()
    {
        if(!paused||!focusPause||finished)return reason;
        if(!focus())return reason+" Switch back to the game.";
        if(waitingForIdle)return "ROB RUN is focused. Overnight farming resumes after five minutes of inactivity, or choose Resume now.";
        return reason.Replace("Paused when ROB RUN lost focus.","ROB RUN is focused again. Choose Resume when ready.");
    }
    void Emit(Stroke stroke)
    {
        if(stroke.Key is "Move" or "Cursor" or "VerifyCursor"||stroke.Key.StartsWith("Wheel")){send(stroke);return;}
        int n=depth.GetValueOrDefault(stroke.Key);
        depth[stroke.Key]=n+(stroke.Down?1:-1);
        if(stroke.Down && n==0){send(stroke);held.Add(stroke.Key);}
        if(!stroke.Down && n==1){send(stroke);held.Remove(stroke.Key);}
    }
    internal static long RetryDelay(long interval,int emptyPasses)=>
        Math.Min(interval,120000L<<Math.Clamp(emptyPasses-1,0,2));
    public int Tick(long now)
    {
        if(!finished&&cutoff is {} until&&DateTimeOffset.UtcNow>=until)Stop("Overnight farming finished.");
        if(!finished&&paused&&waitingForIdle)
        {
            if(!focus())focusRestoredAt=0;
            else if(focusRestoredAt==0)focusRestoredAt=now;
            else if(now-focusRestoredAt>=FocusDelayMs&&idle()>=IdleDelayMs)Resume(now);
        }
        if(finished||paused)return 50;
        if(now-last>(playing?500:3000)){Pause(now,"The PC was asleep or stalled. Check your position.");return 50;}
        last=now;
        if(!Safe(now))return 50;
        if(releaseJump!=0&&now>=releaseJump){Emit(new(0,jump,false));releaseJump=0;jumps++;}
        if(!playing && !only && now>=due)
        {
            started=now;i=0;playing=true;
            passedAtStart=smart?.Passed??0;
            smart?.Start(now);
        }
        if(playing)
        {
            long elapsed=now-started;
            if(smart!=null)
            {
                int wait=smart.Tick(now);
                if(smart.Problem.Length>0){Pause(now,smart.Problem);return 50;}
                if(!smart.Done)return wait;
            }
            while(smart==null && i<line.Events.Count && line.Events[i].At<=elapsed)
            {
                if(!Safe(now))return 50;
                Emit(line.Events[i++]);
            }
            if(smart!=null||elapsed>=line.Duration)
            {
                Release();playing=false;
                if(smart is Autopilot {Partial:true} pilot)
                {
                    if(once){Stop($"Trip finished. {pilot.Remaining} still pending. No recheck scheduled.");return 50;}
                    emptyPasses=pilot.Passed==passedAtStart?Math.Min(3,emptyPasses+1):0;
                    due=now+RetryDelay(Interval,emptyPasses);
                    return 20;
                }
                completed++;emptyPasses=0;
                if(once || (route.Limit>0 && completed>=route.Limit))Stop(once?(smart is Autopilot?"Trip finished.":"Test finished."):"Run limit reached.");
                else{
                    // During the night, allow the last table a full growing
                    // interval too. This avoids an immediate empty lap.
                    due=(cutoff!=null&&smart is Autopilot?now:started)+Interval;
                    if(due<=now)due+=((now-due)/Interval+1)*Interval;
                    if(smart is not Autopilot)nextJump=now+120000;
                }
            }
            else return (int)Math.Clamp((i<line.Events.Count?line.Events[i].At:line.Duration)-elapsed,1,12);
        }
        else if(afk && now>=nextJump && (only||due-now>500))
        {
            if(observer!=null)
            {
                var view=observer.Read("hud","inventory");
                if(!view["hud"].Found||view.GetValueOrDefault("inventory")?.Found==true)
                {
                    Pause(now,"Unexpected screen while waiting. Check the game.");
                    return 50;
                }
                if(!Safe(now))return 50;
            }
            Emit(new(0,jump,true));releaseJump=now+85;nextJump=now+120000;
        }
        return 20;
    }
    public Status Read(long now)
    {
        // While waiting for inactivity, the saved route delay is frozen and
        // can be much longer than the time until scheduling resumes.
        bool recovering=paused&&!finished&&waitingForIdle&&focusRestoredAt!=0;
        var seconds=recovering?Math.Max(FocusDelayMs-(now-focusRestoredAt),IdleDelayMs-(long)idle()):
            playing?(smart!=null?now-started:started+routeLength-now):only?nextJump-now:paused?delayLeft:due-now;
        var part=Array.FindIndex(line.Ends,e=>e>now-started);
        var detail=playing?smart?.Detail??route.Label(section>=0?section:part<0?line.Ends.Length-1:part):
            only?"Next jump in":completed>0?"Next run in":"Starts in";
        if(!playing&&smart is Autopilot {Partial:true})detail="Checking again in";
        return new(finished?"done":paused?"paused":playing?"running":"waiting",recovering?"Auto-resume in":paused?"Paused":detail,
            (int)Math.Max(0,(seconds+999)/1000),completed,paused,PauseReason(),smart?.Passed??0,smart?.Failed??0,smart!=null,smart?.Transferred??0,smart is DepositMacro,
            (smart as Autopilot)?.Progress,jumps);
    }
}
