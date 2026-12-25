using OpenCvSharp;
using RobAFK;

internal static class RoomReplay
{
    [System.Runtime.InteropServices.DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint ms);
    [System.Runtime.InteropServices.DllImport("winmm.dll")]static extern uint timeEndPeriod(uint ms);
    // Build synthetic observations from the learned patches. Position advances
    // from the first emitted movement of each section, never from pilot state.
    internal static void Paste(Mat image,Reference reference)
    {
        using var patch=Cv2.ImDecode(Convert.FromBase64String(reference.Png),ImreadModes.Grayscale);
        using var target=new Mat(image,new Rect(reference.X,reference.Y,reference.W,reference.H));
        patch.CopyTo(target);
    }
    public static void BuiltIn(string folder,Action<bool,string> check,bool scaled=false)
    {
        var rooms=new Rooms(folder);
        var entry=rooms.All().Single();
        var map=rooms.Map(rooms.Selected);
        check(entry.BuiltIn&&entry.Id==map.Id&&entry.Settings.Limit==1&&entry.Tables==6&&entry.Storage&&
            rooms.Progress(map.Id)==new ResumePoint(0,false,0),"fresh room has six tables, one pass and no inherited progress");
        check(rooms.Corner(map.Id)!=null&&rooms.Obstacle(map.Id)!=null&&rooms.ExtraViews(map.Id).Count>0,
            "bundled room includes recovery views");
        var personal=map with{Id=Guid.NewGuid(),Route=map.Route with{Name="Personal"}};
        rooms.Save(personal);rooms.Mark(personal.Id,3,true);
        rooms.Configure(map.Id,entry.Settings with{Minutes=60});
        var reopened=new Rooms(folder);
        check(reopened.Selected==personal.Id&&reopened.All().Count==2&&reopened.Get(map.Id).Settings.Minutes==60&&
            reopened.Progress(personal.Id) is {Collected:3,Carrying:true}&&reopened.Progress(map.Id).Collected==0,
            "custom room selection and checkpoint survive separate built-in settings");

        var data=map.References.ToDictionary(r=>r.Key);
        var store=new Vision(folder);
        var grid=data["grid"];
        using var inventory=Mat.Zeros(grid.Height,grid.Width,MatType.CV_8UC1).ToMat();
        Paste(inventory,data["inventory"]);Paste(inventory,data["bagTitle"]);
        for(int i=0;i<11;i++)
        {
            var cell=BagLayout.Cell(grid,i);
            Paste(inventory,data["bag"] with{X=cell.X+10,Y=cell.Y+7});
        }
        var eyes=new LiveVision(store,()=>inventory.Clone(),map);
        check(eyes.Has("growMenu")&&eyes.Has("harvestReward")&&eyes.Layout().Mask==2047&&store.Load("harvest")==null,
            "standalone recognition with an empty local calibration folder");
        if(scaled)
        {
            Run(map,store,inventory,check,false,new(1280,720,1280,720));
            Run(map,store,inventory,check,false,new(3440,1440,2560,1440,true));
        }
        else
        {
            Run(map,store,inventory,check,true);
            Run(map,store,inventory,check,false);
        }
    }
    public static void Run(RoomMap map,Vision store,Mat inventory,Action<bool,string> check,bool growing,DisplayTests.Screen? screen=null)
    {
        var temp=Directory.CreateTempSubdirectory("RobAFK-room-replay-").FullName;
        var rooms=new Rooms(temp);
        rooms.Save(map);
        var data=map.References.ToDictionary(x=>x.Key);
        var hud=data["hud"];
        var grid=data["grid"];
        var bright=store.Load("harvest")??data["harvest"];
        var progress=store.Load("progress")??data["progress"];
        var paths=map.Route.Parts.Select(p=>SmartRun.Smooth(Timeline.Build(map.Route with{
            Parts=[p.TakeWhile(s=>s.Key!="E").ToArray()]}))).ToArray();
        var faces=new Dictionary<Landmark,Mat>();
        Mat Scene(Landmark pose)
        {
            if(!faces.TryGetValue(pose,out var small))
            {
                small=Mat.Zeros(225,400,MatType.CV_8UC1).ToMat();
                foreach(var patch in pose.Patches)Paste(small,patch);
                faces[pose]=small;
            }
            var frame=new Mat();
            Cv2.Resize(small,frame,new OpenCvSharp.Size(hud.Width,hud.Height),0,0,InterpolationFlags.Nearest);
            Paste(frame,hud);
            return frame;
        }
        using var storage=inventory.Clone();
        using var personal=inventory.Clone();
        Cv2.Rectangle(personal,new Rect(500,100,590,840),Scalar.All(32),-1);
        int arrived=-1,mask=0,opens=0,clicks=0;
        long now=0,motion=-1,harvest=-1;
        bool bag=false,open=false;
        var held=new HashSet<string>();
        var sync=new object();
        int target=-1;
        Mat Perceive()
        {
            if(screen==null)return PerceiveOriginal();
            lock(sync)
            {
                using var original=PerceiveOriginal();
                return screen.Render(original,open);
            }
        }
        Mat PerceiveOriginal()
        {
            lock(sync)
            {
                long time=Interlocked.Read(ref now);
                if(open)return storage.Clone();
                if(bag)return personal.Clone();
                if(motion>=0)
                {
                    int leg=arrived+1;
                    long elapsed=time-motion;
                    if(elapsed<paths[leg].Events[^1].At+35)
                    {
                        var view=map.Legs[leg].Waypoints.MinBy(p=>Math.Abs(p.At-elapsed))?.View;
                        return Scene(view??map.Start);
                    }
                    arrived++;motion=-1;
                }
                if(arrived<0||arrived==map.Legs.Length-1)return Scene(map.Start);
                var frame=Scene(map.Legs[arrived].End);
                if(arrived==map.Route.Tables)Paste(frame,data["container"]);
                else if(harvest>=0&&time-harvest<5100)
                {
                    Paste(frame,progress);
                    Cv2.Rectangle(frame,new Rect(860,895,(int)Math.Clamp((time-harvest)/25,1,200),5),Scalar.All(234),-1);
                }
                else
                {
                    if(harvest>=0){mask|=1<<arrived;harvest=-1;}
                    if(data.TryGetValue("growMenu",out var heading))
                    {
                        Paste(frame,heading);
                        foreach(int y in new[]{649,684})
                            Cv2.Rectangle(frame,new Rect(1024,y-1,190,3),Scalar.White,-1);
                    }
                    Paste(frame,growing||(mask&(1<<arrived))!=0?data.GetValueOrDefault("otherHarvest",data["harvest"]):bright);
                }
                return frame;
            }
        }
        void Send(Stroke e)
        {
            lock(sync)
            {
                if(e.Key=="Cursor")return;
                if(e.Key=="VerifyCursor")
                {
                    target=Enumerable.Range(0,54).Single(i=>screen?.Inside(BagLayout.Cell(grid,i),e.X,e.Y)
                        ??BagLayout.Cell(grid,i).Contains(e.X,e.Y));
                    if(target>=11)throw new Exception("Non-harvest slot targeted");
                    return;
                }
                if(e.Key!="Move")
                {
                    if(!e.Down){held.Remove(e.Key);return;}
                    if(!held.Add(e.Key))throw new Exception("Duplicate press "+e.Key);
                }
                switch(e.Key)
                {
                    case "W":case "A":case "S":case "D":case "Move":
                        if(harvest>=0||open||bag)throw new Exception("Movement during interaction");
                        if(motion<0)
                        {
                            int leg=arrived+1;
                            motion=now-paths[leg].Events[0].At;
                        }
                        break;
                    case "E":
                        if(motion>=0||arrived<0||growing||harvest>=0||open||bag||(mask&(1<<arrived))!=0)
                            throw new Exception("Unexpected E at "+arrived);
                        if(arrived==map.Route.Tables){open=true;opens++;}
                        else harvest=now;
                        break;
                    case "Tab":
                        if(open)open=false;
                        else bag=!bag;
                        break;
                    case "Left click":
                        if(!open||!held.Contains("Ctrl")||target<0)throw new Exception("Invalid click");
                        using(var cell=new Mat(storage,BagLayout.Cell(grid,target)))cell.SetTo(Scalar.All(44));
                        target=-1;clicks++;
                        break;
                }
            }
        }
        var camera=new LiveVision(store,Perceive,map);
        var route=map.Route with{Smart=new(true,0,0,0,false)};
        var pilot=new Runner(route,0,()=>true,Send,true,"Space",once:true,vision:camera,room:map with{Route=route},
            settings:new PilotSettings(),rooms:rooms);
        string prior="";
        var state=pilot.Read(0);
        timeBeginPeriod(1);
        try
        {
            for(;now<140000&&!state.Paused&&state.Phase!="done";Interlocked.Add(ref now,10))
            {
                pilot.Tick(now);
                state=pilot.Read(now);
                if(prior!=state.Detail)
                {
                    prior=state.Detail;Console.WriteLine($"{now} {prior}");
                }
                Thread.Sleep(1);
            }
            if(state.Phase!="done")throw new Exception($"Replay stopped at {arrived}, {state.Message} at {now}");
            check(arrived==map.Legs.Length-1&&held.Count==0&&!open&&!bag&&motion<0,"return to the starting view with every control released");
            check(growing?state.Completed==0&&mask==0&&opens==0&&clicks==0&&state.Message.Contains("No recheck"):
                state.Completed==1&&mask==63&&opens==1&&clicks==11&&state.Passed==6&&state.Transferred==11,
                growing?"six growing tables deferred without interaction":"six harvests, one storage visit, eleven verified transfers");
        }
        finally
        {
            pilot.Stop();timeEndPeriod(1);
            lock(sync)foreach(var face in faces.Values)face.Dispose();
        }
    }
}
