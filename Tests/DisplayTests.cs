using OpenCvSharp;
using RobAFK;
using static RoomReplay;

internal static class DisplayTests
{
    // Project known game scenes onto a test display independently of the
    // production mapper. Some layouts align storage with the right edge.
    internal record Screen(int Width,int Height,int W,int H,bool Right=false,bool Bottom=false)
    {
        int Left(bool open)=>Right&&open?Width-W:(Width-W)/2;
        public Mat Render(Mat input,bool open)
        {
            var image=Mat.Zeros(Height,Width,MatType.CV_8UC1).ToMat();
            using var area=new Mat(image,new Rect(Left(open),(Height-H)/2,W,H));
            Cv2.Resize(input,area,area.Size(),0,0,W<input.Width?InterpolationFlags.Area:InterpolationFlags.Linear);
            if(Bottom&&!open)
            {
                int strip=H/4;
                using var from=new Mat(area,new Rect(0,H-strip,W,strip));
                using var temp=from.Clone();
                from.SetTo(Scalar.Black);
                using var to=new Mat(image,new Rect(Left(false),Height-strip,W,strip));
                temp.CopyTo(to);
            }
            return image;
        }
        public bool Inside(Rect slot,int x,int y)
        {
            double px=(x-Left(true)+.5)*1920/W,py=(y-(Height-H)/2+.5)*1080/H;
            return px>slot.X+10&&px<slot.Right-10&&py>slot.Y+10&&py<slot.Bottom-10;
        }
    }

    public static void Run(string dir,Action<bool,string> check,string? saved)
    {
        var map=BuiltInRoom.Default.Map;
        var refs=map.References.ToDictionary(r=>r.Key);
        using var hit=Mat.Zeros(1080,1920,MatType.CV_8UC1).ToMat();
        using var bag=hit.Clone();
        using var box=hit.Clone();
        using var bar=hit.Clone();
        foreach(var key in new[]{"hud","harvest","growMenu"})Paste(hit,refs[key]);
        foreach(int y in new[]{649,684})Cv2.Rectangle(hit,new Rect(1024,y-1,190,3),Scalar.White,-1);
        Paste(box,refs["container"]);Paste(box,refs["hud"]);
        Paste(bar,refs["progress"]);Paste(bar,refs["hud"]);
        Cv2.Rectangle(bar,new Rect(860,895,100,5),Scalar.White,-1);
        Paste(bag,refs["inventory"]);Paste(bag,refs["bagTitle"]);
        var grid=refs["grid"];
        for(int i=0;i<11;i++)
        {
            var cell=BagLayout.Cell(grid,i);
            Paste(bag,refs["bag"] with{X=cell.X+10,Y=cell.Y+7});
        }
        if(saved!=null)
        {
            void Load(string file,Mat into)
            {
                using var image=Cv2.ImRead(Path.Combine(saved,file),ImreadModes.Grayscale);
                if(image.Empty())throw new Exception(file);
                image.CopyTo(into);
            }
            Load("Vision/Failures/20261225-041811-129.png",hit);
            Load("ReferenceSetup/inventory.png",bag);
            Load("ReferenceSetup/container.png",box);
        }
        Screen[] cases=[new(1280,720,1280,720),new(1366,768,1366,768),new(1600,900,1600,900),
            new(1920,1080,1920,1080),new(2560,1440,2560,1440),new(3840,2160,3840,2160),
            new(1920,1200,1920,1080),new(1920,1200,1920,1080,Bottom:true),
            new(1280,960,1280,720),new(2560,1080,1920,1080),
            new(3440,1440,2560,1440,true),new(2560,1080,2560,1080),new(5120,1440,2560,1440,true)];
        bool all=true;
        foreach(var display in cases)
        {
            var source=hit;
            var eyes=new LiveVision(new Vision(dir),()=>display.Render(source,source==bag),map);
            using var frame=eyes.Frame();
            var hud=eyes.Check(frame,"hud");
            var prompt=eyes.Check(frame,"harvest");
            bool ready=eyes.SelectedTable(frame,prompt)&&prompt.Found;
            source=bar;
            using var progress=eyes.Frame();
            var label=eyes.Check(progress,"progress");
            int fill=HarvestVisual.Fill(progress);
            source=box;
            using var cabinet=eyes.Frame();
            var open=eyes.Check(cabinet,"container");
            source=bag;
            using var inventory=eyes.Frame();
            bool menu=eyes.StorageOpen(inventory);
            var layout=menu?eyes.Layout():null;
            bool ok=ready&&hud.Found&&label.Found&&fill is >=47 and <=53&&open.Found&&layout?.Mask==2047;
            if(ok)
            {
                for(int i=0;i<11;i++)
                {
                    var p=layout!.Centers[i];
                    var move=eyes.Project(new(0,"Cursor",true,p.X,p.Y));
                    var verify=eyes.Project(new(0,"VerifyCursor",true,p.X,p.Y));
                    ok&=display.Inside(BagLayout.Cell(grid,i),move.X,move.Y)&&verify.X==move.X&&verify.Y==move.Y;
                }
            }
            source=hit;
            using var back=eyes.Frame();
            ok&=eyes.Check(back,"hud").Found;
            Console.WriteLine($"{display.Width}x{display.Height} view {display.W}x{display.H} right={display.Right} ok={ok} HUD {hud.Score:F3} Harvest {prompt.Score:F3} ready {ready} progress {label.Score:F3} fill {fill} Open {open.Score:F3} found {open.Found} bag {layout?.Mask}");
            all&=ok;
        }
        check(all,"gameplay, prompt selection, progress, deposit slots and return across display layouts");
        var scale=new FrameScale(refs);
        using var original=scale.Normalize(hit.Clone());
        bool stopped=false;
        try{using var resized=scale.Normalize(cases[0].Render(hit,false));}
        catch(InvalidOperationException){stopped=true;}
        check(stopped,"mid-session resize stops recognition");
        bool walkStopped=false;
        try{using var resized=scale.Snapshot().Normalize(cases[1].Render(hit,false));}
        catch(InvalidOperationException){walkStopped=true;}
        check(walkStopped,"background walking checks retain the original client size");
        var work=new Rectangle(0,0,1280,720);
        var popup=new Rectangle(851,472,408,214);
        var moved=Popup.ClearPosition(popup,work,work,[grid],true);
        check(!new Rectangle(moved,popup.Size).IntersectsWith(new Rectangle(744,128,303,455)),
            "scaled popup avoids the inventory");
        CheckStart(dir,map,check);
    }

    static void CheckStart(string folder,RoomMap map,Action<bool,string> check)
    {
        var rooms=new Rooms(folder);
        var hud=map.References.Single(r=>r.Key=="hud");
        using var pattern=new Mat(225,400,MatType.CV_8UC1);
        Cv2.Randu(pattern,10,125);
        using var wall=new Mat();
        Cv2.Resize(pattern,wall,new OpenCvSharp.Size(1920,1080),0,0,InterpolationFlags.Nearest);
        Paste(wall,hud);
        using var prompt=wall.Clone();
        Paste(prompt,map.References.Single(r=>r.Key=="harvest"));
        var route=map.Route with{Delay=0,Smart=new(true,0,0,0,false)};
        var screen=new Screen(1280,720,1280,720);
        var source=wall;
        var inputs=new List<Stroke>();
        Runner NewRun()=>new(route,0,()=>true,inputs.Add,false,"Space",
            vision:new LiveVision(new Vision(folder),()=>screen.Render(source,false),map),
            room:map with{Route=route},settings:new(),rooms:rooms);
        foreach(bool block in new[]{true,false})
        {
            source=wall;
            var runner=NewRun();
            for(int t=0;t<=6000;t+=125)runner.Tick(t);
            check(runner.Read(6000) is {Paused:true,Pilot.CanSetStart:true}&&inputs.Count==0,
                "unknown corner offers local setup without moving");
            runner.Resume(6000,setStart:true);
            if(block)source=prompt;
            for(int t=6125;t<=13000&&!runner.Read(t).Detail.Contains("navigating");t+=125)runner.Tick(t);
            var state=runner.Read(13000);
            check(block?state.Paused&&rooms.LocalStart(map.Id)==null:
                state.Detail.Contains("navigating")&&rooms.LocalStart(map.Id)!=null,
                block?"visible interaction prevents saving a corner":"three consistent checks save the PC-specific starting corner");
            runner.Stop();
        }
        var reopened=NewRun();
        for(int t=0;t<=500&&!reopened.Read(t).Detail.Contains("navigating");t+=125)reopened.Tick(t);
        check(reopened.Read(500).Detail.Contains("navigating")&&rooms.All().Single().LocalStart,
            "fresh run recognizes the saved local start");
        reopened.Stop();
        rooms.ForgetStart(map.Id);
        check(rooms.LocalStart(map.Id)==null&&rooms.Map(map.Id)==map,"reset keeps the built-in route intact");
        // A slightly different PC shows only two reliable wall patches and
        // the target heading. This is insufficient for a direct Home match.
        foreach(var p in map.Start.Patches.Take(2))Paste(pattern,p);
        Cv2.Resize(pattern,wall,wall.Size(),0,0,InterpolationFlags.Nearest);
        Paste(wall,hud);
        var noHeading=NewRun();
        for(int t=0;t<=2000;t+=125)noHeading.Tick(t);
        check(noHeading.Read(2000).Paused&&rooms.LocalStart(map.Id)==null&&inputs.Count==0,
            "two wall patches without the compass cannot start an unfamiliar route");
        noHeading.Stop();
        var compass=BuiltInRoom.Default.Corner;
        Paste(wall,compass.Compass with{X=compass.Compass.X+compass.CompassShift});
        var first=NewRun();
        for(int t=0;t<=2400&&!first.Read(t).Detail.Contains("navigating");t+=125)first.Tick(t);
        check(first.Read(2400).Detail.Contains("navigating")&&rooms.LocalStart(map.Id)!=null&&inputs.Count==0,
            "matching wall and compass save a stable first corner without a separate setup action");
        first.Stop();
        var remembered=rooms.LocalStart(map.Id);
        source=prompt;
        var wrongView=NewRun();
        wrongView.Tick(0);
        check(wrongView.Read(0).Paused&&rooms.LocalStart(map.Id)!.Patches.SequenceEqual(remembered!.Patches)&&inputs.Count==0,
            "fresh start at a prompt pauses and keeps the saved corner");
        wrongView.Stop();
        rooms.Mark(map.Id,1,true,null,2);
        var interrupted=NewRun();
        interrupted.Tick(0);
        check(!interrupted.Read(0).Paused&&interrupted.Read(0).Pilot is {Collected:1,Carrying:true,PendingTable:2}&&
            inputs.Count==0,"unfinished trips retain their checkpoint and use normal recovery");
        interrupted.Stop();
    }
}
