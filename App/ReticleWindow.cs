using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RobAFK;

// Per-pixel alpha, no activation and no mouse handling. All units are physical pixels.
internal class LayeredOverlay:NativeWindow,IDisposable
{
    const int Layered=0x80000,Transparent=0x20,ToolWindow=0x80,NoActivate=0x08000000;
    [StructLayout(LayoutKind.Sequential)]
    struct BitmapInfo
    {
        public uint Size;
        public int Width,Height;
        public ushort Planes,Bits;
        public uint Compression,ImageSize,XPels,YPels,Used,Important;
    }
    [DllImport("gdi32.dll",SetLastError=true)]static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll",SetLastError=true)]static extern nint CreateDIBSection(nint dc,ref BitmapInfo info,uint usage,out nint pixels,nint section,uint offset);
    [DllImport("gdi32.dll")]static extern nint SelectObject(nint dc,nint obj);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")]static extern bool DeleteDC(nint dc);
    [DllImport("user32.dll",SetLastError=true)]static extern bool UpdateLayeredWindow(nint hwnd,nint dc,ref Point dest,ref Size size,nint src,ref Point origin,uint key,ref uint blend,uint flags);
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")]static extern bool ShowWindow(nint hwnd,int command);
    Point? last;
    internal LayeredOverlay(string caption)
    {
        CreateHandle(new CreateParams{Caption=caption,Style=unchecked((int)0x80000000),
            ExStyle=Layered|Transparent|ToolWindow|NoActivate,Width=1,Height=1});
    }
    internal void Upload(byte[] dib,Size size,Point? position=null)
    {
        if(dib.Length!=checked(size.Width*size.Height*4))throw new InvalidDataException();
        nint dc=0,bmp=0,prior=0;
        try
        {
            dc=CreateCompatibleDC(0);
            if(dc==0)throw new Win32Exception();
            var info=new BitmapInfo{Size=(uint)Marshal.SizeOf<BitmapInfo>(),Width=size.Width,Height=-size.Height,Planes=1,Bits=32};
            bmp=CreateDIBSection(dc,ref info,0,out var data,0,0);
            if(bmp==0)throw new Win32Exception();
            Marshal.Copy(dib,0,data,dib.Length);
            prior=SelectObject(dc,bmp);
            if(prior==0)throw new Win32Exception();
            // Move and redraw in one operation when the bounding box changes.
            Point dest=position??last??default,origin=default;
            uint blend=0x01ff0000; // AC_SRC_OVER, global opacity 255, AC_SRC_ALPHA.
            if(!UpdateLayeredWindow(Handle,0,ref dest,ref size,dc,ref origin,0,ref blend,2))throw new Win32Exception();
            if(last!=null)last=dest;
        }
        finally
        {
            if(prior!=0)SelectObject(dc,prior);
            if(bmp!=0)DeleteObject(bmp);
            if(dc!=0)DeleteDC(dc);
        }
    }
    internal void ShowAt(Point pt)
    {
        if(last==pt)return;
        if(!SetWindowPos(Handle,-1,pt.X,pt.Y,0,0,0x0051))throw new Win32Exception();
        last=pt;
    }
    internal virtual void Hide(){if(last!=null){ShowWindow(Handle,0);last=null;}}
    public void Dispose(){if(Handle!=0)DestroyHandle();}
}

internal sealed class ReticleWindow:LayeredOverlay
{
    internal const int Side=96;
    byte[]? shown;
    internal ReticleWindow(byte[] rgba):base("RobAFK crosshair")
    {
        try{UpdatePixels(rgba);}
        catch{DestroyHandle();throw;}
    }
    internal void UpdatePixels(byte[] rgba)
    {
        if(ReferenceEquals(shown,rgba))return;
        Upload(Premultiply(rgba),new(Side,Side));
        shown=rgba;
    }
    internal static byte[] Premultiply(byte[] rgba)
    {
        if(rgba.Length!=Side*Side*4)throw new InvalidDataException();
        var result=new byte[rgba.Length];
        for(int i=0;i<rgba.Length;i+=4)
        {
            int alpha=rgba[i+3];
            for(int j=0;j<3;j++)result[i+j]=(byte)((rgba[i+2-j]*alpha+127)/255);
            result[i+3]=(byte)alpha;
        }
        return result;
    }
    internal static Point Origin(Rectangle r)=>new(r.Left+(r.Width-Side)/2,r.Top+(r.Height-Side)/2);
    internal void Place(Rectangle bounds)=>ShowAt(Origin(bounds));
}
