using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RobAFK;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if(args.Contains("--check"))
        {
            // Verify deployment, including extraction of the native WebView2 loader.
            Environment.ExitCode=1;
            using var testFrame=OpenCvSharp.Mat.Zeros(40,40,OpenCvSharp.MatType.CV_8UC1).ToMat();
            OpenCvSharp.Cv2.Rectangle(testFrame,new OpenCvSharp.Rect(10,10,10,10),OpenCvSharp.Scalar.White,-1);
            if(!Vision.Find(testFrame,Vision.Make(testFrame,"hud",new(7,7,18,18),3,.9)).Found)return;
            using var probeSignal=new AutoResetEvent(false);
            using var probe=new Popup(probeSignal,Directory.CreateTempSubdirectory("RobAFK-check-").FullName,new RobRun(),true);
            using var timeout=new System.Windows.Forms.Timer {Interval=20000};
            timeout.Tick+=(_,_)=>Application.Exit();
            timeout.Start();
            Application.Run(probe);
            return;
        }
        using var instance=new Mutex(true,@"Local\RobAFK.User",out var first);
        using var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\RobAFK.Open");
        if(!first){signal.Set();return;}
        try
        {
            var cutoff=args.FirstOrDefault(x=>x.StartsWith("--until="));
            DateTimeOffset? end=null;
            if(cutoff!=null)
            {
                if(!long.TryParse(cutoff[8..],out var seconds))return;
                end=DateTimeOffset.FromUnixTimeSeconds(seconds);
                if(end<=DateTimeOffset.Now||end>DateTimeOffset.Now.AddHours(16))return;
            }
            var scheduled=args.FirstOrDefault(x=>x.StartsWith("--next="));
            DateTimeOffset? next=null;
            if(scheduled!=null)
            {
                if(end==null||!long.TryParse(scheduled[7..],out var stamp))return;
                next=DateTimeOffset.FromUnixTimeSeconds(stamp);
                if(next>DateTimeOffset.Now.AddHours(24))return;
            }
            using var app=new Popup(signal){StartOneTrip=args.Contains("--one-trip"),EndAt=end,NextAt=next};
            Application.Run(app);
        }
        catch(Exception ex){MessageBox.Show(ex.Message+"\n\nYour saved routes have been left in place.","RobAFK");}
    }
}

sealed partial class Popup:Form
{
    readonly IGame game;
    static readonly JsonSerializerOptions Json=Storage.Json;
    readonly Storage storage;
    readonly EventWaitHandle signal;
    readonly WebView2 web=new(){Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Transparent};
    readonly NotifyIcon tray=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=50};
    readonly HashSet<int> bound=[];
    Library lib;
    bool ready,quitting;
    internal bool StartOneTrip;
    internal DateTimeOffset? EndAt;
    internal DateTimeOffset? NextAt;
    bool keepingAwake;
    [DllImport("kernel32.dll")]static extern uint SetThreadExecutionState(uint flags);
    void StayAwake(bool enabled)
    {
        if(enabled==keepingAwake)return;
        if(SetThreadExecutionState(enabled?0x80000003u:0x80000000u)!=0)keepingAwake=enabled;
    }
    bool oneTrip;
    readonly string tripFile;
    void LogTrip(string message,bool begin=false)
    {
        if(!oneTrip&&EndAt==null)return;
        try
        {
            string line=$"{DateTime.Now:HH:mm:ss}  {message}"+Environment.NewLine;
            if(EndAt!=null)File.AppendAllText(Path.Combine(Path.GetDirectoryName(tripFile)!,"overnight.log"),line);
            else if(begin)File.WriteAllText(tripFile,line);else File.AppendAllText(tripFile,line);
        }
        catch(Exception ex) when(ex is UnauthorizedAccessException or IOException){}
    }
    readonly bool checking;

    Route? pending;
    string task="";
    long deadline,arm;
    Recorder? capture;
    readonly List<Step[]> cuts=[];
    int marker,from;
    long segmentStart,takeStart;
    Runner? run;
    readonly object gate=new();
    readonly AutoResetEvent wake=new(false);
    volatile bool ending;
    Thread? worker;
    Status? last;
    static long Now=>Stopwatch.GetElapsedTime(0,Stopwatch.GetTimestamp()).Ticks/TimeSpan.TicksPerMillisecond;
    bool Busy=>pending!=null || capture!=null || run!=null || request!=null;

    public Popup(EventWaitHandle signal):this(signal,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RobAFK"),new RobRun()){}
    protected override bool ShowWithoutActivation=>checking || Busy || game is not RobRun || StartOneTrip||EndAt!=null;
    internal Popup(EventWaitHandle signal,string folder,IGame game,bool checking=false)
    {
        this.checking=checking;
        stackTimer.Tick+=(_,_)=>StackTick(Now);
        Disposed+=(_,_)=>{stackTimer.Dispose();priceOverlay?.Dispose();ReleaseVisuals();};
        tripFile=Path.Combine(folder,"last-trip.log");
        if(checking||game is not RobRun)Opacity=0;
        storage=new(folder);
        rooms=new Rooms(folder);
        vision=new(folder);
        this.game=game;
        this.signal=signal;
        lib=storage.Load();
        LoadVisuals(folder);
        worthFile=Path.Combine(folder,"net-worth.json");
        LoadWorth();
        pricesFile=Path.Combine(folder,"stack-prices.json");
        LoadPrices();
        keysFile=Path.Combine(folder,"keys.json");
        keyWatch=new(KeyBag.Load(keysFile));
        Text="RobAFK";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;
        ShowInTaskbar=false;TopMost=true;BackColor=Color.Black;
        AutoScaleMode=AutoScaleMode.None;
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        Bounds=new(area.Right-436,area.Top-35,408,area.Height);
        Region=new Region(Rectangle.Empty);
        DpiChanged+=(_,_)=>BeginInvoke(RefreshPanel);
        SetupPanel();
        Controls.Add(web);
        var menu=new ContextMenuStrip();
        menu.Items.Add("Open RobAFK",null,(_,_)=>Reveal());
        menu.Items.Add("Start / pause",null,(_,_)=>Shortcut(0));
        menu.Items.Add("Stop all",null,(_,_)=>Stop());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit",null,(_,_)=>{quitting=true;Close();});
        tray.Text=Text;tray.Icon=Icon;tray.ContextMenuStrip=menu;tray.Visible=!checking&&game is RobRun;
        tray.MouseClick+=(_,e)=>{if(e.Button==MouseButtons.Left)Toggle();};
        VisibleChanged+=(_,_)=>{if(ready&&!quitting)Post(new{type="visibility",visible=Visible});};
        Shown+=async (_,_)=>{
            try
            {
                Directory.CreateDirectory(folder);
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(folder,"WebView"));
                await web.EnsureCoreWebView2Async(env);
                var core=web.CoreWebView2;
                core.Settings.AreDevToolsEnabled=false;
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.AreBrowserAcceleratorKeysEnabled=false;
                core.Settings.IsZoomControlEnabled=false;
                core.Settings.IsStatusBarEnabled=false;
                core.Settings.IsWebMessageEnabled=true;
                core.NavigationStarting+=(_,e)=>{if(ready || e.Uri!="about:blank" && !e.Uri.StartsWith("data:text/html"))e.Cancel=true;};
                core.NewWindowRequested+=(_,e)=>e.Handled=true;
                core.WebMessageReceived+=(_,e)=>OnMessage(e.WebMessageAsJson);
                core.ProcessFailed+=(_,_)=>{Stop();MessageBox.Show("Please reopen RobAFK. The interface stopped responding.","RobAFK");quitting=true;Close();};
                using var winter=Assembly.GetExecutingAssembly().GetManifestResourceStream("RobAFK.Winter.jpg")!;
                byte[] background=new byte[checked((int)winter.Length)];
                winter.ReadExactly(background);
                using var archivo=Assembly.GetExecutingAssembly().GetManifestResourceStream("RobAFK.Archivo.woff2")!;
                byte[] font=new byte[checked((int)archivo.Length)];
                archivo.ReadExactly(font);
                var styles=Resource("Visuals.css")+Resource("NetWorth.css")+Resource("StackPrices.css")+Resource("Keys.css")+
                    Resource("Winter.css").Replace("/*SCENE*/",Convert.ToBase64String(background))
                        .Replace("/*CAP*/",Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Resource("Snowcap.svg"))))+
                    Resource("Blackout.css").Replace("/*ARCHIVO*/",Convert.ToBase64String(font));
                var script=Resource("Popup.js").Replace("/*WORTH_JS*/",Resource("NetWorth.js")+Resource("StackPrices.js")+Resource("Keys.js"))
                    .Replace("/*VISUALS_JS*/",Resource("Visuals.js")).Replace("/*WINTER_JS*/",Resource("Winter.js"))
                    .Replace("/*SNOW_JS*/",Resource("Snow.js")).Replace("/*MOTION_JS*/",Resource("Motion.js"));
                core.NavigateToString(Resource("Popup.html").Replace("/*VISUALS_CSS*/",styles).Replace("/*APP_JS*/",script));
            }catch(Exception e){if(!checking)MessageBox.Show(e.Message,"RobAFK could not open");quitting=true;Close();}
        };
        timer.Tick+=(_,_)=>{try{Poll();}catch(Exception ex){Stop();Error(ex.Message);}};
        worker=new Thread(Work){IsBackground=true,Name="Route playback"};
        worker.Start();
    }
    static string Resource(string name)
    {
        using var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("RobAFK."+name)!);
        return r.ReadToEnd();
    }
    void Post(object value)
    {
        if(ready&&!quitting)web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(value,Json));
    }
    void Error(string message){Post(new{type="error",message});if(!Visible)Reveal();}
    void Bind(int id)
    {
        if(game is not RobRun)return;
        if(bound.Contains(id))return;
        int f=lib.Keys[id];
        if(!Input.RegisterHotKey(Handle,100+id,0x4000,(uint)(111+f)))
            throw new InvalidOperationException($"F{f} is in use. Choose a different shortcut in Settings.");
        bound.Add(id);
    }
    void Free(params int[] ids)
    {
        foreach(int id in ids)if(bound.Remove(id))Input.UnregisterHotKey(Handle,100+id);
    }
    void BindIdle()
    {
        foreach(int id in new[]{0,4})try{Bind(id);}catch(Exception ex){Error(ex.Message);}
    }
    void Save(Library next)
    {
        next.Check();
        var old=lib;
        bool changed=!lib.Keys.SequenceEqual(next.Keys);
        try
        {
            if(changed)
            {
                Free(0,4);
                lib=next;
                for(int i=0;i<5;i++)Bind(i);
                Free(1,2,3);
            }
            storage.Save(next);
            lib=next;
            Post(new{type="saved",library=lib});
        }
        catch
        {
            if(changed){Free(0,1,2,3,4);lib=old;BindIdle();}
            throw;
        }
    }
    void OnMessage(string raw)
    {
        try
        {
            using var doc=JsonDocument.Parse(raw);
            var msg=doc.RootElement;
            var action=msg.GetProperty("action").GetString();
            if(checking && action!="hello")
            {
                if(action=="size" && ready && msg.GetProperty("height").GetInt32()>250)
                {
                    Environment.ExitCode=0;
                    quitting=true;
                    BeginInvoke(Close);
                }
                return;
            }
            switch(action)
            {
                case "hello":
                    if(ready)return;
                    ready=true;
                    var version=typeof(Popup).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
                    Post(new{type="init",version,sets=LootCollections.Sets,prices,unpriced,pricesWarning,worth,worthWarning,keyRooms=KeyRoom.All,keyArt=KeyRoom.Pictures(),bagKeys=KeyState(),visuals,visualWarning,library=lib,keys=Input.All,jumps=Input.Keys.Keys,refs=References(),rooms=rooms.All(),selected=rooms.SavedSelection});
                    if(!checking)
                    {
                        BindIdle();timer.Start();
                        if(EndAt!=null||StartOneTrip)
                        {
                            try{RoomAction(EndAt!=null?"pilot":"singleTrip",JsonSerializer.SerializeToElement(new{id=rooms.Selected}));}
                            catch{EndAt=NextAt=null;oneTrip=false;throw;}
                        }
                    }
                    break;
                case "size":
                    int height=msg.GetProperty("height").GetInt32();
                    SizeTo(height,msg.TryGetProperty("reach",out var reach)?reach.GetInt32():height);
                    break;
                case "hide":Dismiss();if(Busy)game.Activate();break;
                case "drag":BeginDrag();break;
                case "prices" when !Busy:ChangePrices(msg);break;
                case "worth" when !Busy:WorthAction(msg);break;
                case "scanKeys" when !Busy:ScanKeys(msg.GetProperty("on").GetBoolean());break;
                case "visualScene" when !Busy:
                    using(var image=typeof(Popup).Assembly.GetManifestResourceStream("RobAFK.VisualScene.jpg")!)
                    {
                        byte[] jpeg=new byte[checked((int)image.Length)];
                        image.ReadExactly(jpeg);
                        Post(new{type="visualScene",jpeg});
                    }
                    break;
                case "previewSight":PreviewSight(msg);break;
                case "visuals" when !Busy:SetVisuals(msg,true);break;
                case "visualPixels" when !Busy:SetVisuals(msg,false);break;
                case "save" when !Busy:Save(msg.GetProperty("library").Deserialize<Library>(Json)!);break;
                case "split" when !Busy:
                    Post(new{type="split",route=Checkpoints.Split(msg.GetProperty("route").Deserialize<Route>(Json)!)});break;
                case "calibrate" when !Busy:BeginCapture(msg);break;
                case "reference" when !Busy:SaveReference(msg);break;
                case "discardRef" when !Busy:ClearImages();break;
                case "diagnostics":ShowDiagnostics();break;
                case "learn" or "map" or "sample" or "pilot" or "singleTrip" or "roomSettings" or "selectRoom" or "clearProgress" or "forgetStart" or "confirmTable" or "resolveStorage" when !Busy:
                    RoomAction(action,msg);break;
                case "record" or "run" or "test" or "jump" when !Busy:
                    Start(action,msg.GetProperty("route").Deserialize<Route>(Json)!,msg.GetProperty("section").GetInt32());
                    break;
                case "next":Shortcut(1);break;
                case "finish":Shortcut(2);break;
                case "stop":Stop();break;
                case "pause":Pause(false);break;
                case "resume":Pause(true);break;
                case "resumeHarvested":Pause(true,msg.GetProperty("table").GetInt32());break;
                case "setStart":Pause(true,setStart:true);break;
            }
        }catch(Exception ex){Error(ex.Message);}
    }

    void Start(string kind,Route route,int section)
    {
        route.Validate();

        if(!game.Select())throw new InvalidOperationException("Open ROB RUN and stand at your starting position first.");
        if(section < -1 || section>=route.Parts.Length)throw new InvalidDataException();
        try
        {
            Bind(3);
            if(kind is "record" or "map"){Bind(1);Bind(2);}
            if(kind=="learn")Bind(2);
        }
        catch{Free(1,2,3);throw;}
        task=kind;tables=route.Parts.Length-1;
        from=section;
        marker=Math.Max(0,section);
        pending=route;last=null;cuts.Clear();arm=0;deadline=Now+30000;
        manualPosition=false;
        Post(new{type="started",kind,section=marker,until=EndAt?.LocalDateTime.ToString("HH:mm")});
        game.Activate();
    }
    bool GameFocused()=>game.Focused();
    void Poll()
    {
        if(EndAt!=null&&DateTimeOffset.Now>=EndAt){Stop("Overnight farming finished.");return;}
        if(signal.WaitOne(0))Reveal();
        VisualTick();
        long now=Now;
        WorthTick(now);
        KeyTick(now);
        if(!stackTimer.Enabled)StackTick(now);
        if(request!=null){CalibrationTick(now);return;}
        if(pending is { } r)
        {
            if(now>deadline){Stop("No game focus. Stand in position and try again.");return;}
            if(!GameFocused())
            {
                arm=0;
                Report(new("arming","Focus ROB RUN",(int)((deadline-now+999)/1000),0,false,""));
                return;
            }
            if(task is "record" or "learn" or "map" or "sample")
            {
                if(arm==0)arm=now+3000;
                if(now<arm){Report(new("arming","Recording starts in",(int)((arm-now+999)/1000),0,false,""));return;}

                if(task is "learn" or "map" or "sample"){
                    var prior=task=="map"&&rooms.Selected!=Guid.Empty?rooms.Map(rooms.Selected):null;
                    sampleScale=task=="sample"?new FrameScale(activeRoom!.References.ToDictionary(r=>r.Key)):null;
                    learner=new LearnRoom(r.Name,r.Deposit,vision,task=="map",prior);
                    capture=new Recorder(true){KeyPressed=learner.Press};
                }else capture=new Recorder(r.Motion);
                game.Record(Handle,capture);
                takeStart=segmentStart=now;
            }
            else
            {
                var room=task=="pilot"?activeRoom:null;
                var observer=r.Smart?.Enabled==true||r.Deposit&&r.AutoDeposit?new LiveVision(vision,game.Capture,room):null;
                // A resumed night's next harvest may fall beyond its stop time.
                // Keep checking the HUD for idle jumps but never start that lap.
                bool jumpsOnly=task=="jump" || (EndAt!=null && NextAt>=EndAt);
                var runner=new Runner(r,now,GameFocused,game.Send,room!=null?activeSettings!.Afk:lib.Afk||task=="jump",lib.Jump,task=="test"||oneTrip,jumpsOnly,observer,from,room,activeSettings,rooms,EndAt);
                protectedAreas=observer?.OverlayAreas();
                protectStorage=room!=null?activeSettings!.Deposit:r.Deposit;
                KeepRoomVisible();
                lock(gate)run=runner;
                wake.Set();
            }
            pending=null;
        }
        if(capture!=null)
        {
            if(learner!=null){
                if(!GameFocused()){Stop("Learning stopped because ROB RUN lost focus. No room was saved.");return;}
                if(now-takeStart>=300000){Stop("Learning stopped at five minutes. Try a shorter pass.");return;}
                if(learner.Due((int)(now-takeStart))){
                    using var frame=sampleScale==null?game.Capture():sampleScale.Normalize(game.Capture());
                    learner.Observe(frame,(int)(now-takeStart),capture.Walking);
                    if(learner.AutoFinish){FinishLearning();return;}
                }
                string guidance=learner.Count==0?"Learning room":learner.AtStart?"Start matched":"Return to finish";
                if(task=="sample"){
                    if(learner.SampleReady){FinishLearning();return;}
                    Report(new("learn",learner.Count>0?"Watching harvest":"Harvest one table",(int)((now-takeStart)/1000),0,false,
                        learner.Count>0?"Keep the camera still until this closes.":"Face a ready table. Pause, then harvest with E."));
                    return;
                }
                if(learner.WalkOnly&&!learner.CanFinish)guidance="Mapping room";
                Report(new("learn",guidance,(int)((now-takeStart)/1000),0,false,learner.Help(lib.Keys[1]),learner.TableCount));
                return;
            }
            if(!GameFocused() && !ContainsFocus){Finish("Focus changed. Review your partial recording.");return;}
            if(now-takeStart>=3600000){Finish("Recording stopped at one hour.");return;}
            Report(new("record","Recording",(int)((now-takeStart)/1000),0,false,""));
        }
        if(run!=null)
        {
            Status s;
            lock(gate)s=run.Read(now);
            StayAwake(EndAt!=null&&!s.Paused&&s.Phase!="done");
            if(s.Phase=="done"){
                string summary=s.DepositOnly?(s.Transferred==0?" No matching harvest bags found.":$" {s.Transferred} stacks moved."):
                    s.Guided?$" {s.Passed} harvested · {s.Failed} failures · {s.Transferred} stacks moved.":"";
                Stop(s.Message+summary);return;
            }
            if(s.Paused&&last?.Paused!=true){
                if(!Visible)Reveal();
                if(task=="pilot"&&s.Message.Length>0)tray.ShowBalloonTip(5000,"Autopilot paused",
                    s.Pilot?.CanSetStart==true?"Save your starting corner or try again at a table.":s.Message,ToolTipIcon.Warning);
            }
            Report(s);
        }
    }
    void Report(Status s)
    {
        if(last==s)return;
        if(EndAt!=null&&s.Jumps>(last?.Jumps??0))LogTrip($"Idle jump {s.Jumps} released.");
        if((oneTrip||EndAt!=null)&&(last?.Detail!=s.Detail||last?.Transferred!=s.Transferred||last?.Phase!=s.Phase||
            s.Phase=="waiting"&&s.Seconds%60==0))
            LogTrip($"{s.Detail} · {s.Passed} harvested · {s.Transferred} moved  {s.Message}"+
                (s.Phase=="waiting"?$"next {DateTime.Now.AddSeconds(s.Seconds):HH:mm:ss}":""));
        last=s;
        tray.Text="RobAFK · "+s.Detail;
        Post(new{type="status",status=s,section=marker});
    }
    [DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")]static extern uint timeEndPeriod(uint period);
    void Work()
    {
        bool high=false;
        while(!ending)
        {
            int wait=Timeout.Infinite;
            lock(gate)
            {
                if(run!=null)
                {
                    try{wait=run.Tick(Now);}
                    catch(Exception ex){run.Stop(ex.Message);wait=50;}
                }
                bool desired=run?.Precise==true;
                if(high!=desired)
                {
                    if(desired)timeBeginPeriod(1);else timeEndPeriod(1);
                    high=desired;
                }
            }
            wake.WaitOne(wait);
        }
        if(high)timeEndPeriod(1);
    }
    void Pause(bool? resume=null,int harvested=0,bool setStart=false)
    {
        lock(gate)
        {
            if(run==null)return;
            var isPaused=run.Read(Now).Paused;
            if(resume.HasValue && resume.Value!=isPaused)return;
            if(isPaused)
            {
                game.Activate();
                if(!GameFocused()){Error("Focus ROB RUN, then use the start shortcut to resume.");return;}
                run.Resume(Now,harvested,setStart);
            }
            else run.Pause(Now);
        }
        wake.Set();
    }
    int tables;
    internal void Shortcut(int id)
    {
        if(!ready)return;
        try{
            switch(id)
            {
                case 0:
                    if(run!=null)Pause();
                    else if(!Busy)Post(new{type="shortcut"});
                    break;
                case 1 when request!=null && pair:CaptureReference(true);break;
                case 1 when learner?.WalkOnly==true:
                    learner.MarkTable((int)(Now-takeStart));last=null;break;
                case 1 when capture!=null && from<0 && marker<tables:
                    long now=Now;
                    cuts.Add(capture.Cut((int)(now-segmentStart),true));
                    segmentStart=now;marker++;last=null;
                    game.Activate();break;
                case 2 when request!=null:CaptureReference();break;
                case 2 when capture!=null:Finish("");break;
                case 3:Stop();break;
                case 4:Toggle();break;
            }
        }catch(Exception ex){Stop();Error(ex.Message);}
    }
    void Finish(string message)
    {
        if(capture==null)return;
        if(learner!=null){FinishLearning();return;}
        cuts.Add(capture.Cut((int)(Now-segmentStart)));
        game.Record(0,null);capture=null;
        Free(1,2,3);tray.Text=Text;last=null;
        Post(new{type="take",parts=cuts,section=from,message});
        cuts.Clear();Reveal();
    }
    void Stop(string message="")
    {
        if(request!=null){CancelCalibration(message);return;}
        if(learner!=null){
            game.Record(0,null);capture=null;learner.Dispose();learner=null;
            message=message.Length>0?message:"Learning cancelled. No room was saved.";
        }
        if(capture!=null){Finish("Recording stopped. Review before saving.");return;}
        pending=null;
        lock(gate)
        {
            run?.Stop();
            if(EndAt!=null&&run!=null&&(message.Length==0||message=="Overnight farming finished."))
            {
                var totals=run.Read(Now);
                if(message.Length==0)message="Overnight farming stopped.";
                message+=$" This session had {totals.Passed} table harvests and {totals.Transferred} stacks moved.";
            }
            run=null;
        }
        wake.Set();
        Free(1,2,3);tray.Text=Text;last=null;
        RestoreCorner();
        LogTrip(message.Length>0?message:"Stopped.");oneTrip=false;EndAt=NextAt=null;StayAwake(false);
        if(task=="pilot")PostRooms();
        Post(new{type="stopped",message});
        if(message.Length>0&&!Visible)Reveal();
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x007E && ready)BeginInvoke(RefreshPanel); // WM_DISPLAYCHANGE
        if(m.Msg==0x0312){Shortcut((int)m.WParam-100);return;}
        if(m.Msg==0xff)
        {
            if(capture!=null && GameFocused())game.Read(m.LParam,capture,(int)(Now-segmentStart));
            else if((scrollListening||keyWheel)&&!Busy&&Input.IsWheel(m.LParam))
            {
                if(scrollListening&&Input.Focused(priceTarget))watch.Scroll(Now);
                if(keyWheel)keyWatch.Partial();
            }
        }
        if(m.Msg==0x218 && m.WParam==4 && Busy)Stop("Stopped before sleep.");
        base.WndProc(ref m);
    }
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if(!quitting && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Dismiss();return;}
        quitting=true;StopWatching();timer.Stop();
        ReleaseVisuals();
        StayAwake(false);
        if(capture!=null){game.Record(0,null);capture=null;}
        learner?.Dispose();
        lock(gate){run?.Stop();run=null;ending=true;}
        wake.Set();worker?.Join();
        Free(0,1,2,3,4);
        ClearImages();
        tray.Visible=false;tray.Dispose();wake.Dispose();timer.Dispose();
        base.OnFormClosing(e);
    }
}
