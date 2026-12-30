using OpenCvSharp;

namespace RobAFK;

// One reader, one inventory session. A key only selects a candidate. The
// entire recognition sample must match before reusing the item identity.
// Re-evaluate quantities and rarity whenever a grid changes.
internal sealed class StackMatches
{
    readonly Dictionary<(string,int,int,ulong),(byte[] Pixels,ItemRate Item)> entries=new();
    sealed record Panel(LootGrid Grid,byte[] Pixels,StackTag[] Tags,Dictionary<(int,int),Seen> Slots);
    // What a labelled slot looked like when it was last read in full. It is
    // no longer Labelled once a scan could not confirm it.
    sealed record Seen(Rect Area,byte[] Pixels,int[] Icon,StackTag Tag,long At,Lazy<Levels> Levels,bool Labelled=true);
    // Points on the background and on the brightest part of the icon, with
    // the median of each.
    sealed record Levels((int[] Points,int Was) Dark,(int[] Points,int Was) Bright);
    const int Tolerance=8,Header=22,Hold=1000;
    internal Func<long> Clock=()=>Environment.TickCount64;
    // A count in this panel is remembered rather than read, so it has to be
    // looked at again even if the picture stays the same.
    public bool Holding {get;private set;}
    readonly Dictionary<(int,int),Seen>[] slots=[new(),new()];
    Dictionary<(int,int),Seen> current=new();
    readonly (long Amount,StackTag[] Tags)?[] amounts=new (long,StackTag[])?[2];
    // Position of the container while its contents are still in view.
    public LootGrid? Container {get;private set;}
    readonly Panel?[] panels=new Panel?[2];
    PriceBook? prices;
    BagLocation? location;

    public void Begin(PriceBook book,BagLocation bag)
    {
        if(ReferenceEquals(prices,book)&&location==bag)return;
        entries.Clear();
        Array.Clear(panels);
        foreach(var panel in slots)panel.Clear();
        Array.Clear(amounts);
        Container=null;
        prices=book;
        location=bag;
    }

    static (string,int,int,ulong) Key(Mat cell,string tier)=>
        (tier,cell.Width,cell.Height,BitConverter.ToUInt64(cell.RowSpan<byte>(cell.Height/2).Slice(cell.Width/2-4)));

    // Union of the legacy template search and all +/-1 catalog offsets.
    static Rect Sample(Mat cell)=>new(6,15,cell.Width-12,cell.Height-34);

    public ItemRate? Find(Mat cell,string tier)
    {
        if(!entries.TryGetValue(Key(cell,tier),out var entry))return null;
        using var sample=new Mat(cell,Sample(cell));
        using var saved=Mat.FromPixelData(sample.Height,sample.Width,MatType.CV_8UC1,entry.Pixels);
        return Cv2.Norm(saved,sample,NormTypes.INF)==0?entry.Item:null;
    }

    public void Remember(Mat cell,ItemRate item)
    {
        if(entries.Count>=128)entries.Clear();
        using var sample=new Mat(cell,Sample(cell));
        var bytes=new byte[sample.Width*sample.Height];
        using var saved=Mat.FromPixelData(sample.Height,sample.Width,MatType.CV_8UC1,bytes);
        sample.CopyTo(saved);
        entries[Key(cell,item.Tier)]=(bytes,item);
    }

    // Scrolling one side does not require matching the other side again.
    // Check the entire panel, including colors, digits and empty cells.
    public StackTag[]? Unchanged(int index,LootGrid grid,Mat image)
    {
        var last=panels[index];
        if(last==null||last.Grid!=grid)return null;
        using var current=new Mat(image,grid.Area);
        if(last.Pixels.Length!=current.Width*current.Height*image.Channels())return null;
        using var previous=Mat.FromPixelData(current.Height,current.Width,image.Type(),last.Pixels);
        if(Cv2.Norm(current,previous,NormTypes.INF)!=0)return null;
        // Scans in between may have remembered fewer slots.
        slots[index]=last.Slots;
        if(index==1)Container=grid;
        return last.Tags;
    }

    public void Save(int index,LootGrid grid,Mat image,StackTag[] tags)
    {
        using var current=new Mat(image,grid.Area);
        int size=current.Width*current.Height*image.Channels();
        var pixels=panels[index]?.Pixels;
        if(pixels==null||pixels.Length!=size)pixels=new byte[size];
        using var target=Mat.FromPixelData(current.Height,current.Width,image.Type(),pixels);
        current.CopyTo(target);
        panels[index]=new(grid,pixels,tags,slots[index]);
    }

    public void StartPanel()
    {
        current=new();
        Holding=false;
    }
    public void FinishPanel(int index,LootGrid grid)
    {
        // A pointer crossing a slot can hide it for a scan or two. Keep its
        // picture. Recall compares it again before using it.
        foreach(var (at,seen) in slots[index])
            if(!current.ContainsKey(at))current[at]=seen with{Labelled=false};
        slots[index]=current;
        if(index==1)Container=grid;
    }
    public void NoContainer(){Container=null;panels[1]=null;slots[1]=new();}

    // Keep the picture behind a complete reading. The part above the icon
    // is left out because it can hold our own label.
    public void See(Mat frame,Rect area,StackTag tag)
    {
        using var cell=new Mat(frame,area);
        var pixels=new byte[area.Width*area.Height];
        using(var copy=Mat.FromPixelData(area.Height,area.Width,MatType.CV_8UC1,pixels))cell.CopyTo(copy);
        if(scratch.Length<pixels.Length)scratch=new int[pixels.Length];
        int found=0;
        for(int y=Header;y<area.Height-6;y++)
        {
            // The slot is a vertical gradient, so its edge is the background.
            var row=pixels.AsSpan(y*area.Width,area.Width);
            int edge=row[2],end=y>=area.Height-22?area.Width-38:area.Width-4;
            for(int x=4;x<end;x++)
                if(Math.Abs(row[x]-edge)>20)scratch[found++]=y*area.Width+x;
        }
        var icon=scratch.AsSpan(0,found).ToArray();
        current[(area.X,area.Y)]=new(area,pixels,icon,tag,Clock(),new(()=>Measure(area,pixels,icon)));
    }
    int[] scratch=[];

    static Levels Measure(Rect area,byte[] pixels,int[] icon)
    {
        var dark=new List<int>();
        for(int y=Header;y<area.Height-6;y+=3)
        for(int x=1;x<4;x++){dark.Add(y*area.Width+x);dark.Add(y*area.Width+area.Width-1-x);}
        var background=dark.OrderBy(at=>pixels[at]).ToArray();
        var bright=icon.OrderBy(at=>pixels[at]).TakeLast(Math.Max(30,icon.Length/5)).ToArray();
        return new((background,pixels[background[background.Length/2]]),(bright,bright.Length==0?0:pixels[bright[bright.Length/2]]));
    }

    // Slots are compared with many others, so copy the pixels out once.
    byte[] buffer=[];
    ReadOnlySpan<byte> Cell(Mat frame,Rect area)
    {
        int size=area.Width*area.Height;
        if(buffer.Length<size)buffer=new byte[size];
        for(int y=0;y<area.Height;y++)
            frame.RowSpan<byte>(area.Y+y).Slice(area.X,area.Width).CopyTo(buffer.AsSpan(y*area.Width));
        return buffer.AsSpan(0,size);
    }

    // Most slots hold nothing: each line is one flat shade.
    static bool Empty(Mat frame,int x,int y)
    {
        for(int line=Header;line<70;line+=2)
        {
            var row=frame.RowSpan<byte>(y+line).Slice(x,74);
            for(int i=4;i<70;i+=2)if(Math.Abs(row[i]-row[2])>10)return false;
        }
        return true;
    }

    enum Match {Different,CounterCovered,Unchanged}

    // A cursor or the edge of a tooltip can hide part of a slot. Its last
    // reading only counts while most of the icon still looks the same. An
    // emptied, moved or replaced stack fails this.
    Match Compare(Mat frame,Seen seen,int left,int top)
    {
        var area=new Rect(left,top,seen.Area.Width,seen.Area.Height);
        if(seen.Icon.Length<60||left<0||top<0||area.Right>frame.Width||area.Bottom>frame.Height)return Match.Different;
        var cell=Cell(frame,area);
        var match=Compare(cell,seen,1,0,Tolerance);
        if(match==Match.Unchanged)return match;
        // The screen can also get a little brighter, darker or paler.
        if(Light(cell,seen) is not var (gain,offset))return match;
        var lit=Compare(cell,seen,gain,offset,Tolerance+4);
        return lit>match?lit:match;
    }

    static Match Compare(ReadOnlySpan<byte> cell,Seen seen,double gain,double offset,int tolerance)
    {
        var area=seen.Area;
        var pixels=seen.Pixels;
        Span<int> expected=stackalloc int[256];
        for(int i=0;i<256;i++)expected[i]=(int)Math.Clamp(gain*i+offset,0,255);
        int icon=0,same=0,total=0;
        for(int y=Header;y<area.Height;y+=2)
        {
            for(int at=y*area.Width;at<(y+1)*area.Width;at+=2)
            {
                total++;
                if(Math.Abs(cell[at]-expected[pixels[at]])<=tolerance)same++;
            }
        }
        if(same<.65*total)return Match.Different;
        foreach(int at in seen.Icon)
            if(Math.Abs(cell[at]-expected[pixels[at]])<=tolerance)icon++;
        if(icon<.6*seen.Icon.Length)return Match.Different;
        // Single items have no counter to check.
        if(seen.Tag.Rate.Max==1)return Match.Unchanged;
        for(int y=area.Height-22;y<area.Height-4;y++)
        for(int at=(y+1)*area.Width-38;at<(y+1)*area.Width-3;at++)
            if(Math.Abs(cell[at]-expected[pixels[at]])>tolerance)return Match.CounterCovered;
        return Match.Unchanged;
    }

    // Fit one line through the slot background and the brightest part of the
    // icon. Medians ignore whatever covers less than half of either.
    static (double Gain,double Offset)? Light(ReadOnlySpan<byte> cell,Seen seen)
    {
        var (dark,bright)=seen.Levels.Value;
        if(bright.Was-dark.Was<30)return null;
        static int Now(ReadOnlySpan<byte> cell,int[] points)
        {
            Span<int> counts=stackalloc int[256];
            counts.Clear();
            foreach(int at in points)counts[cell[at]]++;
            int level=0;
            for(int left=points.Length/2;(left-=counts[level])>=0;)level++;
            return level;
        }
        var low=(Was:(double)dark.Was,Now:(double)Now(cell,dark.Points));
        var high=(Was:(double)bright.Was,Now:(double)Now(cell,bright.Points));
        double gain=(high.Now-low.Now)/(high.Was-low.Was);
        double offset=low.Now-gain*low.Was;
        return gain is >=.8 and <=1.25&&Math.Abs(low.Now-low.Was)<=24?(gain,offset):null;
    }

    // Something can cover the corner the rarity is read from. The other one
    // still has to be the shade it was.
    bool SameEdge(Mat frame,Seen seen,Rect area)
    {
        var cell=Cell(frame,area);
        var light=Light(cell,seen)??(1,0);
        foreach(int x in new[]{3,area.Width-9})
        {
            int y=area.Height-5,was=seen.Pixels[y*area.Width+x],now=cell[y*area.Width+x];
            if(Math.Abs(now-was)<=4||Math.Abs(now-light.Gain*was-light.Offset)<=4)return true;
        }
        return false;
    }

    // Scrolling moves a stack along its column, so look for its picture there
    // too. While something covers only the counter, read it again and keep the
    // last count for a moment if that fails.
    public StackTag? Recall(int index,Mat frame,int x,int y,Func<Rect,string?> tier,
        Func<Rect,ItemRate,int> quantity,Func<Rect,Rectangle> place)
    {
        if(Empty(frame,x,y))return null;
        Seen? found=null;
        var match=Match.Different;
        var column=slots[index].Values.Where(s=>Math.Abs(s.Area.X-x)<=1).OrderBy(s=>Math.Abs(s.Area.Y-y)).ToArray();
        foreach(var seen in column)
        {
            var result=Compare(frame,seen,x,y);
            if(result<=match)continue;
            found=seen;match=result;
            if(match==Match.Unchanged)break;
        }
        if(found==null)return null;
        var area=new Rect(x,y,found.Area.Width,found.Area.Height);
        if(tier(area) is {} now?now!=found.Tag.Rate.Tier:!SameEdge(frame,found,area))return null;
        var tag=found.Tag;
        long at=Clock();
        if(match==Match.CounterCovered)
        {
            int count=quantity(area,tag.Rate);
            if(count>0&&!Shortened(tag.Count,count))tag=tag with{Count=count};
            else if(at-found.At>Hold||found.Area.Y!=y&&column.Any(s=>
                s.Tag.Rate==tag.Rate&&s.Tag.Count!=tag.Count))return null;
            else
            {
                Holding=true;
                at=found.At;
            }
        }
        tag=tag with{Slot=place(area)};
        current[(x,y)]=found with{Labelled=true,Tag=tag,At=at};
        return tag;
    }

    // A cursor over the first digits of 13 leaves a 3.
    static bool Shortened(int was,int now)=>was>now&&was.ToString().EndsWith(now.ToString());
    public bool Doubtful(int index,Mat frame,int x,int y,StackTag tag)=>
        slots[index].TryGetValue((x,y),out var seen)&&seen.Tag.Rate==tag.Rate&&Shortened(seen.Tag.Count,tag.Count)&&
        Clock()-seen.At<=Hold&&Compare(frame,seen,x,y)==Match.CounterCovered;

    // Unchanged stacks show that a panel is open while something covers its
    // heading or its dividers.
    public bool Visible(int index,Mat frame)
    {
        var labelled=slots[index].Values.Where(seen=>seen.Labelled).ToArray();
        return labelled.Length>0&&2*labelled.Count(seen=>Compare(frame,seen,seen.Area.X,seen.Area.Y)!=Match.Different)>=labelled.Length;
    }

    // The same visible stacks still add up to the total read before.
    public long? Amount(bool storage,long? amount,StackTag[] tags)
    {
        int index=storage?1:0;
        if(amount is {} value){amounts[index]=(value,tags);return value;}
        return amounts[index] is {} last&&tags.Length>0&&last.Tags.SequenceEqual(tags)?last.Amount:null;
    }
}
