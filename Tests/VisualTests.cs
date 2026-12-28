using RobAFK;
using System.Runtime.InteropServices;

internal static class VisualTests
{
    sealed class FakeColour : IColourDevice
    {
        public float[] Values=Colour.Original.Matrix();
        public int Writes;
        public bool Reject;
        public float[] Read()=>[..Values];
        public bool Write(float[] matrix)
        {
            if(Reject)return false;
            Writes++;
            Values=[..matrix];
            return true;
        }
        public void Dispose(){}
    }

    [DllImport("user32.dll")] static extern int GetWindowLongW(nint handle,int index);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint handle,out Rectangle rect);

    internal static void Run(string dir,Action<bool,string> check)
    {
        var sample=new Colour(40,8,3,-4);
        var original=Colour.Original.Matrix();
        check(original.Select((v,i)=>v==(i%6==0?1:0)).All(x=>x),"original colours are identity");
        var matrix=sample.Matrix();
        check(matrix[0]>1&&matrix[5]<0&&matrix[18]==1&&matrix[24]==1,"vibrance increases colour separation without affecting alpha");
        var fake=new FakeColour();
        using(var filter=new DisplayFilter(fake))
        {
            filter.Set(Colour.Original);
            check(fake.Writes==0,"default does not touch displays");
            filter.Set(sample);filter.Set(sample);
            check(fake.Writes==1&&fake.Values.SequenceEqual(matrix),"active filter only applied once");
            filter.Set(Colour.Original);
            check(fake.Values.SequenceEqual(original),"previous colours restored on focus loss");
            filter.Set(sample);
            var other=new Colour(-20,0,0,0).Matrix();
            fake.Values=other;
            filter.Set(Colour.Original);
            bool conflict=false;
            try{filter.Set(sample);}catch(InvalidOperationException){conflict=true;}
            check(conflict&&fake.Values==other,"other application's colour effect preserved");
            fake.Values=original;filter.Set(sample);fake.Reject=true;
            try{filter.Set(Colour.Original);}catch(InvalidOperationException){}
            fake.Reject=false;filter.Set(Colour.Original);
            check(fake.Values.SequenceEqual(original),"failed restore can be retried");
            filter.Set(sample);
        }
        check(fake.Values.SequenceEqual(original),"colours restored at exit");
        var sight=new Reticle("Test","cross","#44FFCC",7,3,2,1,0,100);
        var prefs=new VisualPrefs(sample,true,sight,[sight]);
        var path=Path.Combine(dir,"test-visuals.json");
        prefs.Save(path);
        (prefs with{Enabled=false}).Save(path);
        check(VisualPrefs.Load(path) is {Enabled:false} p&&p.Saved.Single()==sight&&p.Colour==sample&&VisualPrefs.Load(path+".bak")!.Enabled,
            "visual settings and custom crosshairs survive save and reload");
        bool rejected=false;
        try{(prefs with{Colour=new Colour(1000)}).Save(path);}catch(InvalidDataException){rejected=true;}
        check(rejected&&!(sight with{Hex="invalid"}).Valid()&&!(sight with{Shape="none"}).Valid()&&!(sight with{Gap=99}).Valid(),
            "out-of-range and malformed settings rejected");
        var rgba=new byte[96*96*4];
        rgba[0]=255;rgba[1]=128;rgba[2]=0;rgba[3]=128;
        Rectangle monitor=new(-1920,0,1920,1080),client=new(-1620,60,1280,720);
        byte[] saved=[1],draft=[2];
        check(Popup.ResolveSight(null,monitor,null,draft)==(monitor,draft),"screen preview before first saved sight");
        check(Popup.ResolveSight(client,null,saved,draft)==(client,draft),"unsaved preview follows game focus");
        check(Popup.ResolveSight(client,null,saved,null)==(client,saved),"closing the preview restores saved sight");
        check(Popup.ResolveSight(null,null,saved,draft)==null&&Popup.ResolveSight(null,monitor,saved,null)==null,
            "other apps and an idle popup have no sight");
        var dib=ReticleWindow.Premultiply(rgba);
        check(dib[0]==0&&dib[1]==64&&dib[2]==128&&dib[3]==128,"overlay pixels converted to premultiplied BGRA");
        check(ReticleWindow.Origin(new(-1920,100,1920,1080))==new Point(-1008,592),
            "crosshair follows client centre on a secondary monitor");
    }
    internal static void Overlay(Action<bool,string> check)
    {
        var rgba=new byte[96*96*4];
        Array.Fill(rgba,(byte)255,(48*96+48)*4,4);
        // Use a dummy client rectangle completely outside the virtual desktop.
        var bounds=new Rectangle(SystemInformation.VirtualScreen.Left-2600,0,1280,720);
        using var cross=new ReticleWindow(rgba);
        var before=Input.GetForegroundWindow();
        cross.Place(bounds);
        int style=GetWindowLongW(cross.Handle,-20);
        check((style&0x80800a0)==0x80800a0&&Input.GetForegroundWindow()==before,
            "overlay is layered, click-through and nonactivating");
        var handle=cross.Handle;
        var next=(byte[])rgba.Clone();
        next[(48*96+48)*4]=0;
        cross.UpdatePixels(next);
        check(handle==cross.Handle&&IsWindowVisible(handle)&&GetWindowRect(handle,out var updated)&&
              updated.Location==ReticleWindow.Origin(bounds)&&Input.GetForegroundWindow()==before,
              "editing updates the active overlay in place without moving it or changing focus");
        bounds.Width=800;
        cross.Place(bounds);
        check(GetWindowRect(cross.Handle,out var rect)&&rect.X==ReticleWindow.Origin(bounds).X&&rect.Y==ReticleWindow.Origin(bounds).Y,
            "overlay repositions on resize");
        cross.Hide();
        check(!IsWindowVisible(cross.Handle),"overlay hidden on deactivation");
        using var prices=new PriceOverlay();
        check(Input.ListenForScroll(prices.Handle)&&Input.ListenForScroll(0)&&Input.GetForegroundWindow()==before,
            "inventory wheel hints register and release without taking focus");
        var tag=new StackTag(new(40,70,74,74),10,PriceBook.Default.Items[0]);
        prices.Display([tag],bounds.Location);
        check(IsWindowVisible(prices.Handle)&&GetWindowRect(prices.Handle,out var labels)&&
            labels.Location==new Point(bounds.Left+40,bounds.Top+70)&&labels.Width-labels.X==74&&labels.Height-labels.Y==74&&
            (GetWindowLongW(prices.Handle,-20)&0x80800a0)==0x80800a0&&Input.GetForegroundWindow()==before,
            "stack labels occupy projected slots without taking clicks or focus");
        using var pixels=new OpenCvSharp.Mat(250,300,OpenCvSharp.MatType.CV_8UC3,OpenCvSharp.Scalar.All(47));
        var shifted=tag with{Slot=new Rectangle(150,100,74,74)};
        prices.Display([shifted],bounds.Location,frame:pixels,capture:new Rectangle(0,0,300,250));
        check(prices.Background!=null&&GetWindowRect(prices.Handle,out var moved)&&
            moved.Location==new Point(bounds.Left+150,bounds.Top+100)&&Input.GetForegroundWindow()==before,
            "redraw and move updated prices without taking focus");
        prices.Display([],bounds.Location);
        check(!IsWindowVisible(prices.Handle)&&prices.Background==null,"empty inventory removes prices and cached pixels");
    }
}
