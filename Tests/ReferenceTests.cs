using RobAFK;
using OpenCvSharp;
using System.Numerics;

// Replays use recorded frames and temporary checkpoints. The separate
// --read-position diagnostic looks at the focused game without sending inputs.
internal static class ReferenceTests
{
    public static void Position(string root)
    {
        var source=new Rooms(root);
        var map=source.Map(source.Selected);
        var game=new RobRun();
        if(!game.Select()||!game.Focused())throw new InvalidOperationException("Game is not focused.");
        var eyes=new LiveVision(new Vision(root),game.Capture,map);
        for(int i=0;i<3;i++)
        {
            using var frame=eyes.Frame();
            if(eyes.StorageOpen(frame))
            {
                var seen=eyes.Layout();
                Console.WriteLine($"Inventory {seen.Mask}, empty {seen.Empty}, {BitOperations.PopCount(seen.Mask)} recognized");
                var grid=eyes.Template("grid");
                var bag=eyes.Template("bag");
                var scores=Enumerable.Range(0,18).Select(n=>{
                    var cell=BagLayout.Cell(grid,n);
                    return Vision.Find(frame,bag with{X=cell.X+10,Y=cell.Y+7,Margin=8}).Score.ToString("F3");
                });
                Console.WriteLine(string.Join(" ",scores));
                continue;
            }
            using var thumb=Landmark.Thumbnail(frame);
            var home=map.Start.Home(thumb);
            if(i==0&&source.Obstacle(map.Id) is {} obstacle)
                Console.WriteLine($"Obstacle {obstacle.Matches(frame)} pot {Vision.Find(frame,obstacle.Pot with{Margin=140})} wall {Vision.Find(frame,obstacle.Wall with{Margin=140})}");
            if(i==0&&eyes.Has("furniture"))
            {
                Console.WriteLine($"Storage {map.Legs[map.Route.Tables].End.Locate(thumb)}. Cabinet {StorageSearch.Locate(frame,eyes.Template("furniture"))}");
                Console.WriteLine($"Texture {Vision.Find(frame,eyes.Template("furniture") with{Margin=160})}");
            }
            if(i==0)Console.WriteLine("Home patches "+string.Join(" ",map.Start.Patches.Select(p=>{
                var hit=Vision.Find(thumb,p);return $"{hit.Score:F2}({hit.Dx},{hit.Dy})";})));
            var harvest=eyes.Check(frame,"harvest");
            var selected=eyes.SelectedTable(frame,harvest);
            var tables=map.Legs.Take(map.Route.Tables).Select((leg,num)=>
                (num,fit:leg.End.Locate(thumb,selectedTable:selected))).OrderByDescending(p=>p.fit.Score).ToArray();
            Console.WriteLine($"Home {home.Aligned} {home.Score:F3} votes {home.Votes} shift {home.X},{home.Y}. HUD {eyes.Check(frame,"hud").Found} menu {eyes.StorageOpen(frame)} harvest {harvest.Found} dim {harvest.Dim} table {tables[0].num+1} {tables[0].fit.Score:F3} second {tables[1].fit.Score:F3}");
            Thread.Sleep(150);
        }
    }
    public static void Inspect(string root,string framePath,string temp,Action<bool,string> check)
    {
        var source=new Rooms(root);
        var map=source.Map(source.Selected);
        using var frame=Cv2.ImRead(framePath,ImreadModes.Grayscale);
        using var thumb=Landmark.Thumbnail(frame);
        var eyes=new LiveVision(new Vision(root),()=>frame.Clone(),map);
        var selected=eyes.SelectedTable(frame,eyes.Check(frame,"harvest"));
        Console.WriteLine($"Selected {selected} {eyes.Check(frame,"growMenu")}");
        Console.WriteLine($"hud {eyes.Check(frame,"hud")} harvest {eyes.Check(frame,"harvest")}");
        Console.WriteLine($"start {map.Start.Locate(thumb)}");
        for(int i=0;i<map.Route.Tables;i++)
        {
            var leg=map.Legs[i];
            Console.WriteLine($"Table {i+1} {leg.End.Locate(thumb,selectedTable:selected)} last {leg.Waypoints.LastOrDefault()?.View.Locate(thumb)}");
            Console.WriteLine(string.Join(" ",leg.End.Patches.Select(p=>{var h=Vision.Find(thumb,p);return $"{h.Score:F2}({h.Dx},{h.Dy})";})));
            Console.WriteLine("approach "+string.Join(" ",leg.Waypoints.Select(w=>{var h=w.View.Locate(thumb);return $"{w.At}ms={h.Score:F2}({h.Votes})";})));
        }
        var rooms=new Rooms(temp);rooms.Save(map);
        var actions=new List<Stroke>();
        var pilot=new Autopilot(map with{Route=map.Route with{Smart=new(true,0,0,0,false)}},new(),rooms,eyes,actions.Add);
        pilot.Start(0);
        if(Path.GetFileName(framePath)=="20261225-070758-997.png")
        {
            for(int at=0;at<=1600&&pilot.Problem==""&&pilot.Progress?.Growing==0;at+=110)pilot.Tick(at);
            check(pilot.Progress?.Growing==2&&actions.Count==0,"recognizes deferred Table 2 by approach and departure without pressing E");
            pilot.CancelSample();return;
        }
        for(int at=0;at<=5500&&actions.Count==0&&pilot.Problem=="";at+=10)pilot.Tick(at);
        Console.WriteLine($"First input {actions.FirstOrDefault()} at {pilot.Detail} {pilot.Problem}");
        int expected=Path.GetFileName(framePath)=="20261225-060648-151.png"?4:1;
        check(selected&&pilot.Progress?.Active==expected&&actions is [{Key:"E",Down:true}],
            $"recognizes the saved Table {expected} failure and requests E without repositioning");
        pilot.CancelSample();

        // Isolate the menu decision from navigation. Deliberately give the
        // controller an exact landmark match even in the negative examples.
        var precise=map.Legs.ToArray();
        precise[0]=precise[0] with{End=Landmark.Learn(thumb)};
        var exact=map with{Legs=precise,Route=map.Route with{Smart=new(true,0,0,0,false)}};
        void ExpectNoAction(Mat image,RoomMap profile,string why)
        {
            var local=new Rooms(Directory.CreateTempSubdirectory("RobAFK-no-input-").FullName);
            local.Save(profile);
            var camera=new LiveVision(new Vision(root),()=>image.Clone(),profile);
            var inputs=new List<Stroke>();
            var test=new Autopilot(profile,new(),local,camera,inputs.Add);
            test.Start(0);
            for(int t=0;t<=5500&&test.Problem==""&&inputs.Count==0;t+=110)test.Tick(t);
            test.CancelSample();
            check(inputs.Count==0&&test.Problem!=""&&local.Progress(profile.Id).PendingTable==0,why);
        }
        var twins=precise.ToArray();twins[1]=twins[1] with{End=precise[0].End};
        ExpectNoAction(frame,exact with{Legs=twins},"two indistinguishable tables cannot authorize a harvest");
        using var other=frame.Clone();
        Cv2.Rectangle(other,new Rect(1024,647,190,5),Scalar.All(24),-1);
        Cv2.Rectangle(other,new Rect(1024,682,190,6),Scalar.All(24),-1);
        Cv2.Rectangle(other,new Rect(1027,686,182,37),Scalar.All(220),2);
        check(eyes.Check(other,"harvest").Score>.9,"unselected Harvest lettering is still a close visual match");
        ExpectNoAction(other,exact,"selected Open row blocks E even at the exact mapped position");
        using var hidden=frame.Clone();
        Cv2.Rectangle(hidden,new Rect(1036,606,110,30),Scalar.All(28),-1);
        ExpectNoAction(hidden,exact,"a covered table heading cannot authorize E");
    }
    internal static void CheckCorner(string root,string temp,Action<bool,string> check)
    {
        var source=new Rooms(root);
        var map=source.Map(source.Selected);
        var dir=Path.Combine(root,"Vision","Failures");
        string sidePath=Path.Combine(dir,"20261225-114502-972.png");
        using var side=Cv2.ImRead(sidePath,ImreadModes.Grayscale);
        var marker=source.Corner(map.Id)??new CornerApproach(
            Vision.Make(side,"compass",new Rect(846,44,97,35),10,.88),
            Vision.Make(side,"post",new Rect(562,66,125,180),48,.78),
            Vision.Make(side,"cabinet",new Rect(1270,516,230,175),45,.83),-450,45,-400);
        check(marker.Matches(side)&&!marker.Matches(side,true),"wall approach requires the observed heading");
        foreach(string file in Directory.EnumerateFiles(dir,"*.png"))
        {
            if(file==sidePath)continue;
            using var other=Cv2.ImRead(file,ImreadModes.Grayscale);
            if(marker.Matches(other))throw new Exception("Unexpected corner match "+file);
        }
        check(true,"other saved failure views rejected by wall recovery");
        using var turned=side.Clone();
        using(var from=new Mat(side,new Rect(0,0,side.Width-45,side.Height)))
        using(var to=new Mat(turned,new Rect(45,0,side.Width-45,side.Height)))from.CopyTo(to);
        using var small=Mat.Zeros(225,400,MatType.CV_8UC1).ToMat();
        foreach(var patch in map.Start.Patches)Paste(small,patch);
        using var home=new Mat();
        Cv2.Resize(small,home,side.Size(),0,0,InterpolationFlags.Nearest);
        foreach(var screen in new[]{home,turned})Paste(screen,map.References.First(r=>r.Key=="hud"));
        var room=new Rooms(temp);
        room.Save(map);room.SaveCorner(map.Id,marker);
        int all=(1<<map.Route.Tables)-1;
        foreach(bool moves in new[]{false,true})
        {
            room.Mark(map.Id,all,false);
            int turn=0,steps=0;
            bool released=false;
            var scene=side;
            var camera=new LiveVision(new Vision(temp),()=>scene.Clone(),map);
            void Send(Stroke s)
            {
                if(s.Key=="Move"){turn+=s.X;if(moves&&turn==marker.Turn)scene=turned;}
                else if(s.Key=="A"&&s.Down)steps++;
                else if(s.Key=="A"&&!s.Down){released=true;scene=home;}
                else throw new Exception("Unexpected input "+s);
            }
            var run=new Autopilot(map,new(),room,camera,Send);
            run.Start(0);
            for(int t=0;t<8000&&!run.Done&&run.Problem=="";t+=10)run.Tick(t);
            run.CancelSample();
            Console.WriteLine($"Corner test {turn} {steps} {run.Detail} {run.Problem}");
            check(turn==marker.Turn&&(moves
                ?run.Done&&released&&steps==1&&room.Progress(map.Id).Collected==0
                :run.Problem.Length>0&&steps==0&&room.Progress(map.Id).Collected==all),
                moves?"confirmed turn and one sidestep still require the original home view":"frozen compass blocks movement and preserves the checkpoint");
        }
    }
    static void Paste(Mat frame,Reference r)
    {
        using var patch=Cv2.ImDecode(Convert.FromBase64String(r.Png),ImreadModes.Grayscale);
        using var region=new Mat(frame,new Rect(r.X,r.Y,r.W,r.H));
        patch.CopyTo(region);
    }
    public static void Run(string root,string temp,Action<bool,string> check)
    {
        var store=new Vision(root);
        var source=new Rooms(root);
        var map=source.Map(source.Selected);
        var scratch=new Rooms(temp);
        var dim=map.References.FirstOrDefault(r=>r.Key=="otherHarvest")??map.References.First(r=>r.Key=="harvest");
        var untrained=map with{References=map.References.Where(r=>r.Key is not ("harvest" or "otherHarvest" or "progress"))
            .Append(dim with{Key="harvest"}).ToArray()};
        scratch.Save(untrained);
        var saved=Path.Combine(root,"ReferenceSetup");
        using var opened=Cv2.ImRead(Path.Combine(saved,"inventory.png"),ImreadModes.Grayscale);
        using var closed=Cv2.ImRead(Path.Combine(saved,"container.png"),ImreadModes.Grayscale);
        using var scene=opened.Clone();
        bool inStorage=true,covered=false;
        string bannerPath=Path.Combine(root,"Vision","Failures","20261225-114350-176.png");
        using var announcement=File.Exists(bannerPath)?Cv2.ImRead(bannerPath,ImreadModes.Grayscale):null;
        Mat View()=>(covered?announcement!:inStorage?scene:closed).Clone();
        var eyes=new LiveVision(store,View,map);
        var macro=new LiveVision(store,View);
        check(eyes.StorageOpen(opened)&&!eyes.StorageOpen(closed)&&macro.StorageOpen(opened)&&macro.TracksSlots,
            "both controllers recognize the matching storage and Bag headings");
        var grid=eyes.Template("grid");
        var layout=eyes.Layout();
        Console.WriteLine($"Saved bag contains {BitOperations.PopCount(layout.Mask)} matches and {BitOperations.PopCount(layout.Empty)} empty slots");
        check(layout.Mask==2047UL&&macro.Layout().Mask==layout.Mask&&BitOperations.PopCount(layout.Empty)==32,
            "find exactly 11 player stacks and 32 empty slots, excluding equipment, other items and storage");
        check(eyes.Check(closed,"hud").Found&&eyes.Check(closed,"container").Found&&!eyes.Check(opened,"container").Found,
            "closed nightstand offers Open, open nightstand does not");
        if(announcement!=null)
            check(LiveVision.InventoryBanner(announcement)&&!LiveVision.InventoryBanner(opened),
                "server announcement obscures the top row of the bag");
        void Deposit(bool tracked,bool obstructed)
        {
            opened.CopyTo(scene);inStorage=false;
            bool ctrl=false;
            int now=0,modifierAt=0,mouseUp=0;
            int blockedUntil=0,interruptions=0;
            bool simulateBanner=tracked&&!obstructed&&announcement!=null;
            int slot=-1,opens=0,closes=0;
            var clicks=new List<int>();
            void Emit(Stroke e)
            {
                switch(e.Key)
                {
                    case "E" when e.Down:opens++;inStorage=true;break;
                    case "Tab" when e.Down:closes++;inStorage=false;break;
                    case "Ctrl":
                        if(simulateBanner&&e.Down&&interruptions==0){interruptions++;blockedUntil=now+5800;}
                        if(!e.Down&&now-mouseUp<100)throw new Exception("Ctrl released before the game could process mouse-up");
                        ctrl=e.Down;modifierAt=now;break;
                    case "VerifyCursor":
                        slot=Array.FindIndex(layout.Centers,p=>p.X==e.X&&p.Y==e.Y);
                        if(!inStorage||slot<0||slot>=11)throw new Exception("Off-target cursor");
                        break;
                    case "Left click" when e.Down:
                        if(covered||!ctrl||now-modifierAt<100||!inStorage||slot<0||clicks.Contains(slot))throw new Exception("Unexpected transfer");
                        clicks.Add(slot);
                        using(var cell=new Mat(scene,BagLayout.Cell(grid,slot)))
                        {
                            cell.SetTo(Scalar.All(44));
                            if(obstructed)Cv2.Line(cell,new OpenCvSharp.Point(10,10),new OpenCvSharp.Point(65,65),Scalar.White,8);
                        }
                        break;
                    case "Left click":mouseUp=now;break;
                }
            }
            var route=map.Route with{Smart=new(true,3,0,0,false)};
            var run=new SmartRun(route,tracked?eyes:macro,Emit,route.Tables,allowEmpty:!tracked)
            {
                PersistentTransfers=tracked?new TransferLog(null,s=>scratch.Mark(map.Id,1,true,s)):null
            };
            run.Start(0);
            for(;now<95000&&!run.Done&&run.Problem=="";now+=10)
            {
                if(simulateBanner&&run.Transferred==1&&interruptions==1){interruptions++;blockedUntil=now+6500;}
                covered=now<blockedUntil;
                run.Tick(now);
                if(covered&&now-modifierAt>165&&ctrl)throw new Exception("Held Ctrl while banner covered inventory");
            }
            covered=false;
            if(simulateBanner)check(interruptions==2&&run.Done&&clicks.Count==11,
                "server banners before a click and after a transfer wait safely and resume without duplicates");
            Console.WriteLine($"Simulated deposit, clicks {clicks.Count}, verified {run.Transferred}, message {run.Problem}");
            if(obstructed)
                check(clicks.Count==1&&run.Transferred==0&&run.Problem.Length>0&&!ctrl&&closes==0,
                    "covered slot pauses without another click or a false transfer");
            else
                check(run.Done&&!ctrl&&opens==1&&closes==1&&run.Transferred==11&&clicks.SequenceEqual(Enumerable.Range(0,11).Reverse()),
                    (tracked?"Autopilot":"Macro")+" simulated open, 11 distinct transfers and close using saved images");
        }
        Deposit(true,false);Deposit(false,false);Deposit(true,true);
        var action=store.Load("harvest")!;
        var progress=store.Load("progress")!;
        using var before=Mat.Zeros(action.Height,action.Width,MatType.CV_8UC1).ToMat();
        Paste(before,eyes.Template("hud"));Paste(before,action);
        using var during=Mat.Zeros(action.Height,action.Width,MatType.CV_8UC1).ToMat();
        Paste(during,eyes.Template("hud"));Paste(during,progress);
        using var after=Mat.Zeros(action.Height,action.Width,MatType.CV_8UC1).ToMat();
        Paste(after,eyes.Template("hud"));Paste(after,dim);
        var current=before;
        var camera=new LiveVision(store,()=>current.Clone(),untrained);
        var hit=camera.Check(before,"harvest");
        check(hit.Found&&camera.Check(after,"harvest").Dim&&HarvestVisual.Fill(during)==6,
            "saved bright and dim prompts distinguished, real fill prefix measured");
        int releases=0;
        bool finished=false;
        using(var watch=new RoomHarvest(before,hit,camera,0,150))
        {
            for(int now=0;now<8000&&!finished;now+=30)
            {
                current=now<250?before:now<5100?during:after;
                if(now is >=250 and <5100)
                    Cv2.Rectangle(during,new Rect(860,895,Math.Min(200,(now-50)/25),5),Scalar.All(234),-1);
                finished=watch.Update(now,camera,s=>{if(!s.Down&&s.Key=="E")releases++;},scratch,untrained);
                if(finished&&now<5100)throw new Exception("Premature harvest");
            }
        }
        check(finished&&releases==1&&camera.Has("progress")&&camera.Check(after,"harvest").Dim&&
            !scratch.Get(map.Id).NeedsHarvest,"first harvest learns the bar and preserves dim recognition in a temporary profile");
        string failures=Path.Combine(root,"Vision","Failures");
        var notice=Path.Combine(failures,"20261225-084611-064.png");
        if(File.Exists(notice))
        {
            using var outage=Cv2.ImRead(notice,ImreadModes.Grayscale);
            check(LiveVision.BlockingNotice(outage)&&!LiveVision.BlockingNotice(opened)&&!LiveVision.BlockingNotice(closed),
                "maintenance overlay blocks gameplay even with visible HUD");
        }
        var lockedFile=Path.Combine(failures,"20261225-043128-563.png");
        if(File.Exists(lockedFile))
        {
            using var blocked=Cv2.ImRead(lockedFile,ImreadModes.Grayscale);
            var inventory=new LiveVision(store,()=>blocked.Clone(),map).Layout();
            check(inventory.Mask==8191&&BitOperations.PopCount(inventory.Empty)==5,
                "backpack-free inventory has 13 harvest stacks and only 5 usable free slots");
        }
        var blockedReturn=Path.Combine(failures,"20261225-063922-921.png");
        if(File.Exists(blockedReturn)&&source.Obstacle(map.Id) is {} detour)
        {
            using var stuck=Cv2.ImRead(blockedReturn,ImreadModes.Grayscale);
            check(detour.Matches(stuck)&&!detour.Matches(closed)&&!detour.Matches(opened),
                "return obstacle matches the blocked corner and rejects both storage views");
        }
        var rewardFile=Path.Combine(failures,"20261225-042938-162.png");
        if(File.Exists(rewardFile)&&camera.Has("harvestReward"))
        {
            using var received=Cv2.ImRead(rewardFile,ImreadModes.Grayscale);
            foreach(bool fresh in new[]{true,false})
            {
                bool verified=false;
                using var watch=new RoomHarvest(before,hit,camera,0,150);
                try
                {
                    for(int t=0;t<8700&&!verified;t+=30)
                    {
                        current=t<180?before:t<5100?during:fresh?received:after;
                        if(current==during)
                        {
                            Paste(during,progress);
                            Cv2.Rectangle(during,new Rect(860,895,Math.Clamp(t/25,1,114),5),Scalar.All(234),-1);
                        }
                        verified=watch.Update(t,camera,_=>{},scratch,map);
                    }
                }
                catch(InvalidOperationException ex) when(!fresh&&ex.Message.Contains("wasn't confirmed")){}
                check(verified==fresh,fresh?"fresh reward and grey prompt reconcile a lost fill":"a stalled fill alone remains pending");
            }
        }
        RoomReplay.Run(untrained,store,opened,check,true);
        RoomReplay.Run(map,store,opened,check,false);
    }
}
