using OpenCvSharp;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace RobAFK;

internal readonly record struct SoloTotal(Rectangle Bounds,long Base,bool VisibleOnly)
{
    // Apply the bonus once to the panel total. Round half dollars up.
    public long Payout=>Base+(Base+1)/2;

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
            long value=amount??tags.Where(t=>(t.Slot.Left<split)==storage&&t.CountKnown).Sum(t=>t.Value);
            if(value<=0)return;
            var box=bag.CaptureArea(new Rectangle(right-240,bag.Y-82,240,25));
            totals.Add(new(box,value,amount==null));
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
        string caption=VisibleOnly?"Visible · Solo +50%":"Solo +50%";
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
