using OpenCvSharp;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace RobAFK;

internal readonly record struct SoloTotal(Rectangle Bounds,long Base,long Eligible,bool VisibleOnly,bool Storage)
{
    // The game total can include cash. Only catalogued loot has a fence
    // value. A custom label or price override cannot turn cash into loot.
    // The Ammo group also contains police badges, which are loot. The
    // launcher shell is filed under Valuables. Match IDs, not display names.
    internal static bool Qualifies(ItemCatalog.Entry item)=>
        (item.Group!="Ammo"||item.Key.StartsWith("police_badge_",StringComparison.Ordinal))&&
        !item.Key.StartsWith("grenade_launcher_shell_",StringComparison.Ordinal)&&
        !(item.Group=="Equipment"&&item.Key.StartsWith("vest",StringComparison.Ordinal));
    static readonly Dictionary<string,int> Fence=ItemCatalog.Entries.Where(Qualifies).ToDictionary(i=>i.Key,i=>i.Price);
    public static long Estimate(long balance,long eligible)=>balance+(eligible+1)/2;
    public long Payout=>Estimate(Base,Eligible);

    internal static long? Combined(SoloTotal[] totals,Balances pair)
    {
        long eligible=0;
        foreach(bool storage in new[]{false,true})
        {
            long balance=storage?pair.Nightstand:pair.Bag;
            if(balance==0)continue;
            var panel=totals.FirstOrDefault(t=>t.Storage==storage);
            if(panel.VisibleOnly||panel.Base!=balance)return null;
            eligible+=panel.Eligible;
        }
        return eligible;
    }

    internal static SoloTotal[] Read(Mat frame,BagLocation bag,bool hasContainer,List<StackTag> tags)
    {
        var region=bag.Inventory;
        int split=bag.CaptureArea(new Rectangle(bag.X,bag.Y,1,1)).Left;
        List<SoloTotal> totals=[];
        void Add(bool storage)
        {
            // Read the native dollar amount independently from each panel,
            // even if the other heading is obscured or the grid has scrolled.
            int right=bag.X+(storage?-52:429);
            var amount=WorthReader.Amount(frame,right-region.X,bag.Y-region.Y-35);
            long visible=0,eligible=0;
            foreach(var tag in tags)
            {
                if((tag.Slot.Left<split)!=storage||!tag.CountKnown)continue;
                visible+=tag.Value;
                if(!tag.Rate.Custom&&Fence.TryGetValue(tag.Rate.Key,out int price))
                    eligible+=amount.HasValue?(long)price*tag.Count:tag.Value;
            }
            long value=amount??visible;
            if(value<=0)return;
            // An inconsistent read cannot prove what portion is sellable.
            if(eligible>value)eligible=0;
            var box=bag.CaptureArea(new Rectangle(right-240,bag.Y-82,240,25));
            totals.Add(new(box,value,eligible,amount==null,storage));
        }
        if(hasContainer)Add(true);
        Add(false);
        return totals.ToArray();
    }

    internal void Draw(Graphics g)
    {
        var state=g.Save();
        float scale=Bounds.Height/25f;
        g.TranslateTransform(Bounds.Left,Bounds.Top);
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using var label=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
        using var amount=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
        using var format=new StringFormat(StringFormat.GenericTypographic)
            {LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        string caption=Eligible==0?(VisibleOnly?"Visible · base only":"Solo · base only"):VisibleOnly?"Visible · Solo +50%":
            Eligible<Base?"Solo · visible loot +50%":"Solo +50%";
        string price="$"+Payout.ToString("N0",CultureInfo.InvariantCulture);
        float offset=18+g.MeasureString(caption,label,1000,format).Width;
        float width=offset+g.MeasureString(price,amount,1000,format).Width+10;
        float fit=Math.Min(1,(Bounds.Width/scale-2)/width);
        g.TranslateTransform(Bounds.Width/scale-width*fit-1,0);
        g.ScaleTransform(fit,1);
        using var path=new GraphicsPath();
        path.AddRoundedRectangle(new RectangleF(.5f,.5f,width-1,24),new SizeF(7,7));
        using var fill=new SolidBrush(Color.FromArgb(242,8,24,39));
        using var edge=new Pen(Color.FromArgb(165,132,217,250));
        using var accent=new SolidBrush(Color.FromArgb(148,232,255));
        g.FillPath(fill,path);
        g.DrawPath(edge,path);
        g.DrawString(caption,label,accent,10,12,format);
        g.DrawString(price,amount,Brushes.White,offset,12,format);
        g.Restore(state);
    }
}
