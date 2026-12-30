using RobAFK;
using OpenCvSharp;

// Things that used to make labels flicker or go missing while the stacks
// themselves had not changed.
internal static class SteadyTests
{
    static readonly System.Drawing.Size Size=new(1920,1080);
    static readonly BagLocation Bag=new(Viewport.Options(Size,Size).Single(),1116,192);
    static readonly PriceBook Book=PriceBook.Default;

    static Mat Frame()
    {
        var frame=new Mat(1080,1920,MatType.CV_8UC3,Scalar.All(58));
        var title=BuiltInRoom.Default.Map.References.Single(r=>r.Key=="bagTitle");
        using var heading=Cv2.ImDecode(Convert.FromBase64String(title.Png),ImreadModes.Color);
        using var roi=new Mat(frame,new Rect(title.X,title.Y,title.W,title.H));
        heading.CopyTo(roi);
        return frame;
    }

    static void Slot(Mat frame,int x,int y,ItemRate? item)
    {
        (int B,int G,int R) low=item?.Tier switch{"Common"=>(55,55,55),"Uncommon"=>(39,75,45),"Epic"=>(109,57,98),_=>(44,44,44)};
        for(int row=0;row<74;row++)
        {
            double k=item==null?1:Math.Pow(row/71d,.85);
            Cv2.Line(frame,new OpenCvSharp.Point(x,y+row),new OpenCvSharp.Point(x+73,y+row),
                new Scalar(38+(low.B-38)*k,38+(low.G-38)*k,38+(low.R-38)*k));
        }
        if(item==null)return;
        using var icon=item.Decode();
        using var color=icon.CvtColor(ColorConversionCodes.GRAY2BGR);
        using var center=new Mat(frame,new Rect(x+10,y+17,54,36));
        color.CopyTo(center);
    }

    static void Digit(Mat frame,int x,int y,int value)
    {
        for(int row=0;row<15;row++)
        for(int col=0;col<8;col++)
        {
            byte v=(byte)(50+37*" .:+=#".IndexOf(WorthReader.Font[row][value*9+col]));
            frame.Set(y+53+row,x+62+col,new Vec3b(v,v,v));
        }
    }

    static StackTag[]? Read(Mat frame,StackMatches? matches=null)
    {
        var r=Bag.Inventory;
        using var crop=new Mat(frame,new Rect(r.X,r.Y,r.Width,r.Height));
        return StackReader.ReadRegion(crop,Bag,Book,null,matches)?.Tags;
    }

    static string Text(StackTag[]? tags)=>tags==null?"closed":string.Join(" ",tags.Select(t=>$"{t.Slot.X},{t.Slot.Y}:{t.Rate.Key}x{t.Count}"));

    public static void Run(Action<bool,string> check)
    {
        ItemRate Item(string key)=>Book.Items.Single(i=>i.Key==key);
        var items=new[]{Item("bush_drugs_1"),Item("bush_drugs_2"),Item("rifle_ammo_1"),Item("flash_grenade_1")};
        void Fill(Mat frame,int offset)
        {
            for(int row=offset==0?0:-1;row<9;row++)
            for(int col=0;col<6;col++)
            {
                int y=192+offset+76*row;
                if(y<192||y+74>876)continue;
                Slot(frame,1116+76*col,y,row is 0 or 2&&col<4?items[col]:null);
                if(row is 0 or 2&&col<4)Digit(frame,1116+76*col,y,col+2);
            }
        }
        using var frame=Frame();
        Fill(frame,0);
        var baseline=Read(frame)!;
        check(baseline.Length==8&&baseline.Take(4).Select(t=>(t.Rate.Key,t.Count)).SequenceEqual(items.Select((t,i)=>(t.Key,i+2))),
            "colour fixture reads four items in two rows");
        foreach(var (gain,shift) in new[]{(1d,-6),(1d,-4),(1d,4),(1d,6),(1d,10),(.94,0),(1.06,0)})
        {
            using var lit=new Mat();
            frame.ConvertTo(lit,-1,gain,shift);
            if(!baseline.SequenceEqual(Read(lit)!))throw new Exception($"Labels changed at gain {gain}, shift {shift}: {Text(Read(lit))}");
        }
        check(true,"small brightness changes neither hide nor relabel a stack");

        var session=new StackMatches();
        Read(frame,session);
        foreach(int offset in new[]{12,30,45,64})
        {
            using var scrolled=Frame();
            Fill(scrolled,offset);
            var moved=Read(scrolled)!;
            if(!moved.Select(t=>(t.Slot.X,t.Slot.Y-offset,t.Rate.Key,t.Count)).SequenceEqual(baseline.Select(t=>(t.Slot.X,t.Slot.Y,t.Rate.Key,t.Count))))
                throw new Exception($"Scrolled Bag at {offset}: {Text(moved)}");
            if(!moved.SequenceEqual(Read(scrolled,session)!))throw new Exception($"Scrolled Bag at {offset} kept labels from its last position");
        }
        check(true,"a Bag scrolled by part of a row keeps its labels aligned");

        var matches=new StackMatches();
        Read(frame,matches);
        using(var pointer=frame.Clone())
        {
            // Over the corner the rarity is read from, and part of the icon.
            Cv2.Rectangle(pointer,new Rect(1118,250,16,18),Scalar.White,-1);
            Cv2.Rectangle(pointer,new Rect(1118+76,192+20,14,20),Scalar.White,-1);
            check(Read(pointer)!.Length<8&&baseline.SequenceEqual(Read(pointer,matches)!),
                "a pointer over part of a slot keeps its verified label");
        }
        using(var hidden=frame.Clone())
        {
            Cv2.Rectangle(hidden,new Rect(1140,215,50,50),Scalar.White,-1);
            check(Read(hidden,matches)!.All(t=>t.Slot.X!=1116||t.Slot.Y!=192),"an unreadable count is not guessed");
            using var moving=frame.Clone();
            Cv2.Rectangle(moving,new Rect(1118,250,16,18),Scalar.White,-1);
            check(baseline.SequenceEqual(Read(moving,matches)!),"a pointer crossing a slot brings its label back as soon as the stack is clear");
        }
        using(var covered=frame.Clone())
        {
            Cv2.Rectangle(covered,new Rect(1100,140,90,45),Scalar.All(70),-1);
            check(Read(covered)==null&&baseline.SequenceEqual(Read(covered,matches)!),
                "a tooltip over the heading does not close an open Bag");
            Cv2.Rectangle(covered,new Rect(1100,190,480,690),Scalar.All(58),-1);
            check(Read(covered,matches)==null,"a covered heading without the same stacks is closed");
        }
        Read(frame,matches);
        using(var changed=frame.Clone())
        {
            Digit(changed,1116,192,7);
            Slot(changed,1116+76,192,null);
            Slot(changed,1116+152,192,items[0]);
            Digit(changed,1116+152,192,4);
            var now=Read(changed,matches)!;
            check(now.Length==7&&now[0].Count==7&&now.All(t=>t.Slot.X!=1192||t.Slot.Y!=192)&&now[1].Rate.Key=="bush_drugs_1",
                "a taken, split or replaced stack is never held over");
        }
        Read(frame,matches);
        using(var tooltip=frame.Clone())
        {
            Cv2.Rectangle(tooltip,new Rect(1110,185,170,95),Scalar.All(59),-1);
            check(Read(tooltip,matches)!.All(t=>t.Slot.Y!=192||t.Slot.X>=1268),"a slot hidden by a tooltip has no label on top of it");
        }

        Later(frame,baseline,items,check);
        Reading(frame,check);
        foreach(int step in new[]{3,5,8,12,-4})
        {
            using var here=Frame();
            using var there=Frame();
            Fill(here,30);
            Fill(there,30-step);
            if(!Rescrolls(here,there))throw new Exception($"Old labels hid stacks after scrolling by {step}");
        }
        check(true,"labels left behind by a scroll do not hide the stacks under them");

        var wallet=ItemCatalog.Entries.Single(e=>e.Key=="crypto_wallet");
        var same=ItemCatalog.Entries.Where(e=>e.Tier==wallet.Tier&&e.Signature.AsSpan().SequenceEqual(wallet.Signature)).ToArray();
        using(var shared=frame.Clone())
        {
            Slot(shared,1116,192,items[0]);
            using(var icon=Picture(wallet.Signature))
            using(var dest=new Mat(shared,new Rect(1123,209,60,36)))icon.CopyTo(dest);
            Digit(shared,1116,192,3);
            check(wallet.Tier==items[0].Tier&&same.Length==3&&same.All(e=>e.Price==wallet.Price)&&
                Read(shared)![0] is {Rate.Key:"crypto_wallet",Count:3},
                "a crypto wallet is read although two upgrades share its picture and price");
        }
    }

    static void Later(Mat frame,StackTag[] baseline,ItemRate[] items,Action<bool,string> check)
    {
        long now=0;
        var matches=new StackMatches{Clock=()=>now};
        using var tens=frame.Clone();
        Digit(tens,1260,192,1);
        var full=Read(tens,matches)!;
        check(full[2].Count==14,"a two digit count is read");
        using(var pointer=tens.Clone())
        {
            Cv2.Rectangle(pointer,new Rect(1268+52,192+52,22,20),Scalar.White,-1);
            check(!full.SequenceEqual(Read(pointer)!)&&full.SequenceEqual(Read(pointer,matches)!),"a pointer over the count keeps it for a moment");
            now=1100;
            check(Read(pointer,matches)!.All(t=>t.Slot!=full[2].Slot),"a count that stays covered is dropped, also on a still screen");
        }
        check(full.SequenceEqual(Read(tens,matches)!),"the label is back once the count is clear");
        using(var partial=tens.Clone())
        {
            Cv2.Rectangle(partial,new Rect(1268+50,192+52,12,18),Scalar.All(50),-1);
            check(Read(partial)![2].Count==4&&full.SequenceEqual(Read(partial,matches)!),"half a covered count is not taken for a smaller stack");
            now=2300;
            check(Read(partial,matches)![2].Count==4,"a stack that did get smaller shows its new count");
        }

        var session=new StackMatches();
        Read(frame,session);
        using(var red=new Mat(frame.Size(),frame.Type(),new Scalar(20,20,160)))
        using(var flash=new Mat())
        {
            Cv2.AddWeighted(frame,.88,red,.12,0,flash);
            check(baseline.SequenceEqual(Read(flash,session)!),"a damage flash does not hide the labels");
            using(var pointer=flash.Clone())
            {
                Cv2.Rectangle(pointer,new Rect(1118+76,192+20,14,20),Scalar.White,-1);
                check(Read(pointer)!.Length<8&&baseline.SequenceEqual(Read(pointer,session)!),"nor does a flash while the pointer is on a slot");
            }
            foreach(double gain in new[]{.82,.86,1.14,1.18})
            {
                using var pointer=new Mat();
                frame.ConvertTo(pointer,-1,gain,0);
                Cv2.Rectangle(pointer,new Rect(1118+76,192+20,14,20),Scalar.White,-1);
                if(!baseline.SequenceEqual(Read(pointer,session)!))throw new Exception($"Labels changed under a pointer at gain {gain}: {Text(Read(pointer,session))}");
            }
            check(true,"a pointer on a slot keeps its label while the light changes");
            using var taken=frame.Clone();
            Slot(taken,1116,192,null);
            Slot(taken,1192,192,items[0]);
            Digit(taken,1192,192,3);
            Cv2.AddWeighted(taken,.88,red,.12,0,flash);
            check(Read(flash,session)!.All(t=>t.Slot.Y!=192||t.Slot.X!=1116&&(t.Slot.X!=1192||t.Rate==items[0])),
                "a stack taken or replaced during a flash loses its label");
        }
    }

    // Our own labels are part of the next capture, and lag behind a scroll.
    static bool Rescrolls(Mat frame,Mat scrolled)
    {
        var r=Bag.Inventory;
        var area=new Rect(r.X,r.Y,r.Width,r.Height);
        var tags=Read(frame)!;
        var bounds=tags.Select(t=>t.Slot).Aggregate(System.Drawing.Rectangle.Union);
        var pixels=PriceOverlay.Render(bounds,tags,false,Book.Overlay,1);
        using var before=new Mat(frame,area);
        var background=new OverlayBackground(before,r,bounds,tags,pixels);
        using var capture=scrolled.Clone();
        for(int y=0;y<bounds.Height;y++)
        for(int x=0;x<bounds.Width;x++)
        {
            int at=4*(y*bounds.Width+x),clear=255-pixels[at+3];
            var p=capture.At<Vec3b>(bounds.Y+y,bounds.X+x);
            capture.Set(bounds.Y+y,bounds.X+x,new Vec3b((byte)Math.Min(255,pixels[at]+p.Item0*clear/255),
                (byte)Math.Min(255,pixels[at+1]+p.Item1*clear/255),(byte)Math.Min(255,pixels[at+2]+p.Item2*clear/255)));
        }
        using var crop=new Mat(capture,area);
        background.Restore(crop,r);
        return Read(capture)!.SequenceEqual(Read(scrolled)!);
    }

    static void Reading(Mat frame,Action<bool,string> check)
    {
        foreach(double scale in new[]{2/3d,.711,.833,1.111,4/3d,2})
        {
            using var other=frame.Resize(new OpenCvSharp.Size((int)(1920*scale),(int)(1080*scale)),0,0,InterpolationFlags.Area);
            using var back=other.Resize(new OpenCvSharp.Size(1920,1080),0,0,InterpolationFlags.Cubic);
            using var gray=back.CvtColor(ColorConversionCodes.BGR2GRAY);
            var grid=LootGrid.Player(gray,1116,192);
            if(grid!=new LootGrid(1116,192))throw new Exception($"Bag grid moved to {grid} at scale {scale}");
        }
        check(true,"a Bag that is not scrolled keeps its grid at every resolution");

        using(var cell=new Mat(74,74,MatType.CV_8UC3,new Scalar(70,190,235)))
        {
            for(int y=0;y<15;y++)
            for(int k=0;k<2;k++)
            for(int x=0;x<8;x++)
            {
                double ink=" .:+=#".IndexOf(WorthReader.Font[y][(k==0?4:2)*9+x])/5d;
                cell.Set(53+y,62-8*k+x,new Vec3b((byte)(70+185*ink),(byte)(190+65*ink),(byte)(235+20*ink)));
            }
            using var gray=cell.CvtColor(ColorConversionCodes.BGR2GRAY);
            check(StackReader.Count(gray)==null&&StackReader.Count(gray,cell,99)==24,"a white count is read in front of a bright icon");
            check(StackReader.Count(gray,cell,10)==null,"a count above the largest stack is not trusted");
        }

        using(var cell=new Mat(74,150,MatType.CV_8UC1,Scalar.All(75)))
        {
            check(!ItemCatalog.PartlyFilled(cell),"a slot without a progress bar is not partly filled");
            Cv2.Rectangle(cell,new Rect(6,63,137,4),Scalar.All(110),-1);
            Cv2.Rectangle(cell,new Rect(6,63,50,4),Scalar.White,-1);
            check(ItemCatalog.PartlyFilled(cell),"a progress bar with room left is partly filled");
            Cv2.Rectangle(cell,new Rect(6,63,137,4),Scalar.White,-1);
            check(!ItemCatalog.PartlyFilled(cell),"a full progress bar is not partly filled");
        }

        // Blend the picture of every item towards its closest lookalikes.
        static int Apart(byte[] a,byte[] b)=>Enumerable.Range(0,a.Length/64).SelectMany(i=>Enumerable.Range(0,b.Length/64).Select(j=>
            Enumerable.Range(0,64).Sum(n=>System.Numerics.BitOperations.PopCount((uint)(a[64*i+n]^b[64*j+n]))))).Min();
        int read=0,total=0;
        foreach(var a in ItemCatalog.Entries)
        foreach(var b in ItemCatalog.Entries)
        {
            if(a==b||(a.Cols,a.Rows,a.Tier)!=(b.Cols,b.Rows,b.Tier)||Apart(a.Signature,b.Signature) is <24 or >62)continue;
            using var own=Picture(a.Signature);
            using var near=Picture(b.Signature);
            foreach(double share in new[]{0,.2,.35,.45})
            {
                using var mixed=new Mat();
                Cv2.AddWeighted(own,1-share,near,share,0,mixed);
                using var cell=new Mat(a.Rows*76-2,a.Cols*76-2,MatType.CV_8UC3,Scalar.All(50));
                using(var dest=new Mat(cell,new Rect(7,17,cell.Width-14,cell.Height-38)))
                using(var icon=mixed.Resize(dest.Size(),0,0,InterpolationFlags.Nearest))icon.CopyTo(dest);
                using var gray=cell.CvtColor(ColorConversionCodes.BGR2GRAY);
                var key=ItemCatalog.Identify(gray,a.Tier);
                total++;
                if(key==null)continue;
                read++;
                var found=ItemCatalog.Entries.Single(e=>e.Key==key);
                if(key!=a.Key&&(found.Price!=a.Price||a.Group=="Keys"))throw new Exception($"{a.Key} was read as {key} at {share} of {b.Key}");
            }
        }
        check(read>total/2,$"lookalikes never borrow each other's price ({read} of {total} blends read)");
    }

    // A picture that gives this signature: add up the patterns it is made of.
    static Mat Picture(byte[] signature)
    {
        var sum=new double[240];
        uint seed=199371;
        for(int round=0;round<2;round++)
        for(int i=0;i<240;i++)
        {
            seed=unchecked(seed*1664525+1013904223);
            int sign=seed<0x80000000?1:-1;
            for(int k=0;k<256;k++)
            {
                int bit=(signature[round*32+k/8]>>(k%8)&1)*2-1;
                sum[i]+=sign*bit*(1-2*(System.Numerics.BitOperations.PopCount((uint)(k&i))&1));
            }
        }
        double top=sum.Max(Math.Abs);
        using var small=new Mat(12,20,MatType.CV_8UC1);
        for(int i=0;i<240;i++)small.Set(i/20,i%20,(byte)(128+110*sum[i]/top));
        using var gray=small.Resize(new OpenCvSharp.Size(60,36),0,0,InterpolationFlags.Nearest);
        return gray.CvtColor(ColorConversionCodes.GRAY2BGR);
    }
}
