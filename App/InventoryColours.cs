using OpenCvSharp;

namespace RobAFK;

// Depending on how the game is presented, desktop capture may include the
// Windows display effect. Decide from the known slot backgrounds rather than
// assuming every frame needs correction. Only the scanner's private copy changes.
internal static class InventoryColours
{
    // BGR samples four pixels above the bottom edge of each rarity gradient.
    static readonly Vec3b[] Swatches=[
        new(55,55,55),new(39,75,45),new(109,57,98),new(31,133,159),new(51,51,152)
    ];

    static int Difference(Vec3b a,Vec3b b)=>
        Math.Abs(a.Item0-b.Item0)+Math.Abs(a.Item1-b.Item1)+Math.Abs(a.Item2-b.Item2);

    static bool Filtered(Mat frame,List<LootGrid> grids,Mat matrix)
    {
        using var source=Mat.FromPixelData(1,Swatches.Length,MatType.CV_8UC3,Swatches);
        using var tinted=new Mat();
        Cv2.Transform(source,tinted,matrix);
        Span<Vec3b> palette=stackalloc Vec3b[Swatches.Length];
        for(int n=0;n<palette.Length;n++)palette[n]=tinted.At<Vec3b>(0,n);

        int votes=0;
        foreach(var grid in grids)
        for(int row=0;row<grid.Rows;row++)
        for(int col=0;col<6;col++)
        {
            int x=grid.X+76*col,y=grid.Y+76*row+70;
            var a=frame.At<Vec3b>(y,x+5);
            var b=frame.At<Vec3b>(y,x+67);
            if(Difference(a,b)>12)continue;
            int raw=1000,adjusted=1000;
            for(int i=0;i<palette.Length;i++)
            {
                raw=Math.Min(raw,Difference(a,Swatches[i])+Difference(b,Swatches[i]));
                adjusted=Math.Min(adjusted,Difference(a,palette[i])+Difference(b,palette[i]));
            }
            if(Math.Min(raw,adjusted)>24||Math.Abs(raw-adjusted)<6)continue;
            votes+=Math.Clamp(raw-adjusted,-32,32);
        }
        return votes>0;
    }

    public static void Normalize(Mat bgr,Mat gray,List<LootGrid> grids,Colour effect)
    {
        if(effect==Colour.Original)return;
        var rgb=effect.Matrix();
        // Convert the Windows row-vector RGB matrix to an affine BGR transform.
        using var matrix=Mat.Eye(4,4,MatType.CV_32FC1).ToMat();
        for(int i=0;i<3;i++)
        {
            for(int j=0;j<3;j++)matrix.Set(i,j,rgb[(2-j)*5+2-i]);
            matrix.Set(i,3,rgb[20+2-i]*255f);
        }
        using var forward=new Mat(matrix,new Rect(0,0,4,3));
        if(!Filtered(bgr,grids,forward))return;
        using var inverse=new Mat();
        if(Cv2.Invert(matrix,inverse)==0)return;
        using var revert=new Mat(inverse,new Rect(0,0,4,3));
        foreach(var grid in grids)
        {
            var box=grid.Area;
            using var colors=new Mat(bgr,box);
            using var values=new Mat(gray,box);
            Cv2.Transform(colors,colors,revert);
            Cv2.CvtColor(colors,values,ColorConversionCodes.BGR2GRAY);
        }
    }
}
