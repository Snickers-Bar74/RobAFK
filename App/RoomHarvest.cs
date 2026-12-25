using OpenCvSharp;

namespace RobAFK;

// One harvest request per confirmed table visit. Both first-time learning and
// subsequent visits use the same visual evidence and interruption rules.
internal sealed class RoomHarvest : IDisposable
{
    readonly LearnRoom.Interaction sample;
    readonly Reference prompt;
    readonly long started;
    readonly int hold;
    readonly bool learning;
    Reference? label;
    HarvestEvidence evidence=new();
    bool released,replaceLabel,checkedLive;
    long next;
    int clearFrames;
    int rewardFrames;
    bool rewardAbsent;
    static readonly int[] BackupOffsets=[600,1750,3300,4350];
    public int Percent=>evidence.Percent;
    public string Detail=>evidence.Started?"Harvesting":learning?"Learning harvest":"Checking harvest";

    public RoomHarvest(Mat before,Match hit,LiveVision eyes,long now,int hold)
    {
        if(!hit.Found||hit.SelectionBlocked)throw new InvalidOperationException("Select Harvest before starting.");
        started=now;next=now+180;
        this.hold=Math.Clamp(hold,120,5000);
        learning=!eyes.Has("progress");
        var original=eyes.Template("harvest");
        var rect=new Rect(original.X+hit.Dx,original.Y+hit.Dy,original.W,original.H);
        prompt=Vision.Make(before,"harvest",rect,Math.Max(12,original.Margin),original.Threshold);
        label=learning?eyes.ProgressHint:eyes.Template("progress");
        if(label!=null&&Vision.Find(before,label).Score>=.6)
        {
            if(!learning)throw new InvalidOperationException("The progress label is already visible. Wait for it to clear.");
            label=null;
        }
        sample=new(0,before.Clone());
    }

    public bool Update(long now,LiveVision eyes,Action<Stroke> send,Rooms rooms,RoomMap map)
    {
        long elapsed=now-started;
        if(!released&&elapsed>=hold){send(new(0,"E",false));released=true;}
        if(now<next)return false;
        next=now+120;
        using var frame=eyes.Frame();
        if(eyes.Has("inventory")&&eyes.Check(frame,"inventory").Found)
            throw new InvalidOperationException("Unexpected inventory during harvest.");
        if(elapsed>8500)throw new InvalidOperationException("Harvest wasn't confirmed. Check whether the table finished.");
        if(sample.During.Count<BackupOffsets.Length&&elapsed>=BackupOffsets[sample.During.Count]&&
            (!evidence.Started||sample.During.Count>0))sample.During.Add(frame.Clone());

        var hit=label==null?null:Vision.Find(frame,label);
        // If the HUD differs from the saved calibration, learn a replacement
        // only when both fresh lettering and an early fill are present.
        if(!checkedLive&&!evidence.Started&&hit?.Found!=true&&elapsed is >=350 and <=1350)
        {
            if(HarvestVisual.Fill(frame) is >=4 and <=42&&HarvestVisual.Label(frame) is {} fresh&&
                Vision.Find(sample.Before,fresh).Score<.6)
            {
                checkedLive=replaceLabel=true;label=fresh;
                hit=Vision.Find(frame,fresh);evidence=new();
            }
        }
        bool seen=hit?.Found==true;
        int fill=seen?HarvestVisual.Fill(frame,hit!.Dx,hit.Dy):0;
        bool clear=!seen&&eyes.Check(frame,"hud").Found&&!Vision.Find(frame,prompt).Found;
        clearFrames=clear?clearFrames+1:0;
        bool done=evidence.Observe(elapsed,seen,fill,clear);
        if(!done&&eyes.Has("harvestReward"))
        {
            if(!rewardAbsent&&elapsed is >=900 and <=4200)
                rewardAbsent=!eyes.Check(frame,"harvestReward").Found;
            if(rewardAbsent&&elapsed>=5000&&clear&&evidence.Started&&
                eyes.Check(frame,"harvest").Dim&&eyes.Check(frame,"harvestReward").Found)rewardFrames++;
            else rewardFrames=0;
            if(rewardFrames>=3)done=true;
        }
        if(!done&&elapsed>=5600&&clearFrames>=3&&!evidence.Started&&sample.During.Count==4)
        {
            // Nonstandard layouts can still teach the original label detector.
            // Never override a tracked bar that vanished halfway through.
            sample.During.Add(frame.Clone());
            var fallback=LearnRoom.Progress([sample]);
            if(!Vision.Find(sample.During[0],fallback).Found||!Vision.Find(sample.During[3],fallback).Found||
                Vision.Find(frame,fallback).Found)
                throw new InvalidOperationException("Couldn't confirm the bar. Use Learn harvest in Room options.");
            label=fallback;replaceLabel=done=true;
        }
        if(!done||!released||label==null)return false;
        if(learning||replaceLabel)
        {
            rooms.AttachHarvest(map.Id,prompt,label,hold);
            eyes.SetHarvest(prompt,label);
        }
        return true;
    }
    public void Dispose()=>sample.Dispose();
}
