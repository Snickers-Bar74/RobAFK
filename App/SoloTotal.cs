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
    public static long Estimate(long eligible)=>eligible+(eligible+1)/2;
    public long Payout=>Estimate(Eligible);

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

    internal static SoloTotal[] Read(Mat frame,BagLocation bag,bool hasContainer,List<StackTag> tags,StackMatches? matches=null)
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
            if(matches!=null)amount=matches.Amount(storage,amount,tags.Where(t=>(t.Slot.Left<split)==storage).ToArray());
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
            var box=bag.CaptureArea(new Rectangle(right-174,bag.Y-19,174,18));
            totals.Add(new(box,value,eligible,amount==null,storage));
        }
        if(hasContainer)Add(true);
        Add(false);
        return totals.ToArray();
    }

    internal void Draw(Graphics g)
    {
        var state=g.Save();
        // The native amount ends 20px above the first row at 1080p.
        // Clip to the gap even after fractional viewport projection.
        float scale=Bounds.Height/18f;
        g.SetClip(Bounds,CombineMode.Intersect);
        g.TranslateTransform(Bounds.Right,Bounds.Top);
        g.ScaleTransform(scale,scale);
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using var font=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel);
        using var format=new StringFormat(StringFormat.GenericTypographic)
            {Alignment=StringAlignment.Far,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        string text="Solo $"+Payout.ToString("N0",CultureInfo.InvariantCulture);
        using var shadow=new SolidBrush(Color.FromArgb(185,0,0,0));
        using var ink=new SolidBrush(Color.FromArgb(255,217,140));
        g.DrawString(text,font,shadow,0,10,format);
        g.DrawString(text,font,shadow,-1,10,format);
        g.DrawString(text,font,ink,0,8,format);
        g.Restore(state);
    }
}
