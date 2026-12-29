using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RobAFK;

// Offline example slots. Use the user's price overrides and the actual overlay
// renderer, without capturing the game or changing the live settings.
internal static class LootPreview
{
    public static string Render(PriceBook book,LootOptions options,bool full)
    {
        using var image=new Bitmap(764,156,PixelFormat.Format32bppPArgb);
        using var g=Graphics.FromImage(image);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(2,2);
        var tags=new List<StackTag>();
        void Example(string key,int col,int count,Action<Graphics> draw)
        {
            var item=book.Items.Single(i=>i.Key==key);
            var slot=new Rectangle(3+76*col,3,76*item.Cols-4,72);
            tags.Add(new(slot,count,item));
            using var path=new GraphicsPath();
            path.AddRoundedRectangle(slot,new Size(5,5));
            var accent=PriceBook.Default.Overlay.Accent(item.Tier);
            using var bg=new LinearGradientBrush(slot,Color.FromArgb(28,29,33),
                Color.FromArgb(accent.R/3,accent.G/3,accent.B/3),90f);
            g.FillPath(bg,path);
            var state=g.Save();
            g.TranslateTransform(slot.X+slot.Width/2,slot.Y+37);
            draw(g);
            g.Restore(state);
            if(count>1)
            {
                using var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
                g.DrawString(count.ToString(),font,Brushes.White,slot.Right-(count>9?22:15),slot.Bottom-19);
            }
        }
        Example("armor_plate_1",0,4,p=>{
            p.RotateTransform(27);
            Point[] plate=[new(-16,-14),new(-9,-23),new(9,-23),new(16,-14),new(16,19),new(12,23),new(-12,23),new(-16,19)];
            using var metal=new LinearGradientBrush(new Rectangle(-17,-24,34,48),Color.Gray,Color.FromArgb(28,29,30),35f);
            p.FillPolygon(metal,plate);p.DrawPolygon(Pens.Black,plate);
            for(int i=0;i<3;i++)p.DrawLine(Pens.Silver,-7,-6+i*3,i==2?2:7,-6+i*3);
        });
        Example("bush_drugs_2",1,10,p=>{
            p.RotateTransform(20);
            using var foil=new LinearGradientBrush(new Rectangle(-19,-24,38,48),Color.Gainsboro,Color.DimGray,25f);
            p.FillRectangle(foil,-19,-24,38,48);p.DrawRectangle(Pens.Black,-19,-24,38,48);
            p.FillRectangle(Brushes.DarkOliveGreen,-16,-11,32,32);
            var dots=new Random(17);
            for(int i=0;i<180;i++)p.FillEllipse(i%2==0?Brushes.OliveDrab:Brushes.DarkKhaki,dots.Next(-15,14),dots.Next(-10,19),2,2);
            p.DrawLine(Pens.Black,-18,-21,18,-21);
            p.DrawLine(Pens.Gray,-18,-17,18,-17);
        });
        Example("laptop_4",2,1,p=>{
            p.RotateTransform(-9);
            using var frame=new GraphicsPath();
            frame.AddRoundedRectangle(new Rectangle(-39,-19,78,39),new Size(4,4));
            p.FillPath(Brushes.Silver,frame);p.DrawPath(Pens.Black,frame);
            p.FillRectangle(Brushes.Black,-36,-16,72,32);
            using var screen=new LinearGradientBrush(new Rectangle(-34,-15,68,30),Color.FromArgb(18,25,39),Color.SlateBlue,28f);
            p.FillRectangle(screen,-34,-15,68,30);
            p.FillPolygon(Brushes.LightGray,new Point[]{new(-39,19),new(39,19),new(45,24),new(-45,24)});
            p.FillRectangle(Brushes.DimGray,-44,24,88,2);
            p.FillRectangle(Brushes.Gray,-6,20,12,2);
        });
        Example("lottery_ticket_jackpot_1",4,1,p=>{
            p.RotateTransform(31);
            p.FillRectangle(Brushes.Goldenrod,-14,-23,28,46);p.DrawRectangle(Pens.Black,-14,-23,28,46);
            p.FillRectangle(Brushes.Firebrick,-12,-15,24,32);
            using var type=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
            p.DrawString("777",type,Brushes.Wheat,-12,-8);
            for(int i=-10;i<=10;i+=4)p.DrawLine(Pens.Black,i,-21,i,-18);
        });
        PriceOverlay.Draw(g,tags,full,options);
        using var buffer=new MemoryStream();
        image.Save(buffer,ImageFormat.Png);
        return Convert.ToBase64String(buffer.ToArray());
    }
}
