using OpenCvSharp;
using System.Runtime.InteropServices;

namespace RobAFK;

internal static class HarvestVisual
{
    internal static Reference? Menu(Reference? saved)
    {
        if(saved==null)return null;
        // Match the fixed title separately from the changing scenery and
        // highlight below it. A different selected row must not shift the ROI.
        int x=1039*saved.Width/1920,y=607*saved.Height/1080;
        var box=new Rect(x-saved.X,y-saved.Y,102*saved.Width/1920,30*saved.Height/1080);
        if(box.X<0||box.Y<0||box.Right>saved.W||box.Bottom>saved.H)return null;
        using var crop=Cv2.ImDecode(Convert.FromBase64String(saved.Png),ImreadModes.Grayscale);
        if(crop.Empty()||box.Right>crop.Width||box.Bottom>crop.Height||box.Height<12)return null;
        using var title=new Mat(crop,box);
        using var letters=new Mat();
        Cv2.Threshold(title,letters,175,255,ThresholdTypes.Binary);
        if((double)Cv2.CountNonZero(letters)/(box.Width*box.Height) is <.07 or >.6)return null;
        return Vision.Make(crop,"growMenu",box,8,.74) with{X=x,Y=y,Width=saved.Width,Height=saved.Height};
    }
    internal static bool Selected(Mat frame,Reference menu)
    {
        var match=Vision.Find(frame,menu);
        if(!match.Found)return false;
        int x=1024*frame.Width/1920+match.Dx,y=605*frame.Height/1080+match.Dy;
        int width=190*frame.Width/1920;
        if(x<0||x+width>frame.Width)return false;
        // Require both long, bright horizontal edges around the Harvest row.
        bool Line(int offset)
        {
            int row=y+(int)Math.Round(offset*frame.Height/1080d);
            int margin=Math.Max(1,frame.Height/540);
            for(int j=row-margin;j<=row+margin;j++)
            {
                if(j<0||j>=frame.Height)continue;
                int lit=0;
                for(int i=width/10;i<width*9/10;i++)
                    if(frame.At<byte>(j,x+i)>155)lit++;
                if(lit>width*.63)return true;
            }
            return false;
        }
        return Line(44)&&Line(79);
    }
    // The label and filling line are separate HUD elements. Keep the moving
    // pixels and the table behind the HUD out of the text template.
    static Rect TextBox(string key,int width,int height)
    {
        int X(int x)=>x*width/1920;
        int Y(int y)=>y*height/1080;
        return key=="progress"?new Rect(X(919),Y(866),X(82),Y(24)):
            new Rect(X(1064),Y(655),X(66),Y(23));
    }

    static Reference? Text(Mat image,Rect box,string key)
    {
        if(box.Width<12||box.Height<12||box.X<0||box.Y<0||
           box.Right>image.Width||box.Bottom>image.Height)return null;
        using var roi=new Mat(image,box);
        using var white=new Mat();
        Cv2.Threshold(roi,white,172,255,ThresholdTypes.Binary);
        double coverage=(double)Cv2.CountNonZero(white)/(box.Width*box.Height);
        if(coverage is <.06 or >.52)return null;
        // Lettering has several gaps through the middle, unlike a reflection
        // or a solid piece of the moving bar.
        int rows=0;
        for(int y=box.Height/4;y<box.Height*3/4;y++)
        {
            int starts=0;
            for(int x=1;x<box.Width;x++)
                if(white.At<byte>(y,x)>0&&white.At<byte>(y,x-1)==0)starts++;
            if(starts>=5)rows++;
        }
        if(rows<2)return null;
        return Vision.Make(image,key,box,12,key=="progress"?.78:.74);
    }

    internal static Reference? Label(Mat frame)=>Text(frame,TextBox("progress",frame.Width,frame.Height),"progress");

    internal static bool SamePrompt(Reference saved,Reference other)
    {
        if(saved.Width!=other.Width||saved.Height!=other.Height||saved.W!=other.W||saved.H!=other.H||
           Math.Abs(saved.X-other.X)>14||Math.Abs(saved.Y-other.Y)>14||saved.Png==other.Png)return false;
        using var a=Cv2.ImDecode(Convert.FromBase64String(saved.Png),ImreadModes.Grayscale);
        using var b=Cv2.ImDecode(Convert.FromBase64String(other.Png),ImreadModes.Grayscale);
        if(a.Empty()||b.Empty()||a.Size()!=b.Size())return false;
        using var score=new Mat();
        Cv2.MatchTemplate(a,b,score,TemplateMatchModes.CCoeffNormed);
        return score.At<float>(0,0)>=.68;
    }

    // Only reuse an oversized manual calibration when it actually contains
    // the whole label. Leave the user's original files unchanged.
    internal static Reference? Compact(Reference? source)
    {
        if(source==null||source.Key is not ("harvest" or "progress"))return null;
        var box=TextBox(source.Key,source.Width,source.Height);
        if(source.W<=box.Width&&source.H<=box.Height)return null;
        var local=new Rect(box.X-source.X,box.Y-source.Y,box.Width,box.Height);
        if(local.X<0||local.Y<0||local.Right>source.W||local.Bottom>source.H)return null;
        using var image=Cv2.ImDecode(Convert.FromBase64String(source.Png),ImreadModes.Grayscale);
        var part=Text(image,local,source.Key);
        return part==null?null:part with{X=box.X,Y=box.Y,Width=source.Width,Height=source.Height};
    }

    // At the learned 1080p layout the fill begins 100 px left of centre.
    // Require a bright connected prefix on adjacent scanlines, with darker
    // pixels both above and below, so a pale object cannot report progress.
    internal static int Fill(Mat frame,int dx=0,int dy=0)
    {
        int w=frame.Width*200/1920,x=(frame.Width-w)/2+dx;
        int y=frame.Height*897/1080+dy,r=Math.Max(2,frame.Height*3/1080);
        int border=Math.Max(4,frame.Height*6/1080);
        if(x<0||x+w>frame.Width||w<45||y-r-border<0||y+r+border>=frame.Height)return 0;
        byte[] pixels=new byte[w*(2*(r+border)+1)];
        for(int j=0;j<pixels.Length/w;j++)
            Marshal.Copy(frame.Ptr(y-r-border+j)+x,pixels,j*w,w);
        int previous=0,best=0;
        for(int row=border;row<=border+2*r;row++)
        {
            int end=0,gap=0;
            for(int i=0;i<w;i++)
            {
                int p=row*w+i;
                int value=pixels[p];
                if(value>=175&&value-pixels[p-border*w]>50&&value-pixels[p+border*w]>50)
                {end=i+1;gap=0;}
                else if(++gap>2)break;
            }
            best=Math.Max(best,Math.Min(previous,end));
            previous=end;
        }
        return best<4?0:(100*best+w/2)/w;
    }
}

// Count observed frames and elapsed time independently. A stalled UI or
// background flash cannot complete an action just by exhausting a timer.
internal sealed class HarvestEvidence
{
    int hits,clears,increases,prior,measurements;
    long first=-1,last=-1;
    bool interrupted;
    public int Percent{get;private set;}
    public bool Started=>hits>=2;
    public bool Filling=>increases>=3;
    public bool Observe(long elapsed,bool label,int fill,bool clear)
    {
        if(label)
        {
            if(first<0)first=elapsed;
            // An isolated first frame must not bridge a stalled capture.
            if(last>=0&&elapsed-last>750)interrupted=true;
            last=elapsed;hits++;clears=0;
            if(fill>0&&fill<=Math.Min(100,elapsed/40+16))
            {
                measurements++;
                if(fill>=prior+2)
                {
                    prior=fill;
                    increases++;
                    if(Filling)Percent=fill;
                }
            }
            return false;
        }
        clears=clear?clears+1:0;
        if(interrupted||clears<3||hits<12||first>1800||elapsed<5000||last-first<4100||last<4450||elapsed-last>1100)return false;
        // If a moving fill was measured it must have reached the far end.
        return Filling?Percent>=90:measurements<6;
    }
}
