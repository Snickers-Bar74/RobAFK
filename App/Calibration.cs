using System.Diagnostics;
using System.Text.Json;
using OpenCvSharp;

namespace RobAFK;

sealed partial class Popup
{
    readonly Vision vision;
    Mat? snapshot;
    Mat? readySnapshot;
    Mat? progressSnapshot;
    bool pair;
    string? request;
    bool validating;
    string? capturedKey;
    long captureTimeout;
    object[] References()=>Vision.Kinds.Select(k=>vision.Load(k)).OfType<Reference>()
        .Select(r=>(object)new{r.Key,r.X,r.Y,r.W,r.H,r.Width,r.Height,r.Threshold,r.Margin}).ToArray();

    void BeginCapture(JsonElement msg)
    {
        string key=msg.GetProperty("key").GetString()!;
        if(!Vision.Kinds.Contains(key))throw new ArgumentException("Invalid reference.");
        if(!game.Select())throw new InvalidOperationException("Open ROB RUN first.");
        validating=msg.GetProperty("test").GetBoolean();
        pair=msg.TryGetProperty("pair",out var both)&&both.GetBoolean()&&key=="harvest"&&!validating;
        ClearImages();
        try{if(pair)Bind(1);Bind(2);Bind(3);}catch{Free(1,2,3);throw;}
        request=key;
        captureTimeout=Now+120000;
        Post(new{type="armed"});
        Hide();
        game.Activate();
    }
    void CalibrationTick(long now)
    {
        if(now>captureTimeout)CancelCalibration("Capture timed out. Try again.");
    }
    void CancelCalibration(string message)
    {
        request=null;
        Free(1,2,3);
        ClearImages();
        Post(new{type="calibration",refs=References(),message});
        Reveal();
    }
    void ClearImages()
    {
        snapshot?.Dispose();snapshot=null;
        readySnapshot?.Dispose();readySnapshot=null;
        progressSnapshot?.Dispose();progressSnapshot=null;
        capturedKey=null;
    }
    void ShowImage(Mat frame,string key)
    {
        snapshot?.Dispose();
        snapshot=frame.Clone();
        capturedKey=key;
        Post(new{type="snapshot",key,width=frame.Width,height=frame.Height,image=Convert.ToBase64String(frame.ToBytes(".png"))});
    }
    void CaptureReference(bool first=false)
    {
        if(request==null)return;
        if(!GameFocused()){CancelCalibration("Focus ROB RUN before capture.");return;}
        try
        {
            using var frame=validating?new LiveVision(vision,game.Capture).Frame():game.Capture();
            if(pair)
            {
                if(first)
                {
                    readySnapshot?.Dispose();readySnapshot=frame.Clone();
                    captureTimeout=Now+120000;
                    return;
                }
                if(readySnapshot==null){CancelCalibration("Capture the ready prompt first.");return;}
                progressSnapshot=frame.Clone();
                request=null;Free(1,2,3);
                ShowImage(readySnapshot,"harvest");
                Reveal();
                return;
            }
            if(validating)
            {
                var item=vision.Load(request)??throw new InvalidOperationException("Capture a reference first.");
                if(request=="grid")
                {
                    var icon=vision.Load("bag")??throw new InvalidOperationException("Select a bag icon first.");
                    CancelCalibration($"{Vision.Bags(frame,item,icon).Count} visible bag stacks detected.");
                    return;
                }
                var match=request=="container"?Vision.StoragePrompt(frame,item):Vision.Find(frame,item);
                CancelCalibration($"{(match.Found?"Match":"No match")} · score {match.Score:F2}, threshold {item.Threshold:F2}.");
                return;
            }
            ShowImage(frame,request);request=null;Free(2,3);
            Reveal();
        }
        catch(Exception ex){CancelCalibration(ex.Message);}
    }
    void SaveReference(JsonElement msg)
    {
        if(snapshot==null||capturedKey==null)throw new InvalidOperationException("Capture the game first.");
        var box=msg.GetProperty("rect").Deserialize<int[]>()!;
        var item=Vision.Make(snapshot,capturedKey,new Rect(box[0],box[1],box[2],box[3]),
            msg.GetProperty("margin").GetInt32(),msg.GetProperty("threshold").GetDouble());
        if(capturedKey=="harvest"&&!Vision.Find(snapshot,item).Found)
            throw new InvalidOperationException("This looks greyed out. Select only the bright Harvest letters on a ready table.");
        if(pair&&capturedKey=="progress"&&readySnapshot!=null&&Vision.Find(readySnapshot,item).Found)
            throw new InvalidOperationException("That area also matches before harvesting. Select the progress title only.");
        vision.Store(item);
        if(capturedKey=="container")
        {
            try{vision.Store(Vision.Furniture(snapshot));}
            catch(InvalidDataException){/* The Open prompt still works in low light. */}
        }
        if(capturedKey=="harvest"&&progressSnapshot!=null)
        {
            Post(new{type="refs",refs=References()});
            ShowImage(progressSnapshot,"progress");
            return;
        }
        ClearImages();
        Post(new{type="calibration",refs=References(),message="Reference saved on this PC."});
    }
    void ShowDiagnostics()
    {
        var path=Path.Combine(vision.Root,"Failures");
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    }
}
