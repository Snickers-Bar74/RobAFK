using OpenCvSharp;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RobAFK;

internal record ItemRate(string Id,string Name,string Tier,int Price,int Max,string Icon,string Key="",string Group="",int Cols=1,int Rows=1)
{
    [JsonIgnore] public bool Custom=>Id.StartsWith("local-");
    public Mat Decode()
    {
        var image=Cv2.ImDecode(Convert.FromBase64String(Icon),ImreadModes.Grayscale);
        if(image.Width==54&&image.Height==36)return image;
        image.Dispose();
        throw new InvalidDataException("Invalid item reference.");
    }
}

internal record PriceBook(bool Enabled,ItemRate[] Items,bool FullAmounts=false)
{
    public int LabelVersion=>1;
    public LootOptions Overlay {get;init;}=new();

    // Base inventory values, without buyer bonuses. See README for sources.
    static ItemRate[] Defaults()
    {
        using var stream=typeof(PriceBook).Assembly.GetManifestResourceStream("RobAFK.Presets.StackSamples.png")!;
        using var buffer=new MemoryStream();
        stream.CopyTo(buffer);
        using var icons=Cv2.ImDecode(buffer.ToArray(),ImreadModes.Grayscale);
        // Preserve the original six samples and their existing settings IDs.
        string[] legacy=["bush_drugs_1","bush_drugs_2","bush_drugs_3","armor_plate_1","armor_plate_2",
            "injector_1","injector_2","flash_grenade_1","rifle_ammo_1","pistol_ammo_1"];
        int[] rows=[0,0,0,1,1,2,2,3,4,5];
        return ItemCatalog.Entries.Select(r=>{
            string icon="",id=r.Key;
            int index=Array.IndexOf(legacy,r.Key);
            if(index>=0)
            {
                int row=rows[index];
                using var sample=new Mat(icons,new Rect(0,row*36,54,36));
                icon=Convert.ToBase64String(sample.ToBytes(".png"));
                id=$"{row}-{r.Tier}";
            }
            return new ItemRate(id,r.Name,r.Tier,r.Price,r.Max,icon,r.Key,r.Group,r.Cols,r.Rows);
        }).ToArray();
    }
    internal static readonly PriceBook Default=new(false,Defaults());

    public static PriceBook Load(string file)
    {
        if(!File.Exists(file))return Default;
        using var json=JsonDocument.Parse(File.ReadAllBytes(file));
        var saved=json.RootElement.Deserialize<PriceBook>(Storage.Json);
        if(saved?.Items==null || saved.Items.Length>Default.Items.Length+64 ||
            saved.Items.Any(r=>r==null||string.IsNullOrEmpty(r.Id)||
                (r.Custom?!Guid.TryParseExact(r.Id[6..],"N",out _):!Default.Items.Any(i=>i.Id==r.Id))||
                r.Name is not {Length:>0 and <=40}||
                r.Price is <0 or >999999999||r.Icon is not {Length:<=8000}||r.Custom&&r.Icon.Length==0||r.Max is <1 or >999||
                r.Tier is not ("Common" or "Uncommon" or "Epic" or "Legendary" or "Exotic")) ||
            saved.Items.DistinctBy(r=>r.Id).Count()!=saved.Items.Length)
            throw new InvalidDataException("Invalid stack prices.");
        var items=Default.Items.Select(r=>r with{Price=saved.Items.FirstOrDefault(s=>s.Id==r.Id)?.Price??r.Price}).ToList();
        foreach(var item in saved.Items.Where(r=>r.Custom))
        {
            using var icon=item.Decode();
            items.Add(item);
        }
        var overlay=saved.Overlay??new();
        overlay.Validate();
        if(!json.RootElement.TryGetProperty("labelVersion",out _))overlay=overlay.UpgradeLabels();
        return new(saved.Enabled,items.ToArray(),saved.FullAmounts){Overlay=overlay};
    }

    public PriceBook Update(ItemRate rate,string name,int price)
    {
        if(price is <0 or >999999999||name.Trim().Length is <1 or >40)
            throw new InvalidDataException("Enter an item name and a whole dollar price.");
        var updated=rate with{Name=rate.Custom?name.Trim():rate.Name,Price=price};
        if(Items.Any(i=>i.Id==rate.Id))
            return this with{Items=Items.Select(i=>i.Id==rate.Id?updated:i).ToArray()};
        if(!rate.Custom||Items.Length>=Default.Items.Length+64)throw new InvalidDataException("You can save up to 64 custom items.");
        return this with{Items=[..Items,updated]};
    }
}

internal record StackTag(Rectangle Slot,int Count,ItemRate Rate)
{
    // Zero represents a recognized collection item with an unreadable count.
    // It can carry a bookmark, but never a price.
    public bool CountKnown=>Count>0;
    public int Spaces=>Rate.Cols*Rate.Rows;
    public long Value=>(long)Rate.Price*Count;
}
internal record StackView(StackTag[] Tags,ItemRate[] Unknown,SoloTotal[] Totals);

// The heading tells us where to capture. Positions stay in reference pixels
// until projected to the game window. Round the edges to keep the same scale
// and pixel alignment at common 720p, 900p, 1080p and 1440p resolutions.
internal sealed record BagLocation(Viewport View,int X,int Y)
{
    public Rectangle Heading=>Region(18,48,0);
    public Rectangle Inventory=>Region(X>=507?522:18,456,684);
    Rectangle Region(int before,int after,int below)=>Rectangle.FromLTRB(
        Math.Max(0,(X-before)/12*12),(Y-(below>0?84:57))/12*12,
        Math.Min(1920,(X+after+11)/12*12),(Y+below+11)/12*12);

    public Rectangle CaptureArea(Rectangle region)
    {
        var area=View.Area;
        int XAt(int x)=>area.Left+(int)Math.Round(x*area.Width/1920d);
        int YAt(int y)=>area.Top+(int)Math.Round(y*area.Height/1080d);
        return Rectangle.FromLTRB(XAt(region.Left),YAt(region.Top),XAt(region.Right),YAt(region.Bottom));
    }
}

internal static class StackReader
{
    static readonly Reference title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
    static readonly Reference nightstand=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="inventory");
    // Retain the known nightstand heading as a fallback when a banner or
    // tooltip covers most of the slot separators.
    static readonly Reference storageTitle=StorageTitle();
    static Reference StorageTitle()
    {
        using var heading=Cv2.ImDecode(Convert.FromBase64String(nightstand.Png),ImreadModes.Grayscale);
        const int skip=62;
        using var suffix=new Mat(heading,new Rect(skip,0,heading.Width-skip,heading.Height));
        return nightstand with{X=nightstand.X+skip,W=suffix.Width,Margin=8,Png=Convert.ToBase64String(suffix.ToBytes(".png"))};
    }

    // The counter uses the same digit shapes as the header, right-aligned in
    // the lower corner. Single items have no counter. Never turn a failed
    // digit match into a quantity of one.
    internal static int? Count(Mat cell)
    {
        int value=0,place=1;
        for(int k=0;k<3;k++)
        {
            int x=62-8*k;
            using var part=new Mat(cell,new Rect(x,54,8,13));
            Cv2.MinMaxLoc(part,out _,out double high);
            // Vials and electronics can extend into the top of the first
            // digit. A blank, flat lower half rules out a printed numeral.
            if(k==0&&high>=145)
            {
                using var baseline=new Mat(part,new Rect(1,7,6,6));
                Cv2.MinMaxLoc(baseline,out double min,out double max);
                if(min>30&&max<140&&max-min<20)return 1;
            }
            if(high<155)
            {
                if(k==0)return high<145?1:null;
                break;
            }
            var match=WorthReader.BestMatch(cell,x,53);
            if(match.Best<.76||match.Margin<.025)return null;
            value+=place*match.Glyph;
            place*=10;
        }
        return value>0?value:null;
    }

    // Epic and Exotic differ by only about six grayscale levels. Check
    // the red gradient on both edges before using either price group.
    static int RedPixels(Mat bgr,int x,int y,int minimum)
    {
        int red=0;
        for(int j=0;j<3;j++)
        for(int i=0;i<5;i++)
        {
            var p=bgr.At<Vec3b>(y+j,x+i);
            if(p.Item2-Math.Max(p.Item0,p.Item1)>=minimum&&Math.Abs(p.Item0-p.Item1)<=26)red++;
        }
        return red;
    }

    internal static string? Tier(Mat cell,Mat? bgr=null,int x=0,int y=0)
    {
        // Sample both sides of the gradient away from icons and text. A
        // tooltip, announcement or a partially scrolled slot can hide it.
        static int Median(Mat m,int x,int y)
        {
            Span<byte> pixels=stackalloc byte[15];
            for(int i=0;i<15;i++)pixels[i]=m.At<byte>(y+i/5,x+i%5);
            pixels.Sort();
            return pixels[7];
        }
        int left=Median(cell,3,cell.Height-5),right=Median(cell,cell.Width-9,cell.Height-5);
        if(Math.Abs(left-right)>4)return null;
        int mid=Median(cell,3,cell.Height*3/10);
        if(bgr!=null && left is >=68 and <=98)
        {
            int bottom=y+cell.Height-5;
            int a=RedPixels(bgr,x+3,bottom,60),b=RedPixels(bgr,x+cell.Width-9,bottom,60);
            if(a+b>3)
                return a>=11&&b>=11&&mid is >=47 and <=67&&
                    RedPixels(bgr,x+3,y+cell.Height*3/10,22)>=10?"Exotic":null;
        }
        string? Classify(int sample)=>((left+right)/2,sample) switch
        {
            (>=53 and <=57,>=40 and <=46)=>"Common",
            (>=60 and <=65,>=44 and <=50)=>"Uncommon",
            (>=72 and <=79,>=49 and <=57)=>"Epic",
            (>=123 and <=134,>=69 and <=86)=>"Legendary",
            _=>null
        };
        // Some opaque icons reach the first sample. Check a narrower strip
        // beside them while still requiring both bottom corners to agree.
        return Classify(mid)??Classify(Median(cell,2,cell.Height*3/10));
    }

    static double Similarity(Mat sample,Mat cell)
    {
        using var search=new Mat(cell,new Rect(8,15,58,40));
        using var scores=new Mat();
        Cv2.MatchTemplate(search,sample,scores,TemplateMatchModes.CCoeffNormed);
        Cv2.MinMaxLoc(scores,out _,out double score);
        return score;
    }

    // A wide slot has no vertical gutter, and a tall one has no horizontal
    // gutter. Test larger footprints before falling back to single cells.
    static readonly (int Cols,int Rows)[] Large=[(4,2),(3,2),(2,2),(4,1),(1,2),(2,1)];
    static bool Gutter(Mat frame,Mat? bgr,int x,int y,bool vertical)
    {
        // A normal grid divider shows the panel background, not the rarity gradient.
        int hits=0;
        for(int n=6;n<70;n+=4)
        {
            int sy=y+(vertical?n:74),sx=x+(vertical?74:n);
            if(frame.At<byte>(sy,sx) is <53 or >64)continue;
            // The middle of a two-row Exotic gradient is as bright as a
            // divider in grayscale. A real divider has no red tint.
            if(bgr!=null)
            {
                var p=bgr.At<Vec3b>(sy,sx);
                if(p.Item2-Math.Max(p.Item0,p.Item1)>25)continue;
            }
            hits++;
        }
        return hits>=13;
    }
    static (ItemRate Item,int Count)? LargeMatch(Mat frame,Mat? bgr,int px,int py,int cols,int rows,
        Dictionary<string,ItemRate> lookup,StackMatches? matches)
    {
        if(cols>1&&Gutter(frame,bgr,px,py,true))cols=1;
        if(rows>1&&Gutter(frame,bgr,px,py,false))rows=1;
        if(cols==1&&rows==1)return null;
        foreach(var (across,down) in Large)
        {
            if(across>cols||down>rows)continue;
            int width=across*76-2,height=down*76-2;
            using var area=new Mat(frame,new Rect(px,py,width,height));
            if(Tier(area,bgr,px,py) is not {} tier)continue;
            var rate=matches?.Find(area,tier);
            if(rate==null)
            {
                if(ItemCatalog.Identify(area,tier) is not {} key||!lookup.TryGetValue(key,out rate))continue;
                matches?.Remember(area,rate);
            }
            using var end=new Mat(area,new Rect(width-74,height-74,74,74));
            int count=ReadQuantity(end,rate);
            if(count==0&&!LootCollections.Matches(rate.Key,"All"))continue;
            return (rate,count);
        }
        return null;
    }

    static int ReadQuantity(Mat corner,ItemRate rate)
    {
        if(rate.Max==1)return 1;
        int count=Count(corner)??0;
        return count<=rate.Max?count:0;
    }

    internal static bool HasBag(Mat header,System.Drawing.Size size)=>Locate(header,size)!=null;

    internal static BagLocation? Locate(Mat header,System.Drawing.Size size)
    {
        var band=WorthReader.Band(size);
        foreach(var view in Viewport.Options(size,new(1920,1080)))
        {
            int y=view.Area.Top+view.Area.Height*120/1080;
            int h=view.Area.Top+view.Area.Height*210/1080-y;
            using var src=new Mat(header,new Rect(view.Area.Left,y-band.Y,view.Area.Width,h));
            using var strip=src.Resize(new OpenCvSharp.Size(1920,90),0,0,InterpolationFlags.Cubic);
            // Try the common two-panel position first. The personal Bag
            // can move horizontally, so retain the full heading search.
            var expected=title with{Height=90,Y=title.Y-120,Margin=3};
            var hit=Vision.Find(strip,expected);
            if(!hit.Found||hit.Dx!=0||hit.Dy!=0)hit=Vision.Find(strip,expected with{Margin=800});
            if(!hit.Found||Math.Abs(hit.Dy)>20)continue;
            int x=1116+hit.Dx;
            if(x<0||x+454>1920)continue;
            // On taller displays the pair of panels can grow around the
            // right edge of the client. The Bag starts 804 reference pixels
            // from that edge. Require the vertical placement to agree too.
            if(view.Area.Height<size.Height&&view.Area.Width==size.Width&&
               hit.Dx is >=-68 and <=-8)
            {
                int width=(int)Math.Round(size.Width*(1920-x)/804d);
                int height=(int)Math.Round(width*9d/16);
                int top=(size.Height-height)/2;
                double observed=view.Area.Top+(192+hit.Dy)*view.Area.Height/1080d;
                if(top>=0&&Math.Abs(observed-(top+height*192/1080d))<=3)
                {
                    var aligned=view with{Area=new Rectangle(size.Width-width,top,width,height)};
                    return new(aligned,1116,192);
                }
            }
            return new(view,x,192+hit.Dy);
        }
        return null;
    }

    static bool Verify(Mat gray,BagLocation bag,Rectangle region,Reference label,int margin)
    {
        var local=label with{Width=region.Width,Height=region.Height,Margin=margin,
            X=label.X+bag.X-1116-region.Left,Y=label.Y+bag.Y-192-region.Top};
        return Vision.Find(gray,local).Found;
    }

    // Once located, a small grayscale crop is sufficient for close detection.
    internal static bool StillOpen(Mat header,BagLocation bag)
    {
        var r=bag.Heading;
        using var strip=header.Resize(new OpenCvSharp.Size(r.Width,r.Height),0,0,InterpolationFlags.Cubic);
        return Verify(strip,bag,r,title,3);
    }

    internal static StackView? Read(Mat raw,PriceBook book,Colour? effect=null)
    {
        var size=new System.Drawing.Size(raw.Width,raw.Height);
        Mat Crop(Rectangle r)=>new(raw,new Rect(r.Left,r.Top,r.Width,r.Height));
        using var band=Crop(WorthReader.Band(size));
        using var header=band.Channels()==3?band.CvtColor(ColorConversionCodes.BGR2GRAY):null;
        if(Locate(header??band,size) is not {} bag)return null;
        using var inventory=Crop(bag.CaptureArea(bag.Inventory));
        return ReadRegion(inventory,bag,book,effect);
    }

    internal static StackView? ReadRegion(Mat raw,BagLocation bag,PriceBook book,Colour? effect=null,StackMatches? matches=null)
    {
        var region=bag.Inventory;
        var view=bag.View;
        using var normalized=raw.Resize(new OpenCvSharp.Size(region.Width,region.Height),0,0,
            raw.Height>region.Height?InterpolationFlags.Area:InterpolationFlags.Cubic);
        var bgr=normalized.Channels()==3?normalized:null;
        using var gray=bgr?.CvtColor(ColorConversionCodes.BGR2GRAY);
        var frame=gray??normalized;
        if(!Verify(frame,bag,region,title,3))return null;
        matches?.Begin(book,bag);
        int x=bag.X-region.X,y=bag.Y-region.Y;
        var grids=new List<LootGrid>{new(x,y)};
        if(LootGrid.Container(frame,x,y) is {} container)grids.Add(container);
        else if(x>=507&&Verify(frame,bag,region,storageTitle,8))grids.Add(new(x-507,y));
        if(bgr!=null&&effect!=null)InventoryColours.Normalize(bgr,frame,grids,effect);
        var tags=new List<StackTag>();
        var unknown=new List<ItemRate>();
        var templates=new List<(ItemRate Item,Mat Image)>();
        try
        {
            var lookup=book.Items.Where(t=>!t.Custom).ToDictionary(t=>t.Key);
            for(int index=0;index<grids.Count;index++)
            {
                var grid=grids[index];
                if(unknown.Count==0&&matches?.Unchanged(index,grid,normalized) is {} unchanged)
                {
                    tags.AddRange(unchanged);
                    continue;
                }
                int start=tags.Count;
                ulong covered=0;
                for(int row=0;row<grid.Rows;row++)
                for(int col=0;col<6;col++)
                {
                    int px=grid.X+col*76,py=grid.Y+row*76;
                    if((covered&(1UL<<(6*row+col)))!=0)continue;
                    if(LargeMatch(frame,bgr,px,py,6-col,grid.Rows-row,lookup,matches) is {} large)
                    {
                        var rate=large.Item;
                        var pos=view.Project(title with{X=px+region.X,Y=py+region.Y,W=rate.Cols*76-2,H=rate.Rows*76-2});
                        tags.Add(new(pos,large.Count,rate));
                        for(int j=0;j<rate.Rows;j++)
                            covered|=((1UL<<rate.Cols)-1)<<(6*(row+j)+col);
                        continue;
                    }
                    using var cell=new Mat(frame,new Rect(px,py,74,74));
                    if(Tier(cell,bgr,px,py) is not {} tier)continue;
                    // Unpriced samples added below also compete as templates.
                    // Once any are present, preserve the full ambiguity check.
                    if(unknown.Count==0&&matches?.Find(cell,tier) is {} cached)
                    {
                        AddSingle(cell,cached,px,py);
                        continue;
                    }
                    using var center=new Mat(cell,new Rect(10,17,54,36));
                    Cv2.MeanStdDev(center,out _,out var dev);
                    if(dev.Val0<9)continue;
                    if(templates.Count==0)
                        foreach(var item in book.Items.Where(i=>i.Icon.Length>0))templates.Add((item,item.Decode()));
                    double best=0,second=0;
                    ItemRate? match=null;
                    foreach(var (item,sample) in templates)
                    {
                        if(item.Tier!=tier)continue;
                        double score=Similarity(sample,cell);
                        if(score>best){second=best;best=score;match=item;}
                        else second=Math.Max(second,score);
                    }
                    if(best<.76&&ItemCatalog.Identify(cell,tier) is {} key&&lookup.TryGetValue(key,out var found))
                    {
                        match=found;best=1;second=0;
                    }
                    if(best<.62&&unknown.Count<24)
                    {
                        var item=new ItemRate("local-"+Guid.NewGuid().ToString("N"),"",tier,0,999,
                            Convert.ToBase64String(center.ToBytes(".png")));
                        unknown.Add(item);
                        templates.Add((item,center.Clone()));
                        continue;
                    }
                    if(match==null||match.Name==""||best<.76||best-second<.05)continue;
                    if(unknown.Count==0)matches?.Remember(cell,match);
                    AddSingle(cell,match,px,py);
                }
                if(unknown.Count==0)matches?.Save(index,grid,normalized,tags.GetRange(start,tags.Count-start).ToArray());
            }
            var totals=book.Overlay.Solo?SoloTotal.Read(frame,bag,grids.Count==2,tags):[];
            return new(tags.ToArray(),unknown.ToArray(),totals);
        }
        finally{foreach(var t in templates)t.Image.Dispose();}

        void AddSingle(Mat cell,ItemRate item,int px,int py)
        {
            int count=ReadQuantity(cell,item);
            if(count==0&&!LootCollections.Matches(item.Key,"All"))return;
            var slot=view.Project(title with{X=px+region.X,Y=py+region.Y,W=74,H=74});
            tags.Add(new(slot,count,item));
        }
    }
}
