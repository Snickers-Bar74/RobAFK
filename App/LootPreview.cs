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
        void Example(string key,int col,int count)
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
            // The art is sized for this image's 2x scale.
            using(var stream=typeof(LootPreview).Assembly.GetManifestResourceStream("RobAFK.LootArt."+key+".png")!)
            using(var art=new Bitmap(stream))
                g.DrawImage(art,slot.X+(slot.Width-art.Width/2f)/2,slot.Y+(slot.Height-art.Height/2f)/2,art.Width/2f,art.Height/2f);
            if(count>1)
            {
                using var font=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel);
                g.DrawString(count.ToString(),font,Brushes.White,slot.Right-(count>9?22:15),slot.Bottom-19);
            }
        }
        Example("armor_plate_1",0,4);
        Example("bush_drugs_2",1,10);
        Example("laptop_4",2,1);
        Example("gemstone_1",4,1);
        PriceOverlay.Draw(g,tags,full,options);
        using var buffer=new MemoryStream();
        image.Save(buffer,ImageFormat.Png);
        return Convert.ToBase64String(buffer.ToArray());
    }
}
