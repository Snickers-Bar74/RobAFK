using OpenCvSharp;
using Size=System.Drawing.Size;

namespace RobAFK;

// Recognition always uses the coordinates in the saved profile. Only absolute
// inventory coordinates are projected back to the game. A recorded mouse turn
// is a relative device movement and must not be scaled with the display.
internal readonly record struct Viewport(Size Client,Size Profile,Rectangle Area)
{
    public static Viewport[] Options(Size client,Size profile)
    {
        var full=new Viewport(client,profile,new Rectangle(System.Drawing.Point.Empty,client));
        double scale=Math.Min((double)client.Width/profile.Width,(double)client.Height/profile.Height);
        int w=(int)Math.Round(profile.Width*scale),h=(int)Math.Round(profile.Height*scale);
        if(client.Width-w<=2&&client.Height-h<=2)return [full];
        var fit=new Viewport(client,profile,new((client.Width-w)/2,(client.Height-h)/2,w,h));
        var edge=new Viewport(client,profile,new(client.Width-w,client.Height-h,w,h));
        return [fit,full,edge];
    }

    int X(int x)=>Area.X+(int)Math.Round((x+.5)*Area.Width/Profile.Width-.5);
    int Y(int y)=>Area.Y+(int)Math.Round((y+.5)*Area.Height/Profile.Height-.5);
    public Rectangle Project(Reference r)=>Rectangle.FromLTRB(X(r.X),Y(r.Y),X(r.X+r.W),Y(r.Y+r.H));
    public Stroke Project(Stroke input)
    {
        if(input.Key is not ("Cursor" or "VerifyCursor"))return input;
        if(input.X<0||input.X>=Profile.Width||input.Y<0||input.Y>=Profile.Height)
            throw new InvalidOperationException("Bag position outside the calibrated view.");
        return input with{X=X(input.X),Y=Y(input.Y),ClientSize=Client};
    }
    public Mat Read(Mat raw)
    {
        using var region=new Mat(raw,new Rect(Area.Left,Area.Top,Area.Width,Area.Height));
        var result=new Mat();
        try
        {
            Cv2.Resize(region,result,new OpenCvSharp.Size(Profile.Width,Profile.Height),0,0,
                Area.Height>Profile.Height?InterpolationFlags.Area:InterpolationFlags.Cubic);
            return result;
        }
        catch{result.Dispose();throw;}
    }
}

internal sealed class FrameScale
{
    readonly Size profile;
    readonly Reference? hud,inventory,bag;
    Viewport[]? options;
    int? world;
    int? storage;
    bool bottomHud;
    Viewport? current,cursor;

    public FrameScale(IReadOnlyDictionary<string,Reference> refs)
    {
        hud=refs.GetValueOrDefault("hud");
        inventory=refs.GetValueOrDefault("inventory");
        bag=refs.GetValueOrDefault("bagTitle");
        var reference=hud??inventory??refs.Values.FirstOrDefault();
        if(reference!=null)profile=new(reference.Width,reference.Height);
    }
    // Walk checks run on a worker. Carry over the established geometry but
    // keep its frame selection separate from live inventory verification.
    public FrameScale Snapshot()=>(FrameScale)MemberwiseClone();

    public Stroke Project(Stroke stroke)
    {
        if(stroke.Key is not ("Cursor" or "VerifyCursor"))return stroke;
        var view=current??throw new InvalidOperationException("Check the inventory before moving the cursor.");
        if(stroke.Key=="Cursor")cursor=view;
        else if(cursor!=view)throw new InvalidOperationException("Inventory layout changed before the click. Resume to recheck the bag.");
        return view.Project(stroke);
    }

    // Takes ownership of the captured grayscale frame, even on failure.
    public Mat Normalize(Mat raw)
    {
        if(profile.IsEmpty)return raw;
        var client=new Size(raw.Width,raw.Height);
        options??=Viewport.Options(client,profile);
        if(options[0].Client!=client)
        {
            raw.Dispose();
            throw new InvalidOperationException("The game was resized during playback. Stop and restart to use the new size.");
        }
        if(client==profile){current=options[0];return raw;}
        using(raw)
        {
            if(options.Length==1){current=options[0];return options[0].Read(raw);}
            return Resolve(raw,options);
        }
    }

    // Ultrawide games may center the world but anchor the inventory to the
    // right. Accept an independently positioned grid only with both headers.
    Mat Resolve(Mat raw,Viewport[] views)
    {
        Mat?[] frames=new Mat?[views.Length];
        Mat Read(int i)=>frames[i]??=views[i].Read(raw);
        Mat Take(int i)
        {
            current=views[i];
            var result=Read(i);
            frames[i]=null;
            return result;
        }
        Mat Gameplay()
        {
            int i=world??0;
            if(bottomHud&&hud!=null)
            {
                // A taller viewport can keep HUD elements on the lower edge
                // while the prompt and world are still centered.
                void Copy(Rect rect)
                {
                    using var from=new Mat(Read(2),rect);
                    using var to=new Mat(Read(i),rect);
                    from.CopyTo(to);
                }
                Copy(new(hud.X,hud.Y,hud.W,hud.H));
                Copy(new(profile.Width*43/100,profile.Height*79/100,profile.Width*14/100,profile.Height*6/100));
            }
            return Take(i);
        }
        bool Storage(int i)
        {
            if(inventory==null||bag==null)return false;
            var a=Vision.Find(Read(i),inventory with{Margin=Math.Max(36,inventory.Margin)});
            if(!a.Found)return false;
            var b=Vision.Find(Read(i),bag with{Margin=48});
            return b.Found&&Math.Abs(a.Dx-b.Dx)<=14&&Math.Abs(a.Dy-b.Dy)<=14;
        }
        try
        {
            if(storage is int prior&&Storage(prior))return Take(prior);
            storage=null;
            if(world is int scene&&hud!=null&&Vision.Find(Read(bottomHud?2:scene),hud).Found)return Gameplay();
            for(int i=0;i<views.Length;i++)
            {
                if(Storage(i)){storage=i;return Take(i);}
            }
            if(world==null&&hud!=null)
            {
                double best=-1;
                for(int i=0;i<2;i++)
                {
                    var hit=Vision.Find(Read(i),hud);
                    if(hit.Found&&hit.Score>best){world=i;best=hit.Score;}
                }
                if(views[0].Area.Top>0&&hud.Y>profile.Height*.8)
                {
                    var edge=Vision.Find(Read(2),hud);
                    if(edge.Found&&edge.Score>best+.015){world=0;bottomHud=true;}
                }
            }
            // No gameplay match (e.g. personal Bag or transition). The caller
            // still checks every required prompt before authorizing input.
            return Gameplay();
        }
        finally{foreach(var frame in frames)frame?.Dispose();}
    }
}
