using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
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

    static void Fold(Graphics g,Rectangle cell,float scale)
    {
        var state=g.Save();
        g.TranslateTransform(cell.Right-21*scale,cell.Top);
        g.ScaleTransform(scale,scale);
        using var shape=new GraphicsPath();
        shape.AddLine(0,0,18,0);
        shape.AddArc(15,0,6,6,270,90);
        shape.AddLine(21,3,21,21);
        shape.CloseFigure();
        using var ink=new SolidBrush(CollectionAccent);
        using var check=new Pen(Color.FromArgb(4,37,42),1.9f){LineJoin=LineJoin.Round};
        g.FillPath(ink,shape);
        g.DrawLines(check,new PointF[]{new(11,6),new(13.6f,8.4f),new(18,3.8f)});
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
        using var family=new FontFamily("Segoe UI Black");
        using var edge=new Pen(Color.FromArgb(255*options.Opacity/100,10,11,13),3){LineJoin=LineJoin.Round};
        using var gold=new SolidBrush(Color.FromArgb(255,212,106));
        foreach(var tag in tags)
        {
            var cell=tag.Slot;
            float scale=cell.Height/(74f*tag.Rate.Rows);
            bool collectible=options.Mark(tag);
            if(collectible)Fold(g,cell,scale);
            if(!options.ShowPrice(tag))continue;
            var accent=options.Accent(tag.Rate.Tier);
            if(options.Pulse&&tag.Rate.Tier=="Exotic")
                accent=Color.FromArgb(160+(int)(95*pulse),accent);
            using var ink=new SolidBrush(accent);
            using var glyphs=new GraphicsPath();
            glyphs.AddString("$"+options.Text(tag,full),family,(int)FontStyle.Regular,
                options.Size,PointF.Empty,StringFormat.GenericTypographic);
            var bounds=glyphs.GetBounds();
            // Fit only the ink, keeping the stroke and optional gold dot clear
            // of the fold, grid gutters and the icon sample at y=17.
            bool valuable=options.Valuable(tag);
            float right=cell.Width/scale-(collectible?21:5)-(valuable?7:0);
            float fit=Math.Min(1,(right-5)/bounds.Width);
            float x=options.Align switch{
                "Right"=>right-bounds.Width*fit,
                "Center"=>(5+right-bounds.Width*fit)/2,
                _=>5};
            var state=g.Save();
            g.SetClip(cell,CombineMode.Intersect);
            g.TranslateTransform(cell.X,cell.Y);
            g.ScaleTransform(scale,scale);
            if(valuable)g.FillEllipse(gold,x+bounds.Width*fit+3,6,4,4);
            g.TranslateTransform(x,Math.Min(4,14.8f-bounds.Height));
            g.ScaleTransform(fit,1);
            g.TranslateTransform(-bounds.Left,-bounds.Top);
            g.DrawPath(edge,glyphs);
            g.FillPath(ink,glyphs);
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

    void InventoryMissed(int revision)
    {
        if(revision!=watch.Revision||quitting||IsDisposed||!watch.Missed(Now,readingStacks))return;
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
                if(previous==null)return;
                InventoryMissed(revision);
                // The stacks can still be in view behind a tooltip.
                if(!readingStacks&&revision==watch.Revision&&watch.StartItems(Now))
                    ReadInventory(target,bounds,revision,previous);
                return;
            }
            if(watch.Bag==null)scrollListening=Input.ListenForScroll(Handle);
            watch.Opened(location,Now);
            if(!readingStacks&&watch.StartItems(Now))ReadInventory(target,bounds,revision,location);
        }
        catch(Exception ex) when(CaptureError(ex))
        {
            if(previous!=null)InventoryMissed(revision);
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
            if(view==null){readingStacks=false;InventoryMissed(revision);return;}
            watch.Confirmed();
            if(view.Unknown.Length>0)unpriced=view.Unknown;
            KeysSeen(view,location,bounds,watch.Scrolled);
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
        catch(Exception ex) when(CaptureError(ex)){readingStacks=false;InventoryMissed(revision);}
        finally{frame?.Dispose();readingStacks=false;}
    }
}
