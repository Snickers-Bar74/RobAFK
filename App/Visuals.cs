using System.Runtime.InteropServices;
using System.Text.Json;

namespace RobAFK;

// Values are offsets from the unfiltered image. MAGCOLOREFFECT uses row vectors.
internal sealed record Colour(int Saturation=0,int Contrast=0,int Brightness=0,int Warmth=0)
{
    internal static readonly Colour Original=new();
    internal float[] Matrix()
    {
        float[] matrix=new float[25];
        float[] luma=[.2126f,.7152f,.0722f];
        float s=1+Saturation/100f, gain=1+Contrast/100f;
        for(int channel=0;channel<3;channel++)
        {
            float tint=1+(1-channel)*Warmth/200f;
            for(int i=0;i<3;i++)
                matrix[i*5+channel]=((i==channel?s:0)+(1-s)*luma[i])*gain*tint;
            matrix[20+channel]=(.5f*(1-gain)+Brightness/100f)*tint;
        }
        matrix[18]=matrix[24]=1;
        return matrix;
    }
}

internal sealed record Reticle(string Name,string Shape,string Hex,int Size,int Gap,int Width,int Outline,int Dot,int Opacity)
{
    internal bool Valid()=>!string.IsNullOrWhiteSpace(Name)&&Name.Length<=28&&
        Shape is "cross" or "dot" or "ring" or "x" or "t" or "box" or "chevron" or "corners" or "diamond" or "scope"&&
        Hex is {Length:7}&&Hex[0]=='#'&&Hex.Skip(1).All(Uri.IsHexDigit)&&
        Size is >=1 and <=22&&Gap is >=0 and <=12&&Width is >=1 and <=6&&
        Outline is >=0 and <=3&&Dot is >=0 and <=8&&Opacity is >=15 and <=100;
}
internal sealed record VisualPrefs(Colour Colour,bool Enabled,Reticle Sight,Reticle[] Saved)
{
    internal void Validate()
    {
        if(Colour is not {Saturation:>=-70 and <=100, Contrast:>=-30 and <=35,
                         Brightness:>=-20 and <=20,Warmth:>=-40 and <=40}||
           Sight?.Valid()!=true||Saved==null||Saved.Length>32||Saved.Any(s=>s?.Valid()!=true)||
           Saved.Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Saved.Length)
            throw new InvalidDataException("Check the visual settings and give each saved crosshair a different name.");
    }
    internal static VisualPrefs? Load(string path)
    {
        if(!File.Exists(path))return null;
        var p=JsonSerializer.Deserialize<VisualPrefs>(File.ReadAllBytes(path),Storage.Json)??throw new InvalidDataException();
        p.Validate();
        return p;
    }
    internal void Save(string path)
    {
        Validate();
        File.WriteAllBytes(path+".new",JsonSerializer.SerializeToUtf8Bytes(this,Storage.Json));
        if(File.Exists(path))File.Replace(path+".new",path,path+".bak");
        else File.Move(path+".new",path);
    }
}

internal interface IColourDevice:IDisposable
{
    float[]? Read();
    bool Write(float[] values);
}
internal sealed class WindowsColour: IColourDevice
{
    [DllImport("Magnification.dll")] static extern bool MagInitialize();
    [DllImport("Magnification.dll")] static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] static extern bool MagGetFullscreenColorEffect([Out,MarshalAs(UnmanagedType.LPArray,SizeConst=25)] float[] values);
    [DllImport("Magnification.dll")] static extern bool MagSetFullscreenColorEffect([In,MarshalAs(UnmanagedType.LPArray,SizeConst=25)] float[] values);
    bool ready;
    public float[]? Read()
    {
        if(!ready)ready=MagInitialize();
        var matrix=new float[25];
        return ready&&MagGetFullscreenColorEffect(matrix)?matrix:null;
    }
    public bool Write(float[] values)=>ready&&MagSetFullscreenColorEffect(values);
    public void Dispose(){if(ready){MagUninitialize();ready=false;}}
}

// Do not replace somebody else's colour transform, including one set while we were active.
internal sealed class DisplayFilter(IColourDevice device):IDisposable
{
    static readonly float[] Identity=Colour.Original.Matrix();
    float[]? previous,applied;
    Colour current=Colour.Original;
    internal Colour Active=>current;
    static bool Same(float[] a,float[] b)=>a.Length==b.Length&&a.Zip(b).All(p=>Math.Abs(p.First-p.Second)<.0001f);
    public void Set(Colour colour)
    {
        if(colour==current)return;
        if(applied!=null)
        {
            var actual=device.Read();
            if(actual==null)throw new InvalidOperationException("Waiting for Windows to restore display colours.");
            if(Same(actual,applied))
            {
                if(!device.Write(previous!))throw new InvalidOperationException("Windows could not restore the previous colours. Turn colours off and try again.");
            }
            previous=applied=null;
            current=Colour.Original;
        }
        if(colour==Colour.Original)return;
        var before=device.Read()??throw new InvalidOperationException("Windows colour effects are unavailable on this desktop.");
        if(!Same(before,Identity))throw new InvalidOperationException("Another Windows colour filter is active. RobAFK left it unchanged.");
        var target=colour.Matrix();
        if(!device.Write(target))throw new InvalidOperationException("Windows declined this colour filter. Try windowed or borderless mode.");
        previous=before;applied=target;current=colour;
    }
    public void Dispose()
    {
        try{Set(Colour.Original);}catch(InvalidOperationException){}
        finally{device.Dispose();}
    }
}

sealed partial class Popup
{
    readonly DisplayFilter displayFilter=new(new WindowsColour());
    string visualFile="";
    VisualPrefs? visuals;
    byte[]? pixels;
    internal byte[]? PreviewPixels {get;private set;}
    ReticleWindow? overlay;
    bool colourFailed,overlayFailed;
    string visualWarning="";
    (nint Window,uint Pid) visualTarget;
    nint lastForeground;
    long restoreRetry;
    void LoadVisuals(string folder)
    {
        visualFile=Path.Combine(folder,"visuals.json");
        try{visuals=VisualPrefs.Load(visualFile);}
        catch(Exception ex) when(ex is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            visualWarning="Saved visuals could not be read. They are off until you apply new settings.";
        }
    }
    static byte[] ReadSight(JsonElement msg)
    {
        var rgba=msg.GetProperty("pixels").GetBytesFromBase64();
        if(rgba.Length!=ReticleWindow.Side*ReticleWindow.Side*4)
            throw new InvalidDataException("Invalid crosshair preview.");
        return rgba;
    }
    void PreviewSight(JsonElement msg)
    {
        bool start=PreviewPixels==null;
        PreviewPixels=!Busy&&msg.TryGetProperty("pixels",out _)?ReadSight(msg):null;
        if(start)overlayFailed=false;
        VisualTick();
    }
    void SetVisuals(JsonElement msg,bool save)
    {
        var prefs=save?msg.GetProperty("prefs").Deserialize<VisualPrefs>(Json):visuals;
        if(prefs==null)return;
        prefs.Validate();
        var rgba=prefs.Enabled?ReadSight(msg):null;
        if(save)
        {
            prefs.Save(visualFile);
            PreviewPixels=null;
        }
        overlay?.Dispose();overlay=null;
        visuals=prefs;pixels=rgba;
        lastForeground=0;
        colourFailed=overlayFailed=false;
        visualWarning="";
        if(save)Post(new{type="visualsSaved",prefs});
    }
    bool visualsReleased;
    void ReleaseVisuals()
    {
        if(visualsReleased)return;
        visualsReleased=true;
        try{overlay?.Dispose();}
        finally{displayFilter.Dispose();}
    }
    // Only an active game receives the saved sight. The unsaved one can also be
    // previewed on the monitor containing the focused editor, even before first save.
    internal static (Rectangle Area,byte[] Pixels)? ResolveSight(Rectangle? gameArea,Rectangle? editorMonitor,
        byte[]? saved,byte[]? preview)
    {
        if(preview!=null&&(gameArea??editorMonitor) is {} area)return (area,preview);
        if(saved!=null&&gameArea is {} game)return (game,saved);
        return null;
    }
    void VisualTick()
    {
        if(checking||game is not RobRun||quitting||visualsReleased)return;
        var preview=Visible&&!Busy?PreviewPixels:null;
        if(visuals==null&&preview==null&&overlay==null)return;
        var now=Now;
        Rectangle? bounds=null;
        Rectangle? monitor=null;
        if(!Busy&&(preview!=null||pixels!=null||visuals?.Colour is {} tone&&tone!=Colour.Original))
        {
            var foreground=Input.GetForegroundWindow();
            if(preview!=null&&foreground==Handle)monitor=Screen.FromRectangle(PanelBounds).Bounds;
            if(foreground!=lastForeground)
            {
                visualTarget=Input.ForegroundGame(foreground);
                lastForeground=foreground;
            }
            if(Input.Focused(visualTarget))bounds=GameFrame.ScreenBounds(visualTarget.Window);
        }
        void Report(string error)
        {
            if(error==visualWarning)return;
            visualWarning=error;
            Post(new{type="visualWarning",message=error});
        }
        if(now>=restoreRetry)
        {
            try{displayFilter.Set(bounds!=null&&!colourFailed&&visuals!=null?visuals.Colour:Colour.Original);}
            catch(Exception e)
            {
                colourFailed=true;restoreRetry=now+300;
                Report(e is InvalidOperationException?e.Message:"Windows colour filters are unavailable on this PC.");
            }
        }
        var sight=ResolveSight(bounds,monitor,pixels,preview);
        if(sight==null||overlayFailed){overlay?.Hide();return;}
        try
        {
            overlay??=new ReticleWindow(sight.Value.Pixels);
            overlay.UpdatePixels(sight.Value.Pixels);
            overlay.Place(sight.Value.Area);
        }
        catch(Exception)
        {
            overlay?.Dispose();overlay=null;overlayFailed=true;
            Report("Windows could not show the crosshair. Try borderless mode, then apply again.");
        }
    }
}
