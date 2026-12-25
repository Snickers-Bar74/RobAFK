using System.Text.Json;

namespace RobAFK;

sealed partial class Popup
{
    readonly Rooms rooms;
    LearnRoom? learner;
    FrameScale? sampleScale;
    RoomMap? activeRoom;
    PilotSettings? activeSettings;

    void PostRooms(string message="")=>Post(new{type="rooms",rooms=rooms.All(),selected=rooms.Selected,message});

    void RoomAction(string action,JsonElement msg)
    {
        if(action is "learn" or "map")
        {
            var name=msg.GetProperty("name").GetString()?.Trim();
            bool deposit=msg.GetProperty("storage").GetBoolean();
            if(string.IsNullOrWhiteSpace(name)||name.Length>50)throw new InvalidDataException("Enter a short room name.");
            if(action=="map"&&deposit&&vision.Load("bag")==null)
                throw new InvalidOperationException("Set the bag icon in Settings → Calibration first, or turn off Include storage.");
            Start(action,new(name,"",true,deposit?[[],[],[]]:[[],[]],Deposit:deposit),-1);
            return;
        }
        var id=msg.GetProperty("id").GetGuid();
        var room=rooms.Get(id);
        switch(action)
        {
            case "sample":
                activeRoom=rooms.Map(id);
                Start("sample",new(room.Name,"",false,[[],[]]),-1);
                return;
            case "selectRoom":rooms.Select(id);break;
            case "forgetStart":rooms.ForgetStart(id);break;
            case "roomSettings":rooms.Configure(id,msg.GetProperty("settings").Deserialize<PilotSettings>(Json)!);break;
            case "clearProgress":rooms.Mark(id,0,false);break;
            case "confirmTable":rooms.ConfirmTable(id,msg.GetProperty("table").GetInt32());break;
            case "resolveStorage":rooms.ResolveStorage(id,msg.GetProperty("emptied").GetBoolean());break;
            case "singleTrip":
            case "pilot":
                if(!room.Settings.Deposit&&rooms.Progress(id).Transfer!=null)
                    throw new InvalidOperationException("Enable Auto deposit or confirm the transfer in Room options.");
                activeRoom=rooms.Map(id);
                activeSettings=room.Settings;
                if(msg.TryGetProperty("mode",out var mode))
                {
                    // A quick selection only affects this session. Keep any
                    // custom repeat count and startup delay in the saved room.
                    activeSettings=mode.GetString() switch
                    {
                        "once"=>activeSettings with{Limit=1},
                        "repeat" when activeSettings.Limit==1=>activeSettings with{Limit=0},
                        _=>activeSettings
                    };
                }
                var end=EndAt;
                bool timed=action=="pilot"&&msg.TryGetProperty("until",out _);
                if(timed)
                {
                    end=DateTimeOffset.FromUnixTimeSeconds(msg.GetProperty("until").GetInt64());
                    var remaining=end.Value-DateTimeOffset.Now;
                    if(remaining<TimeSpan.FromSeconds(59)||remaining>TimeSpan.FromHours(16))
                        throw new InvalidDataException("Choose a stop time between one minute and 16 hours from now.");
                }
                if(end!=null)activeSettings=activeSettings with{Limit=0,
                    Delay=NextAt is {} due?Math.Max(5,(int)Math.Ceiling((due-DateTimeOffset.Now).TotalSeconds)):5,
                    Afk=true,Recover=true,Deposit=room.Storage&&(!timed||room.Settings.Deposit)};
                activeSettings.Validate();
                var route=activeRoom.Route with{
                    Minutes=activeSettings.Minutes,Delay=activeSettings.Delay,Limit=activeSettings.Limit,
                    Smart=new(true,0,0,0,true)
                };
                EndAt=end;
                oneTrip=action=="singleTrip";
                LogTrip(EndAt!=null?$"Overnight until {EndAt.Value.LocalDateTime:HH:mm}. Every {route.Minutes} minutes. Anti-AFK on.":"One supervised trip. No repeat or anti-AFK.",true);
                try{Start("pilot",route,-1);}
                catch(Exception ex){LogTrip(ex.Message);oneTrip=false;EndAt=NextAt=null;throw;}
                return;
        }
        PostRooms();
    }
    void FinishLearning()
    {
        var pass=learner!;
        if(task=="sample"&&!pass.SampleReady)return;
        if(!pass.CanFinish)return;
        if(task!="sample"&&pass.Count>0 && !pass.AtStart)
        {
            Report(new("learn","Match the start view",(int)((Now-takeStart)/1000),0,false,
                "Face the original landmark. When Start matched appears, finish again.",pass.Count));
            if(!Visible)Reveal();
            return;
        }
        learner=null;
        using(pass)
        {
            var recorder=capture!;
            capture=null;
            game.Record(0,null);Free(1,2,3);last=null;tray.Text=Text;
            try
            {
                var raw=recorder.Cut((int)(Now-takeStart));
                if(task=="sample"){
                    var sample=pass.HarvestSample(raw);
                    rooms.AttachHarvest(activeRoom!.Id,sample.Prompt,sample.Bar,sample.Hold);
                    vision.Store(sample.Prompt);vision.Store(sample.Bar);
                    PostRooms("Harvest learned. Return to the starting view before farming.");
                }else{
                    var learned=pass.Finish(raw);
                    rooms.Save(learned);
                    string next=rooms.Get(learned.Id).NeedsHarvest?"Start farming when ready. The first harvest is learned automatically.":"First run limited to one complete pass.";
                    PostRooms($"Mapped {learned.Route.Tables} tables"+(learned.Route.Deposit?" and storage":"")+". "+next);
                }
                Post(new{type="learned"});
            }
            catch(Exception ex)
            {
                Post(new{type="stopped",message=ex.Message});
            }
            Reveal();
        }
    }
}
