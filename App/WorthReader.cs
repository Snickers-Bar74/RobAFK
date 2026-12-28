using OpenCvSharp;

namespace RobAFK;

internal sealed record Balances(long Bag,long Nightstand)
{
    public long Total=>Bag+Nightstand;
    public bool Valid()=>Bag is >=0 and <=999999999999 && Nightstand is >=0 and <=999999999999;
}

internal static class WorthReader
{
    // Relative brightness of the fixed-width inventory numerals, 0–9 and two alignments of $.
    // One column of this table is one 8 × 15 glyph at the 1080p reference size.
    internal static readonly string[] Font=[
        "        |        |        |        |        |        |        |        |        |        |   +:   |   :+   |",
        "        |        |        |        |        |        |        |        |        |        |   =+   |   :=   |",
        "  +==+  |   :+.  | :==+.  | +==+.  |   +==  |.=====: |  :+=:  |======= | :==+.  | :==+   | .+==:  |  +=#+  |",
        " +#==#+ |.+=#=.  |:##=#=. |+##=#=  |  .=#=  |:#====: | :##=:  |=====#= |:##=#=. |:##=#+  | =#=##: | +##=#+ |",
        " =#:.#= |:#=#=.  |=#: =#+ |=#:.=#: |  +##=  |:#+     |.=#+    |    +#+ |+#+ =#: |=#+.=#. |:#= +#+ | =#:.=#.|",
        ":#=  =#:|.:.==.  |==. +#+ |++  =#: | .=+#=  |+#+:.   |+#+..   |    =#: |+#+ +#+ |==. +#+ |:#= :== | =#: ==:|",
        ":#=  =#:|  .==.  |    =#: |  :+==. | +#:#=  |+#=#=+  |=#+##+  |   :#=  |:#=:==. |==. +#+ |.##:    | +#=.   |",
        ":#=  =#:|  .==.  |   :#=  | :###:  |.==:#=  |+=++=#: |=#=+=#: |   +#+  | +###:  |=#: =#+ | +##=:  | .=#=+  |",
        ":#=  =#:|  .==.  |  .=#:  |  ++==. |+#::#=  |    +#+ |=#: +#+ |  .==.  |+#=+==. |+#==##+ |  :+##: |  .+=#= |",
        ":#=  =#:|  .==.  |  =#+   |    +#+ |====##= |    +#+ |=#: :#= |  +#=   |=#: +#+ | +===#::|::. +#= |.:: .=#:|",
        ".#=  =#.|  .==.  | +#+    |==  +#+ |====##= |==: +#+ |=#: +#+ |  =#:   |=#: +#+ |   .== :|+#+ :#= |:#=  =#:|",
        " =#++#= |  .==.  |+#=:::: |=#+:=#: |   :#=  |+#+:=#: |+#=:=#: | .#=    |+#+:=#+ | :+=#+  |+#=:+#+ |.=#+:##:|",
        " :=##=: |  .==.  |=#####= |:=###+  |   :#=  |.=###+  | =###+  | +#+    |.=###=  | +##+   | =###=. | :####+ |",
        "  .++:  |   ++   |+++++++ | .++:   |   .++  |  ++:   |  :+:   | ++:    | .++:   | ++:    |  :=+.  |  :+=:  |",
        "        |        |        |        |        |        |        |        |        |        |   =:   |   ++   |",
    ];
    static readonly Reference bag=Heading("bagTitle"),nightstand=Heading("inventory");
    static Reference Heading(string key)=>BuiltInRoom.Default.Map.References.Single(r=>r.Key==key);

    // Capture just the horizontal strip containing both inventory headings.
    public static Rectangle Band(System.Drawing.Size size)
    {
        int top=size.Height,bottom=0;
        foreach(var view in Viewport.Options(size,new(1920,1080)))
        {
            top=Math.Min(top,view.Area.Top+view.Area.Height*120/1080);
            bottom=Math.Max(bottom,view.Area.Top+view.Area.Height*210/1080);
        }
        return Rectangle.FromLTRB(0,top,size.Width,bottom);
    }

    public static Balances? Read(Mat strip,System.Drawing.Size size,out bool open)
    {
        open=false;
        var band=Band(size);
        foreach(var view in Viewport.Options(size,new(1920,1080)))
        {
            int y=view.Area.Top+view.Area.Height*120/1080;
            int h=view.Area.Top+view.Area.Height*210/1080-y;
            using var src=new Mat(strip,new Rect(view.Area.Left,y-band.Top,view.Area.Width,h));
            using var line=new Mat();
            Cv2.Resize(src,line,new OpenCvSharp.Size(1920,90),0,0,InterpolationFlags.Cubic);
            Match Find(Reference r)=>Vision.Find(line,r with{Height=90,Y=r.Y-120,Margin=14});
            var a=Find(bag);
            if(!a.Found)continue;
            var b=Find(nightstand);
            if(!b.Found || Math.Abs(a.Dx-b.Dx)>3 || Math.Abs(a.Dy-b.Dy)>3)continue;
            open=true;
            if(Amount(line,1545+a.Dx,37+a.Dy) is {} carried &&
               Amount(line,1064+b.Dx,37+b.Dy) is {} stored)
                return new(carried,stored);
        }
        return null;
    }

    // Read from the right edge. Each group of three adds a 4.5 px separator.
    // Reject the entire pair if a symbol is missing, obscured or ambiguous.
    internal static long? Amount(Mat line,int right,int top)
    {
        long value=0,place=1;
        int previous=-1;
        for(int count=0;count<=12;count++)
        {
            int end=right-count*8-(int)Math.Round(Math.Max(0,count-1)/3*4.5);
            if(count>0 && BestMatch(line,end-8,top,10,2).Best>.84 && Blank(line,end-14,top,5))
                return count>1 && previous==0?null:value;
            if(count==12)return null;
            if(count>0 && count%3==0)
            {
                if(!Blank(line,end-4,top,4,9)||Blank(line,end-4,top+10,4,4))return null;
                end=right-count*8-(int)Math.Round(count/3*4.5);
            }
            var match=BestMatch(line,end-8,top);
            if(match.Best<.82||match.Margin<.035)return null;
            previous=match.Glyph;
            value+=previous*place;
            place*=10;
        }
        return null;
    }

    static bool Blank(Mat line,int x,int y,int width,int height=15)
    {
        using var area=new Mat(line,new Rect(x,y,width,height));
        Cv2.MinMaxLoc(area,out double low,out double high);
        return high-low<63;
    }

    // Build the masks once. Each offset shares one pixel sample and
    // variance calculation across all ten candidate digits.
    sealed record Mask(int[] Data,double Sum,double Variance);
    static readonly Mask[] Masks=Enumerable.Range(0,12).Select(glyph=>{
        var data=Font.SelectMany(row=>row.Substring(9*glyph,8).Select(c=>" .:+=#".IndexOf(c))).ToArray();
        double sum=data.Sum();
        return new Mask(data,sum,data.Sum(n=>n*n)-sum*sum/120);
    }).ToArray();

    internal static (int Glyph,double Best,double Margin) BestMatch(Mat line,int x,int y,int start=0,int count=10)
    {
        Span<byte> source=stackalloc byte[150];
        for(int row=0;row<15;row++)
            line.RowSpan<byte>(y+row).Slice(x-1,10).CopyTo(source.Slice(row*10));
        Span<int> pixels=stackalloc int[120];
        Span<double> scores=stackalloc double[count];
        scores.Clear();
        for(int offset=-2;offset<=2;offset++)
        {
            int sum=0,squares=0;
            int left=offset/2,right=left+offset%2;
            // Doubled pixel values preserve half-pixel offsets without rounding.
            for(int j=0;j<15;j++)
            for(int i=0;i<8;i++)
            {
                int pos=10*j+i+1;
                int p=source[pos+left]+source[pos+right];
                pixels[j*8+i]=p;
                sum+=p;squares+=p*p;
            }
            double variance=squares-(double)sum*sum/120;
            if(variance<=120*40*40)continue;
            for(int glyph=0;glyph<count;glyph++)
            {
                var mask=Masks[start+glyph];
                int dot=0;
                for(int i=0;i<120;i++)dot+=pixels[i]*mask.Data[i];
                double similarity=(dot-sum*mask.Sum/120)/Math.Sqrt(variance*mask.Variance);
                scores[glyph]=Math.Max(scores[glyph],similarity);
            }
        }
        int winner=0;
        double best=0,runnerUp=0;
        for(int i=0;i<count;i++)
        {
            if(scores[i]>best){runnerUp=best;best=scores[i];winner=i;}
            else runnerUp=Math.Max(runnerUp,scores[i]);
        }
        return (start+winner,best,best-runnerUp);
    }
}
