using OpenCvSharp;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Point=System.Drawing.Point;
using Size=System.Drawing.Size;

namespace RobAFK;

internal static class GameFrame
{
    [DllImport("user32.dll")] static extern bool GetClientRect(nint h,out Rectangle r);
    [DllImport("user32.dll")] internal static extern bool ClientToScreen(nint h,ref Point p);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    internal static Rectangle? ScreenBounds(nint window)
    {
        var origin=Point.Empty;
        if(window==0||IsIconic(window)||!GetClientRect(window,out var rect)||
           !ClientToScreen(window,ref origin)||rect.Width<400||rect.Height<240)return null;
        return new Rectangle(origin,rect.Size);
    }
    public static Mat Grab((nint Window,uint Pid) game,Rectangle? region=null,bool color=false)
    {
        var pt=Point.Empty;
        if(!Input.Focused(game)||IsIconic(game.Window)||!GetClientRect(game.Window,out var rect)
            ||!ClientToScreen(game.Window,ref pt)||rect.Width<400||rect.Height<240||
            !SystemInformation.VirtualScreen.Contains(new Rectangle(pt,rect.Size)))
            throw new InvalidOperationException("Bring the entire ROB RUN window into view.");
        if(region is {} crop)
        {
            if(!rect.Contains(crop))throw new InvalidOperationException("Game resized during capture.");
            pt.Offset(crop.Location);
            rect.Size=crop.Size;
        }
        using var bmp=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppRgb);
        using(var graphics=Graphics.FromImage(bmp))
            graphics.CopyFromScreen(pt,Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);
        if(!Input.Focused(game))throw new InvalidOperationException("Focus changed during game capture.");
        var data=bmp.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
        try{
            using var pixels=Mat.FromPixelData(bmp.Height,bmp.Width,MatType.CV_8UC4,data.Scan0,data.Stride);
            return pixels.CvtColor(color?ColorConversionCodes.BGRA2BGR:ColorConversionCodes.BGRA2GRAY);
        }finally{bmp.UnlockBits(data);}
    }
}

internal record Reference(string Key,int Width,int Height,int X,int Y,int W,int H,int Margin,double Threshold,string Png);
internal record Match(double Score,int Dx,int Dy,bool Found,bool Dim=false,bool SelectionBlocked=false);
internal sealed class Vision(string folder)
{
    public static readonly string[] Kinds=["start","harvest","progress","container","inventory","hud","bag","grid","furniture"];
    public readonly string Root=Path.Combine(folder,"Vision");
    string FileFor(string key)
    {
        if(!Kinds.Contains(key)&&key!="harvestReward")throw new ArgumentException("Unknown reference");
        return Path.Combine(Root,key+".json");
    }
    public Reference? Load(string key)
    {
        string file=FileFor(key);
        return File.Exists(file)?JsonSerializer.Deserialize<Reference>(File.ReadAllText(file),Storage.Json):null;
    }
    public static Reference Make(Mat gray,string key,Rect rect,int margin,double threshold)
    {
        if(rect.Width<12||rect.Height<8||rect.X<0||rect.Y<0||rect.Right>gray.Width||rect.Bottom>gray.Height||
            threshold is <0.55 or >0.999 ||margin is <0 or >800)throw new ArgumentException("Select a clear, larger area within the game image.");
        using var part=new Mat(gray,rect);
        Cv2.MeanStdDev(part,out _,out var dev);
        if(dev.Val0<7)throw new ArgumentException("Choose a higher contrast area, such as a prompt or an edge.");
        return new(key,gray.Width,gray.Height,rect.X,rect.Y,rect.Width,rect.Height,margin,threshold,
            key=="grid"?"":Convert.ToBase64String(part.ToBytes(".png")));
    }
    public void Store(Reference item)
    {
        Directory.CreateDirectory(Root);
        string path=FileFor(item.Key);
        File.WriteAllText(path+".tmp",JsonSerializer.Serialize(item,Storage.Json));
        File.Move(path+".tmp",path,true);
    }
    public static Match Find(Mat gray,Reference item)
    {
        if(gray.Width!=item.Width || gray.Height!=item.Height)
            throw new InvalidOperationException("These references use different sizes. Recalibrate the affected views at the same size.");
        int m=item.Margin,x=Math.Max(0,item.X-m),y=Math.Max(0,item.Y-m);
        using var search=new Mat(gray,new Rect(x,y,Math.Min(gray.Width,item.X+item.W+m)-x,Math.Min(gray.Height,item.Y+item.H+m)-y));
        using var template=Cv2.ImDecode(Convert.FromBase64String(item.Png),ImreadModes.Grayscale);
        using var result=new Mat();
        Cv2.MatchTemplate(search,template,result,TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(result,out _,out double score,out _,out var pos);
        bool found=score>=item.Threshold;
        if(found && item.Key=="harvest"){
            // The greyed-out and available labels have the same outline. Require bright lettering.
            using var roi=new Mat(search,new Rect(pos.X,pos.Y,item.W,item.H));
            using var whites=new Mat();
            Cv2.Threshold(roi,whites,185,255,ThresholdTypes.Binary);
            found=Cv2.CountNonZero(whites)>item.W*item.H*.025;
            // For a tight label crop, the bright pixels should follow the
            // strokes of the saved text, even if it was learned while grey.
            if(found&&item.W<=item.Width*.08&&item.H<=item.Height*.05)
            {
                Cv2.MeanStdDev(template,out var mean,out var sd);
                using var letters=new Mat();
                Cv2.Threshold(template,letters,mean.Val0+sd.Val0*.8,255,ThresholdTypes.Binary);
                int pixels=Cv2.CountNonZero(letters);
                if(pixels>=12)
                {
                    using var lit=new Mat();
                    Cv2.BitwiseAnd(letters,whites,lit);
                    found=Cv2.CountNonZero(lit)>=pixels*.22;
                }
            }
        }
        return new(score,x+pos.X-item.X,y+pos.Y-item.Y,found,!found&&score>=item.Threshold);
    }
    // The prompt lives on the HUD. Its position is not the world-space target.
    // Check the name and the Open action independently when both were captured.
    public static Match StoragePrompt(Mat frame,Reference item)
    {
        var match=Find(frame,item with{Margin=Math.Max(90,item.Margin)});
        if(item.W<item.Width*.063 || item.H<item.Height*.055 || item.H>item.Height*.09 ||
            Math.Abs(item.X-item.Width*.541)>.012*item.Width || Math.Abs(item.Y-item.Height*.561)>.012*item.Height)
            return match;
        if(match.Score<.55)return match with{Found=false};
        using var template=Cv2.ImDecode(Convert.FromBase64String(item.Png),ImreadModes.Grayscale);
        using var roi=new Mat(frame,new Rect(item.X+match.Dx,item.Y+match.Dy,item.W,item.H));
        bool Check(Rect area,double floor)
        {
            using var source=new Mat(template,area);
            using var actual=new Mat(roi,area);
            using var result=new Mat();
            Cv2.MatchTemplate(actual,source,result,TemplateMatchModes.CCoeffNormed);
            return result.At<float>(0,0)>=floor;
        }
        bool name=Check(new Rect(0,0,item.W,item.H*44/100),Math.Max(.74,item.Threshold-.08));
        bool open=Check(new Rect(item.W/7,item.H*70/100,item.W*36/100,item.H*30/100),.73);
        return match with{Found=name&&open};
    }
    public static Reference Furniture(Mat frame)
    {
        // Use the top and both outside edges of the cabinet, excluding the
        // character, prompt, and centre reticle. Geometry follows the HUD scale.
        var area=new Rect(frame.Width*604/1920,frame.Height*350/1080,
            frame.Width*464/1920,frame.Height*132/1080);
        using var view=new Mat(frame,area);
        Cv2.MeanStdDev(view,out _,out var sd);
        if(sd.Val0<3)throw new InvalidDataException("Cabinet outline is too faint.");
        return new("furniture",frame.Width,frame.Height,area.X,area.Y,area.Width,area.Height,0,.69,
            Convert.ToBase64String(view.ToBytes(".png")));
    }
    public Reference? FallbackFurniture(Reference prompt)
    {
        var stored=Load("furniture");
        if(stored!=null&&stored.Width==prompt.Width&&stored.Height==prompt.Height)return stored;
        // Older installations have a full local calibration frame. Only
        // reuse it if the saved target's prompt matches that exact frame.
        var file=Path.Combine(folder,"ReferenceSetup","container.png");
        if(!File.Exists(file))return null;
        try{
            using var frame=Cv2.ImRead(file,ImreadModes.Grayscale);
            if(frame.Empty()||frame.Width!=prompt.Width||frame.Height!=prompt.Height||!StoragePrompt(frame,prompt).Found)return null;
            return Furniture(frame);
        }catch(Exception ex) when(ex is IOException or OpenCVException or InvalidDataException){return null;}
    }
    public Reference? SavedBagTitle(Reference inventory,Reference grid,Reference bag)
    {
        var file=Path.Combine(folder,"ReferenceSetup","inventory.png");
        if(!File.Exists(file))return null;
        try
        {
            using var frame=Cv2.ImRead(file,ImreadModes.Grayscale);
            if(frame.Empty()||frame.Width!=grid.Width||frame.Height!=grid.Height||
                !BagLayout.Standard(grid)||!Find(frame,inventory).Found||
                Bags(frame,grid,bag).Count==0)return null;
            return Make(frame,"bagTitle",new Rect(1109*frame.Width/1920,151*frame.Height/1080,
                41*frame.Width/1920,30*frame.Height/1080),8,.83);
        }
        catch(Exception ex) when(ex is IOException or OpenCVException or InvalidOperationException or ArgumentException)
        {return null;}
    }
    public static List<Point> Bags(Mat frame,Reference grid,Reference bag)
    {
        if(frame.Width!=grid.Width||frame.Height!=grid.Height||grid.W<bag.W||grid.H<bag.H)
            throw new InvalidOperationException("Recalibrate the bag grid at this resolution.");
        using var area=new Mat(frame,new Rect(grid.X,grid.Y,grid.W,grid.H));
        using var template=Cv2.ImDecode(Convert.FromBase64String(bag.Png),ImreadModes.Grayscale);
        using var map=new Mat();
        Cv2.MatchTemplate(area,template,map,TemplateMatchModes.CCoeffNormed);
        var hits=new List<Point>();
        for(int n=0;n<60;n++)
        {
            Cv2.MinMaxLoc(map,out _,out double high,out _,out var pos);
            if(high<bag.Threshold)break;
            hits.Add(new(grid.X+pos.X+bag.W/2,grid.Y+pos.Y+bag.H/2));
            Cv2.Rectangle(map,new Rect(pos.X-bag.W/2,pos.Y-bag.H/2,bag.W,bag.H),Scalar.All(-1),-1);
        }
        return hits;
    }
}

internal interface IRecognition
{
    bool Has(string key);
    Dictionary<string,Match> Read(params string[] keys);
    string Failure();
    List<Point> Bags();
}

internal sealed class LiveVision : IRecognition
{
    internal Reference? ProgressHint{get;}
    readonly Dictionary<string,Reference> refs=[];
    readonly Func<Mat> capture;
    readonly FrameScale scale;
    internal Stroke Project(Stroke input)=>scale.Project(input);
    readonly string failures;
    public LiveVision(Vision store,Func<Mat> capture,RoomMap? room=null)
    {
        if(room!=null)foreach(var r in room.References)refs[r.Key]=r;
        else foreach(var key in Vision.Kinds)if(store.Load(key) is {} r)refs[key]=r;
        if(room==null&&refs.TryGetValue("harvest",out var full)&&HarvestVisual.Menu(full) is {} bar)
            refs["growMenu"]=bar;
        foreach(var key in new[]{"harvest","progress"})
            if(refs.TryGetValue(key,out var saved)&&HarvestVisual.Compact(saved) is {} compact)
                refs[key]=compact;
        if(room!=null&&refs.TryGetValue("harvest",out var action))
        {
            // A different calibration is only a hint. It must be absent
            // before E, then appear and clear during this room's harvest.
            try
            {
                if(!Has("harvestReward")&&store.Load("harvestReward") is {} reward&&reward.Width==action.Width&&reward.Height==action.Height)
                    refs["harvestReward"]=reward;
                var savedPrompt=store.Load("harvest");
                if(!Has("growMenu")&&savedPrompt!=null&&savedPrompt.Width==action.Width&&savedPrompt.Height==action.Height&&
                    HarvestVisual.Menu(savedPrompt) is {} menu)refs["growMenu"]=menu;
                if(!Has("otherHarvest")&&HarvestVisual.Compact(savedPrompt) is {} bright&&
                    HarvestVisual.SamePrompt(action,bright))refs["otherHarvest"]=bright;
                if(!Has("progress")&&HarvestVisual.Compact(store.Load("progress")) is {} prior&&
                    prior.Width==action.Width&&prior.Height==action.Height)ProgressHint=prior;
            }
            catch(Exception ex) when(ex is IOException or FormatException or JsonException or OpenCVException){}
        }
        if(!Has("furniture")&&refs.TryGetValue("container",out var prompt)&&store.FallbackFurniture(prompt) is {} cabinet)
            refs["furniture"]=cabinet;
        if(!Has("bagTitle")&&refs.TryGetValue("inventory",out var inventory)&&refs.TryGetValue("grid",out var grid)&&
            refs.TryGetValue("bag",out var bag)&&store.SavedBagTitle(inventory,grid,bag) is {} title)
            refs["bagTitle"]=title;
        this.capture=capture;
        scale=new(refs);
        failures=Path.Combine(store.Root,"Failures");
    }
    LiveVision(LiveVision source)
    {
        capture=source.capture;failures=source.failures;ProgressHint=source.ProgressHint;
        foreach(var item in source.refs)refs.Add(item.Key,item.Value);
        scale=source.scale.Snapshot();
    }
    public LiveVision Snapshot()=>new(this);
    public bool Has(string key)=>refs.ContainsKey(key);
    public bool SelectedTable(Mat frame,Match hit)=>(hit.Found||hit.Dim)&&hit.Score>=.86&&!hit.SelectionBlocked&&
        refs.TryGetValue("growMenu",out var menu)&&(hit.Found||HarvestVisual.Selected(frame,menu));
    public bool TracksSlots=>Has("bagTitle")&&Has("grid")&&BagLayout.Standard(refs["grid"]);
    public Reference[] OverlayAreas()=>refs.Values.ToArray();
    internal static bool BlockingNotice(Mat frame)
    {
        // The game leaves parts of the HUD visible behind disconnect and
        // maintenance notices. Check for the full-width light panel, dark
        // action strip and centred button independently of the HUD template.
        int w=frame.Width,h=frame.Height;
        int Pixel(int x,int y)=>frame.At<byte>(h*y/1080,w*x/1920);
        if(Pixel(900,432)<200||Pixel(1230,675)>70)return false;
        int light=0,dark=0;
        for(int x=480;x<=1440;x+=40)
        {
            if(Pixel(x,432)>=200&&Pixel(x,600)>=200)light++;
            if((x<750||x>1170)&&Pixel(x,667)<65)dark++;
        }
        return light>=23&&dark>=12&&Pixel(805,665)>150&&Pixel(1110,665)>150;
    }
    public Mat Frame()
    {
        var frame=scale.Normalize(capture());
        if(!BlockingNotice(frame))return frame;
        frame.Dispose();
        throw new InvalidOperationException("ROB RUN is showing a service notice. Rejoin the game before resuming.");
    }
    public Match Check(Mat frame,string key)=>key switch{
        "harvest"=>CheckHarvest(frame),
        "container"=>Vision.StoragePrompt(frame,refs[key]),
        "inventory"=>Vision.Find(frame,refs[key] with{Margin=Math.Max(36,refs[key].Margin)}),
        _=>Vision.Find(frame,refs[key])
    };
    Match CheckHarvest(Mat frame)
    {
        var match=FindHarvestText(frame);
        if(match.Found&&refs.TryGetValue("growMenu",out var menu)&&!HarvestVisual.Selected(frame,menu))
            return match with{SelectionBlocked=true};
        return match;
    }
    Match FindHarvestText(Mat frame)
    {
        var primary=refs["harvest"];
        var match=Vision.Find(frame,primary);
        if(!refs.TryGetValue("otherHarvest",out var alternate)||match.Score>=.94)return match;
        var other=Vision.Find(frame,alternate with{Key="harvest"});
        if(!(other.Found||other.Dim)||(match.Found||match.Dim)&&match.Score>=other.Score)return match;
        return other with{Dx=other.Dx+alternate.X-primary.X,Dy=other.Dy+alternate.Y-primary.Y};
    }
    public Reference Template(string key)=>refs[key];
    public void SetHarvest(Reference prompt,Reference progress)
    {
        if(refs.TryGetValue("harvest",out var old)&&HarvestVisual.SamePrompt(old,prompt))
            refs["otherHarvest"]=old;
        refs["harvest"]=prompt;
        refs["progress"]=progress;
    }
    public bool StorageOpen(Mat frame)
    {
        var inventory=Check(frame,"inventory");
        if(!inventory.Found||!Has("bagTitle"))return false;
        var title=Vision.Find(frame,refs["bagTitle"] with{Margin=48});
        return title.Found&&Math.Abs(title.Dx-inventory.Dx)<=14&&Math.Abs(title.Dy-inventory.Dy)<=14;
    }
    public List<Point> Bags()
    {
        using var frame=Frame();
        return ReadBags(frame,out _);
    }
    public BagLayout Layout()
    {
        using var frame=Frame();
        return Layout(frame);
    }
    // A server announcement crosses both inventories. Look for the dark
    // strip in both columns and bright lettering across the centre. Never
    // interpret the dimmed icons behind the strip as empty bag slots.
    internal static bool InventoryBanner(Mat frame)
    {
        int Pixel(int x,int y)=>frame.At<byte>(frame.Height*y/1080,frame.Width*x/1920);
        int dark=0,letters=0;
        for(int x=610;x<1570;x+=10)
            if(Pixel(x,217)<55&&Pixel(x,266)<55)dark++;
        if(dark<85)return false;
        for(int y=228;y<=256;y+=4)
            for(int x=690;x<=1240;x+=5)
                if(Pixel(x,y)>165&&++letters>=45)return true;
        return false;
    }
    internal BagLayout Layout(Mat frame)
    {
        var icons=ReadBags(frame,out var grid);
        return BagLayout.Read(grid,icons,BagLayout.EmptySlots(frame,grid));
    }
    List<Point> ReadBags(Mat frame,out Reference grid)
    {
        var inventory=Check(frame,"inventory");
        if(!inventory.Found)
            throw new InvalidOperationException("Expected an open container.");
        grid=refs["grid"];
        if(Has("bagTitle"))
        {
            var title=Vision.Find(frame,refs["bagTitle"] with{Margin=48});
            if(!title.Found||Math.Abs(title.Dx-inventory.Dx)>14||Math.Abs(title.Dy-inventory.Dy)>14)
                throw new InvalidOperationException("Can't confirm the player Bag column.");
            grid=grid with{X=grid.X+title.Dx,Y=grid.Y+title.Dy};
        }
        else grid=grid with{X=grid.X+inventory.Dx,Y=grid.Y+inventory.Dy};
        if(grid.X<0||grid.Y<0||grid.X+grid.W>frame.Width||grid.Y+grid.H>frame.Height)
            throw new InvalidOperationException("Bag grid is out of view. Recalibrate it.");
        return Vision.Bags(frame,grid,refs["bag"]);
    }
    public Dictionary<string,Match> Read(params string[] keys)
    {
        using var frame=Frame();
        return keys.Distinct().Where(Has).ToDictionary(k=>k,k=>Check(frame,k));
    }
    public string Failure()
    {
        using var frame=capture();
        Directory.CreateDirectory(failures);
        string file=Path.Combine(failures,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".png");
        File.WriteAllBytes(file,frame.ToBytes(".png"));
        return Path.GetFileName(file);
    }
}
