using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RobAFK;

internal sealed class PriceOverlay():LayeredOverlay("RobAFK stack values")
{
    StackTag[] shown=[];
    SoloTotal[] shownTotals=[];
    Rectangle region;
    internal OverlayBackground? Background {get;private set;}

    internal override void Hide()
    {
        Background=null;
        shown=[];
        shownTotals=[];
        base.Hide();
    }

    bool fullAmounts;
    LootOptions? shownOptions;
    static readonly LootOptions Defaults=new();
    static readonly Color CollectionAccent=Color.FromArgb(98,234,244);

    static void Highlight(Graphics g,Rectangle r,float scale,Color color,int alpha)
    {
        using var outline=new GraphicsPath();
        float inset=Math.Max(.7f,.95f*scale);
        outline.AddRoundedRectangle(new RectangleF(r.X+inset,r.Y+inset,r.Width-2*inset,r.Height-2*inset),
            new SizeF(5*scale,5*scale));
        using var glow=new Pen(Color.FromArgb(alpha/6,color),3*scale);
        using var stroke=new Pen(Color.FromArgb(alpha,color),Math.Max(1.1f,1.45f*scale));
        // Keep the two-pixel gutters clear when the next capture includes the overlay.
        var state=g.Save();
        g.SetClip(r,CombineMode.Intersect);
        g.DrawPath(glow,outline);
        g.DrawPath(stroke,outline);
        g.Restore(state);
    }

    static void Bookmark(Graphics g,Rectangle cell,float scale)
    {
        // Keep the edges used for rarity detection and the stack count clear.
        var state=g.Save();
        g.TranslateTransform(cell.Left+11*scale,cell.Bottom-19*scale);
        g.ScaleTransform(scale,scale);
        PointF[] shape=[new(0,0),new(11,0),new(11,14),new(5.5f,10),new(0,14)];
        using var outline=new Pen(Color.FromArgb(220,4,17,23),2.4f){LineJoin=LineJoin.Round};
        using var ink=new SolidBrush(CollectionAccent);
        g.DrawPolygon(outline,shape);
        g.FillPolygon(ink,shape);
        g.Restore(state);
    }

    // Only abbreviate amounts expressible exactly with one decimal place.
    internal static string Amount(long amount,bool full)
    {
        if(!full)
        {
            if(amount>=1000000&&amount%100000==0)
                return (amount/1000000m).ToString("0.#",CultureInfo.InvariantCulture)+"M";
            if(amount>=1000&&amount%100==0)
                return (amount/1000m).ToString("0.#",CultureInfo.InvariantCulture)+"K";
        }
        return amount.ToString("N0",CultureInfo.InvariantCulture);
    }

    internal static void Draw(Graphics g,IEnumerable<StackTag> tags,bool full=false,LootOptions? options=null,float pulse=1)
    {
        options??=Defaults;
        var original=g.Save();
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        using var format=new StringFormat(StringFormat.GenericTypographic)
            {Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap};
        using var digits=new SolidBrush(Color.FromArgb(248,250,252));
        foreach(var tag in tags)
        {
            var cell=tag.Slot;
            float scale=cell.Height/(74f*tag.Rate.Rows);
            var accent=options.Accent(tag.Rate.Tier);
            bool collectible=options.Mark(tag),show=options.ShowPrice(tag);
            if(collectible)Bookmark(g,cell,scale);
            if(show&&options.Pulse&&tag.Rate.Tier=="Exotic")
                Highlight(g,cell,scale,accent,95+(int)(155*pulse));
            else if(show&&options.Valuable(tag))
                Highlight(g,cell,scale,Color.FromArgb(255,212,106),215);
            else if(collectible)
                Highlight(g,cell,scale,CollectionAccent,235);
            if(!show)continue;
            var text=options.Text(tag,full);
            // Keep the badge above the icon sample, including at the largest font size.
            int height=Math.Max(11,(int)Math.Round(Math.Min(16,options.Size+4)*scale));
            float fontSize=Math.Max(9,MathF.Round(options.Size*scale));
            using var font=new Font("Segoe UI",fontSize,FontStyle.Bold,GraphicsUnit.Pixel);
            float dollar=g.MeasureString("$",font,1000,format).Width;
            float width=dollar+g.MeasureString(text,font,1000,format).Width;
            int pad=(int)Math.Round(6*scale);
            int box=Math.Min(cell.Width-4,(int)Math.Ceiling(width)+pad*2);
            int left=options.Align switch{"Left"=>cell.Left+2,"Right"=>cell.Right-2-box,_=>cell.X+(cell.Width-box)/2};
            // At 720p the minimum badge height already fills the space above
            // the icon sample. An extra pixel here can obscure the next scan.
            int top=cell.Top+Math.Max(0,Math.Min((int)Math.Round(scale),(int)Math.Round(17*scale)-height));
            var rect=new RectangleF(left+.5f,top+.5f,box-1,height-1);
            using var shape=new GraphicsPath();
            float radius=Math.Max(3,5*scale);
            shape.AddRoundedRectangle(rect,new SizeF(radius,radius));
            using var fill=new LinearGradientBrush(rect,
                Color.FromArgb(249*options.Opacity/100,12+accent.R/9,13+accent.G/9,16+accent.B/9),
                Color.FromArgb(244*options.Opacity/100,9,12,17),90f);
            using var edge=new Pen(Color.FromArgb(137,accent),Math.Max(1,scale*.85f));
            using var ink=new SolidBrush(accent);
            g.FillPath(fill,shape);
            g.DrawPath(edge,shape);
            var state=g.Save();
            float factor=Math.Min(1f,(box-5*scale)/width);
            g.TranslateTransform(left+(box-width*factor)/2f,top+height/2f);
            g.ScaleTransform(factor,1);
            g.DrawString("$",font,ink,0,0,format);
            g.DrawString(text,font,digits,dollar,0,format);
            g.Restore(state);
        }
        g.Restore(original);
    }

    internal static byte[] Render(Rectangle region,StackTag[] tags,bool full,LootOptions options,float pulse,SoloTotal[]? totals=null)
    {
        using var image=new Bitmap(region.Width,region.Height,PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(image))
        {
            g.TranslateTransform(-region.X,-region.Y);
            Draw(g,tags,full,options,pulse);
            if(totals!=null)foreach(var total in totals)total.Draw(g);
        }
        var data=image.LockBits(new(Point.Empty,image.Size),ImageLockMode.ReadOnly,image.PixelFormat);
        try
        {
            var buffer=new byte[data.Stride*image.Height];
            Marshal.Copy(data.Scan0,buffer,0,buffer.Length);
            return buffer;
        }
        finally{image.UnlockBits(data);}
    }

    internal void Display(StackTag[] tags,Point origin,bool full=false,LootOptions? options=null,
        OpenCvSharp.Mat? frame=null,Rectangle capture=default,SoloTotal[]? totals=null)
    {
        totals??=[];
        if(tags.Length==0&&totals.Length==0){Hide();return;}
        options??=Defaults;
        bool animate=options.Pulse&&tags.Any(t=>t.Rate.Tier=="Exotic"&&options.ShowPrice(t));
        bool changed=options!=shownOptions||full!=fullAmounts||!tags.SequenceEqual(shown)||!totals.SequenceEqual(shownTotals);
        if(animate||changed)
        {
            region=tags.Select(t=>t.Slot).Concat(totals.Select(t=>t.Bounds)).Aggregate(Rectangle.Union);
            var buffer=Render(region,tags,full,options,animate?(float)(.5+.5*Math.Sin(Environment.TickCount64*.003)):1,totals);
            if(changed)Background=frame==null||tags.Length==0?null:new OverlayBackground(frame,capture,region,tags,buffer);
            Upload(buffer,region.Size,new Point(origin.X+region.X,origin.Y+region.Y));
            shown=tags;shownTotals=totals;fullAmounts=full;shownOptions=options;
        }
        ShowAt(new(origin.X+region.X,origin.Y+region.Y));
    }
}

sealed partial class Popup
{
    readonly string pricesFile;
    PriceBook prices=PriceBook.Default;
    ItemRate[] unpriced=[];
    PriceOverlay? priceOverlay;
    bool readingStacks,priceFailed,damagedPriceFile,shortcutDown,pricesHidden;
    readonly System.Windows.Forms.Timer stackTimer=new(){Interval=15};
    readonly InventoryWatch watch=new();
    bool readingTitle,scrollListening;
    nint priceWindow;
    (nint Window,uint Pid) priceTarget;
    Rectangle priceBounds;
    string pricesWarning="";

    void LoadPrices()
    {
        try{prices=PriceBook.Load(pricesFile);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException or OpenCvSharp.OpenCVException)
        {
            damagedPriceFile=true;
            pricesWarning="Couldn’t load stack prices. Saving will back up the existing file.";
        }
    }
    void PostPrices(bool saved=false)=>Post(new{type="prices",prices,unpriced,pricesWarning,pricesHidden,saved});

    void ChangePrices(JsonElement msg)
    {
        var op=msg.GetProperty("op").GetString();
        if(op=="list"){PostPrices();return;}
        PriceBook next;
        if(op is "preview" or "style")
        {
            var options=msg.GetProperty("options").Deserialize<LootOptions>(Json)??throw new InvalidDataException();
            options.Validate();
            bool full=msg.GetProperty("full").GetBoolean();
            if(op=="preview")
            {
                Post(new{type="lootPreview",seq=msg.GetProperty("seq").GetInt32(),png=LootPreview.Render(prices,options,full)});
                return;
            }
            next=prices with{Overlay=options,FullAmounts=full};
        }
        else if(op=="format")next=prices with{FullAmounts=msg.GetProperty("full").GetBoolean()};
        else if(op=="toggle")next=prices with{Enabled=msg.GetProperty("enabled").GetBoolean()};
        else
        {
            var id=msg.GetProperty("id").GetString();
            var item=prices.Items.Concat(unpriced).FirstOrDefault(i=>i.Id==id)
                ??throw new InvalidDataException("Open your Bag again to refresh this item.");
            next=op switch
            {
                "save"=>prices.Update(item,msg.GetProperty("name").GetString()??"",msg.GetProperty("price").GetInt32()),
                "remove" when item.Custom=>prices with{Items=prices.Items.Where(i=>i.Id!=id).ToArray()},
                "reset" when !item.Custom=>prices.Update(item,item.Name,PriceBook.Default.Items.Single(i=>i.Id==id).Price),
                _=>throw new InvalidDataException("Unknown price action.")
            };
        }
        if(damagedPriceFile&&File.Exists(pricesFile))File.Copy(pricesFile,pricesFile+"."+DateTime.UtcNow.Ticks+".bak");
        File.WriteAllBytes(pricesFile+".tmp",JsonSerializer.SerializeToUtf8Bytes(next,Json));
        File.Move(pricesFile+".tmp",pricesFile,true);
        StopScroll();
        watch.Reset();
        prices=next;
        pricesHidden=false;
        unpriced=unpriced.Where(u=>!prices.Items.Any(i=>i.Id==u.Id)).ToArray();
        priceOverlay?.Hide();
        pricesWarning="";priceFailed=false;damagedPriceFile=false;
        PostPrices(true);
    }

    void StopScroll()
    {
        if(!scrollListening)return;
        if(capture==null)Input.ListenForScroll(0);
        scrollListening=false;
    }

    void StopWatching()
    {
        StopScroll();
        if(!stackTimer.Enabled)return;
        stackTimer.Stop();
        priceOverlay?.Hide();
        watch.Reset();
        shortcutDown=false;
    }

    void StackTick(long now)
    {
        if(!prices.Enabled||priceFailed||checking||game is not RobRun||quitting||Busy)
        {
            StopWatching();
            return;
        }
        nint foreground=Input.GetForegroundWindow();
        if(priceWindow!=foreground)
        {
            StopWatching();
            priceWindow=foreground;
            priceTarget=Input.ForegroundGame(foreground);
        }
        if(!Input.Focused(priceTarget)||GameFrame.ScreenBounds(foreground) is not {} bounds)
        {
            StopWatching();
            return;
        }
        if(bounds!=priceBounds)
        {
            StopWatching();
            priceBounds=bounds;
        }
        if(!stackTimer.Enabled)stackTimer.Start();
        bool held=Input.PriceShortcutHeld();
        if(held&&!shortcutDown)
        {
            StopScroll();
            pricesHidden=!pricesHidden;
            priceOverlay?.Hide();
            watch.Reset();
            Post(new{type="lootHidden",pricesHidden});
        }
        shortcutDown=held;
        if(pricesHidden)return;
        if(watch.KeyChange(now,Input.InventoryKeys()))
        {
            StopScroll();
            priceOverlay?.Hide();
        }
        if(readingTitle||!watch.ProbeDue(now))return;
        watch.StartedProbe(now);
        // ReadRegion verifies the heading itself. Avoid a second screen
        // capture on item ticks, but keep checking for close during long scans.
        if(!readingStacks&&watch.Bag is {} bag&&watch.StartItems(now))
            ReadInventory(priceTarget,bounds,watch.Revision,bag);
        else ProbeInventory(priceTarget,bounds,watch.Revision);
    }

    bool StillWatching((nint Window,uint Pid) target,Rectangle bounds,int revision)=>
        !quitting&&!IsDisposed&&!Busy&&!pricesHidden&&prices.Enabled&&!priceFailed&&
        revision==watch.Revision&&Input.Focused(target)&&GameFrame.ScreenBounds(target.Window)==bounds;

    static bool CaptureError(Exception ex)=>ex is InvalidOperationException or ExternalException
        or ArgumentException or OpenCvSharp.OpenCVException;

    void InventoryGone(int revision)
    {
        if(revision!=watch.Revision||quitting||IsDisposed)return;
        StopScroll();
        watch.Closed(Now);
        priceOverlay?.Hide();
    }

    async void ProbeInventory((nint Window,uint Pid) target,Rectangle bounds,int revision)
    {
        readingTitle=true;
        var previous=watch.Bag;
        try
        {
            var location=await Task.Run(()=>{
                if(previous!=null)
                {
                    using var patch=GameFrame.Grab(target,previous.CaptureArea(previous.Heading));
                    return StackReader.StillOpen(patch,previous)?previous:null;
                }
                using var header=GameFrame.Grab(target,WorthReader.Band(bounds.Size));
                return StackReader.Locate(header,bounds.Size);
            });
            if(!StillWatching(target,bounds,revision))return;
            if(location==null)
            {
                if(previous!=null)InventoryGone(revision);
                return;
            }
            if(watch.Bag==null)scrollListening=Input.ListenForScroll(Handle);
            watch.Opened(location,Now);
            if(!readingStacks&&watch.StartItems(Now))ReadInventory(target,bounds,revision,location);
        }
        catch(Exception ex) when(CaptureError(ex))
        {
            if(previous!=null)InventoryGone(revision);
        }
        finally{readingTitle=false;}
    }

    async void ReadInventory((nint Window,uint Pid) target,Rectangle bounds,int revision,BagLocation location)
    {
        var current=prices;
        var matches=watch.Matches;
        var effect=displayFilter.Active;
        var background=priceOverlay?.Background;
        var capture=location.CaptureArea(location.Inventory);
        OpenCvSharp.Mat? frame=null;
        readingStacks=true;
        try
        {
            var view=await Task.Run(()=>{
                frame=GameFrame.Grab(target,capture,color:true);
                background?.Restore(frame,capture);
                return StackReader.ReadRegion(frame,location,current,effect,matches);
            });
            if(!StillWatching(target,bounds,revision))return;
            if(view==null){InventoryGone(revision);return;}
            if(view.Unknown.Length>0)unpriced=view.Unknown;
            if(view.Tags.Length==0&&view.Totals.Length==0){priceOverlay?.Hide();return;}
            try
            {
                priceOverlay??=new();
                priceOverlay.Display(view.Tags,bounds.Location,current.FullAmounts,current.Overlay,frame,capture,view.Totals);
            }
            catch(Exception)
            {
                priceOverlay?.Dispose();priceOverlay=null;priceFailed=true;
                pricesWarning="Windows couldn’t show stack prices. Use borderless mode and toggle the overlay again.";
                PostPrices();
            }
        }
        catch(Exception ex) when(CaptureError(ex)){InventoryGone(revision);}
        finally{frame?.Dispose();readingStacks=false;}
    }
}
