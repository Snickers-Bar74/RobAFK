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

    // Bright icons can reach behind the counter. Its digits are the only
    // white in there, so read them again from how white each pixel is.
    internal static int? Count(Mat cell,Mat? colour,int max)
    {
        const int PureWhite=230;
        if(Count(cell) is {} clear)return clear<=max?clear:null;
        const int left=32,top=50;
        using var white=new Mat(24,42,MatType.CV_8UC1,Scalar.All(0));
        for(int y=0;y<22;y++)
        for(int x=0;x<41;x++)
        {
            int low;
            if(colour==null)low=cell.At<byte>(top+y,left+x);
            else
            {
                var p=colour.At<Vec3b>(top+y,left+x);
                low=Math.Min(p.Item0,Math.Min(p.Item1,p.Item2));
            }
            white.Set(y,x,(byte)Math.Clamp((low-120)*2,0,255));
        }
        int value=0,place=1;
        for(int k=0;k<3&&place<=max;k++)
        {
            int x=62-left-8*k;
            using var part=new Mat(white,new Rect(x,54-top,8,13));
            Cv2.MinMaxLoc(part,out _,out double high);
            // Without any white there is no digit, only the icon.
            if(high<90)return k>0?value:colour!=null?1:null;
            var match=(Glyph:0,Best:0d,Margin:0d);
            for(int y=-1;y<=1;y++)
            {
                var found=WorthReader.BestMatch(white,x,53-top+y);
                if(found.Best>match.Best)match=found;
            }
            // Pale glass can shine through next to the number. Anything purely
            // white may be a cursor over the rest of it.
            if(k>0&&match.Best<.55&&high<PureWhite)return value;
            if(match.Best<.8||match.Margin<.05)return null;
            value+=place*match.Glyph;
            place*=10;
        }
        return value>0&&value<=max?value:null;
    }

    // Bottom edge of each rarity gradient, and how bright the sample at 30%
    // of the height is next to it.
    static readonly (string Tier,int B,int G,int R,double Middle)[] Gradients=[
        ("Common",55,55,55,.78),("Uncommon",39,75,45,.76),("Epic",109,57,98,.71),
        ("Legendary",31,133,159,.62),("Exotic",51,51,152,.68)
    ];

    // Hue separates the rarities by a wide margin. Brightness does not: a
    // display effect or HUD fade of four levels crosses the grayscale limits.
    static string? Hue(Mat bgr,int x,int y,out double luma)
    {
        Span<byte> b=stackalloc byte[15],g=stackalloc byte[15],r=stackalloc byte[15];
        for(int i=0;i<15;i++)
        {
            var p=bgr.At<Vec3b>(y+i/5,x+i%5);
            b[i]=p.Item0;g[i]=p.Item1;r[i]=p.Item2;
        }
        b.Sort();g.Sort();r.Sort();
        luma=.114*b[7]+.587*g[7]+.299*r[7];
        double mean=(b[7]+g[7]+r[7])/3d,db=b[7]-mean,dg=g[7]-mean,dr=r[7]-mean;
        double chroma=Math.Sqrt(db*db+dg*dg+dr*dr);
        if(chroma<8)return luma is >=43 and <=78?"Common":null;
        foreach(var tier in Gradients.AsSpan(1))
        {
            double m=(tier.B+tier.G+tier.R)/3d,tb=tier.B-m,tg=tier.G-m,tr=tier.R-m;
            double size=Math.Sqrt(tb*tb+tg*tg+tr*tr),expected=.114*tier.B+.587*tier.G+.299*tier.R;
            if((db*tb+dg*tg+dr*tr)/(chroma*size)>=.93&&chroma/size is >=.55 and <=1.7&&
                luma/expected is >=.72 and <=1.35)return tier.Tier;
        }
        return null;
    }

    // A greyscale display filter leaves no hue to read. Look below the labels,
    // which bring their own colour into the capture.
    static bool Colourless(Mat bgr,List<LootGrid> grids)
    {
        int tinted=0,total=0;
        foreach(var grid in grids)
        for(int row=0;row<grid.Rows;row++)
        for(int y=30;y<72;y+=6)
        {
            var line=bgr.RowSpan<Vec3b>(grid.Y+76*row+y).Slice(grid.X,LootGrid.Width);
            for(int x=2;x<line.Length;x+=5)
            {
                var p=line[x];
                total++;
                if(Math.Max(p.Item0,Math.Max(p.Item1,p.Item2))-Math.Min(p.Item0,Math.Min(p.Item1,p.Item2))>6)tinted++;
            }
        }
        return 200*tinted<total;
    }

    static string? ColourTier(Mat bgr,int x,int y,int width,int height)
    {
        var tier=Hue(bgr,x+3,y+height-5,out double left);
        if(tier==null||Hue(bgr,x+width-9,y+height-5,out double right)!=tier||Math.Abs(left-right)>8)return null;
        double expected=Gradients.First(t=>t.Tier==tier).Middle,bottom=(left+right)/2;
        // An opaque icon can reach one side. A tooltip or an empty slot has
        // no gradient on either.
        foreach(int column in new[]{3,2,width-9,width-7})
        {
            Hue(bgr,x+column,y+height*3/10,out double middle);
            if(Math.Abs(middle/bottom-expected)<=.12)return tier;
        }
        return null;
    }

    internal static string? Tier(Mat cell,Mat? bgr=null,int x=0,int y=0)
    {
        if(bgr!=null)return ColourTier(bgr,x,y,cell.Width,cell.Height);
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
    static bool Gutter(Mat frame,int x,int y,bool vertical)
    {
        // A divider is one even strip of panel that stands out from the slots
        // beside it. The game shows through the panel, so its brightness
        // varies. The gradient inside a large slot continues across the line.
        Span<byte> strip=stackalloc byte[16],sorted=stackalloc byte[16];
        int At(int n,int across)=>vertical?frame.At<byte>(y+6+4*n,x+across):frame.At<byte>(y+across,x+6+4*n);
        for(int n=0;n<16;n++)strip[n]=(byte)At(n,74);
        strip.CopyTo(sorted);
        sorted.Sort();
        int middle=sorted[8],hits=0;
        for(int n=0;n<16;n++)
        {
            if(Math.Abs(strip[n]-middle)>10)continue;
            if(Math.Max(Math.Abs(strip[n]-At(n,70)),Math.Abs(strip[n]-At(n,79)))>=5)hits++;
        }
        return hits>=12;
    }
    static (ItemRate Item,int Count)? LargeMatch(Mat frame,Mat? bgr,int px,int py,int cols,int rows,
        Dictionary<string,ItemRate> lookup,StackMatches? matches)
    {
        if(cols>1&&Gutter(frame,px,py,true))cols=1;
        if(rows>1&&Gutter(frame,px,py,false))rows=1;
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
            int count=ReadQuantity(frame,bgr,px+width-74,py+height-74,rate);
            if(count==0&&!LootCollections.Matches(rate.Key,"All"))continue;
            return (rate,count);
        }
        return null;
    }

    static int ReadQuantity(Mat frame,Mat? bgr,int x,int y,ItemRate rate)
    {
        if(rate.Max==1)return 1;
        var area=new Rect(x,y,74,74);
        using var corner=new Mat(frame,area);
        using var colour=bgr==null?null:new Mat(bgr,area);
        return Count(corner,colour,rate.Max)??0;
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
        matches?.Begin(book,bag);
        // A tooltip can cover the heading while the stacks are still in view.
        if(!Verify(frame,bag,region,title,3)&&
            matches?.Visible(0,frame)!=true&&matches?.Visible(1,frame)!=true)return null;
        int x=bag.X-region.X,y=bag.Y-region.Y;
        var grids=new List<LootGrid>{LootGrid.Player(frame,x,y)};
        if(LootGrid.Container(frame,x,y) is {} container)grids.Add(container);
        else if(matches?.Container is {} last&&matches.Visible(1,frame))grids.Add(last);
        else if(x>=507&&Verify(frame,bag,region,storageTitle,8))grids.Add(new(x-507,y));
        else matches?.NoContainer();
        if(bgr!=null&&effect!=null)InventoryColours.Normalize(bgr,frame,grids,effect);
        if(bgr!=null&&Colourless(bgr,grids))bgr=null;
        var tags=new List<StackTag>();
        var unknown=new List<ItemRate>();
        var templates=new List<(ItemRate Item,Mat Image)>();
        var lookup=book.Items.Where(t=>!t.Custom).ToDictionary(t=>t.Key);
        ItemRate? sampled=null;
        try
        {
            for(int index=0;index<grids.Count;index++)
            {
                var grid=grids[index];
                if(unknown.Count==0&&matches?.Unchanged(index,grid,normalized) is {} unchanged)
                {
                    tags.AddRange(unchanged);
                    continue;
                }
                matches?.StartPanel();
                int start=tags.Count;
                ulong covered=0;
                void Cover(int row,int col,ItemRate rate)
                {
                    for(int j=0;j<rate.Rows;j++)
                        covered|=((1UL<<rate.Cols)-1)<<(6*(row+j)+col);
                }
                bool Recall(int px,int py,int row,int col)
                {
                    if(matches?.Recall(index,frame,px,py,area=>{
                        using var slot=new Mat(frame,area);
                        return Tier(slot,bgr,area.X,area.Y);
                    },(area,rate)=>ReadQuantity(frame,bgr,area.Right-74,area.Bottom-74,rate),Place) is not {} tag)return false;
                    tags.Add(tag);
                    Cover(row,col,tag.Rate);
                    return true;
                }
                for(int row=0;row<grid.Rows;row++)
                for(int col=0;col<6;col++)
                {
                    int px=grid.X+col*76,py=grid.Y+row*76;
                    if((covered&(1UL<<(6*row+col)))!=0)continue;
                    if(LargeMatch(frame,bgr,px,py,6-col,grid.Rows-row,lookup,matches) is {} large)
                    {
                        var rate=large.Item;
                        var tag=new StackTag(Place(new Rect(px,py,rate.Cols*76-2,rate.Rows*76-2)),large.Count,rate);
                        if((!tag.CountKnown||matches?.Doubtful(index,frame,px,py,tag)==true)&&Recall(px,py,row,col))continue;
                        tags.Add(tag);
                        if(tag.CountKnown)matches?.See(frame,new Rect(px,py,rate.Cols*76-2,rate.Rows*76-2),tag);
                        Cover(row,col,rate);
                        continue;
                    }
                    var single=Single(px,py);
                    if(single is {CountKnown:true}&&matches?.Doubtful(index,frame,px,py,single)!=true)
                    {
                        tags.Add(single);
                        matches?.See(frame,new Rect(px,py,74,74),single);
                    }
                    else if(Recall(px,py,row,col))continue;
                    else if(single!=null)
                    {
                        if(LootCollections.Matches(single.Rate.Key,"All"))tags.Add(single);
                    }
                    else if(sampled!=null)
                    {
                        unknown.Add(sampled);
                        templates.Add((sampled,sampled.Decode()));
                    }
                }
                matches?.FinishPanel(index,grid);
                if(unknown.Count==0&&matches?.Holding==false)matches.Save(index,grid,normalized,tags.GetRange(start,tags.Count-start).ToArray());
            }
            var totals=book.Overlay.Solo?SoloTotal.Read(frame,bag,grids.Count==2,tags,matches):[];
            return new(tags.ToArray(),unknown.ToArray(),totals);
        }
        finally{foreach(var t in templates)t.Image.Dispose();}

        Rectangle Place(Rect area)=>
            view.Project(title with{X=area.X+region.X,Y=area.Y+region.Y,W=area.Width,H=area.Height});

        // A count of zero means the item is clear but its counter is not. A
        // clear slot with an unpriced icon leaves that icon in sampled.
        StackTag? Single(int px,int py)
        {
            sampled=null;
            using var cell=new Mat(frame,new Rect(px,py,74,74));
            if(Tier(cell,bgr,px,py) is not {} tier)return null;
            // Unpriced samples also compete as templates. Once any are
            // present, preserve the full ambiguity check.
            if(unknown.Count==0&&matches?.Find(cell,tier) is {} cached)return Label(cached,px,py);
            using var center=new Mat(cell,new Rect(10,17,54,36));
            Cv2.MeanStdDev(center,out _,out var dev);
            if(dev.Val0<9)return null;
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
                sampled=new ItemRate("local-"+Guid.NewGuid().ToString("N"),"",tier,0,999,
                    Convert.ToBase64String(center.ToBytes(".png")));
                return null;
            }
            if(match==null||match.Name==""||best<.76||best-second<.05)return null;
            if(unknown.Count==0)matches?.Remember(cell,match);
            return Label(match,px,py);
        }

        StackTag Label(ItemRate item,int px,int py)=>
            new(Place(new Rect(px,py,74,74)),ReadQuantity(frame,bgr,px,py,item),item);
    }
}
