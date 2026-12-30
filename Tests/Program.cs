using RobAFK;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;
using System.Diagnostics;

static class Test
{
    static string dir=Directory.CreateTempSubdirectory("RobAFK-test-").FullName;
    static void Assert(bool ok,string msg){
        if(!ok)throw new Exception(msg);
        Console.WriteLine("PASS "+msg);
    }
    static void Engine(){
        var legacy=System.Text.Json.JsonSerializer.Deserialize<Library>(
            """{"routes":[],"active":0,"afk":false,"keys":[1,2,3,4,5],"jump":"Space","version":1}""",Storage.Json);
        Assert(legacy is {Winter:true,Snowfall:true} && legacy.Keys[0]==1,"legacy profiles preserve shortcut and snowfall preferences");
        var rec=new Recorder(true);
        rec.Press("W",true,0);rec.Press("E",true,100);rec.Press("E",true,104);
        rec.Move(4,-6,130);rec.Move(7,8,132);
        rec.Press("E",false,180);rec.Press("W",false,900);
        var r=new Route("Demo","Start here",true,[rec.Cut(1150),[]],30,5,2);
        var t=Timeline.Build(r);
        Assert(t.Duration==1150 && t.Events.Count==6 && t.Events[1].At==100 && t.Events[2] is {X:4,Y:-6,At:130} && t.Events[3] is {X:7,Y:8,At:132} && t.Events[4].At==180,"overlapping holds, key repeat, mouse path, trailing wait");
        rec=new Recorder(false);rec.Move(22,12,0);rec.Press("Left click",true,10);rec.Press("Left click",false,40);
        Assert(rec.Cut(60).Select(s=>s.Key).SequenceEqual(["Wait","Left click","Wait"]),"clicks with movement disabled");
        rec.Press("A",true,0);var p1=rec.Cut(110,true);rec.Press("A",false,60);
        Assert(p1[0].Ms==110&&rec.Cut(60)[0].Ms==60,"hold across table marker");
        var lib=Library.Empty with{Routes=[r]};
        var store=new Storage(Path.Combine(dir,"store"));store.Save(lib);store.Save(lib with{Afk=true});
        Assert(store.Load().Routes[0].Parts[0][2].Points![1][1]==7 && store.Load().Afk && File.Exists(Path.Combine(dir,"store","routes.json.bak")),"disk round trip and backup");
        List<Stroke> log=[];bool focus=true;
        var loop=new Runner(r,0,()=>focus,log.Add,true,"Space");
        for(int now=0;now<1805000;now+=5)loop.Tick(now);
        Assert(log.Count(s=>s.Key=="W"&&s.Down)==1&&log.Count(s=>s.Key=="Space"&&s.Down)==14,"30 minute interval with independent two-minute jumps");
        for(int now=1805000;now<=1806200;now+=5)loop.Tick(now);
        Assert(log.Count(s=>s.Key=="W"&&s.Down)==2&&loop.Read(1806200).Phase=="done","start-to-start timing and run limit");
        loop=new Runner(r with{Delay=0},0,()=>focus,log.Add,true,"Space");
        loop.Tick(0);loop.Tick(102);focus=false;loop.Tick(110);
        Assert(loop.Read(110).Paused&&log.TakeLast(2).All(s=>!s.Down),"focus loss releases all pressed keys");
        focus=true;loop.Resume(300);loop.Tick(2300);loop.Tick(4300);loop.Tick(5300);loop.Stop();
        Assert(log[^1].Key=="W"&&!log[^1].Down,"restart after pause, stop releases key");
        loop=new Runner(r,0,()=>true,log.Add,true,"Space",only:true);
        for(int now=0;now<=120000;now+=1000)loop.Tick(now);
        Assert(log[^1].Key=="Space"&&log[^1].Down,"standalone jump");
        loop.Tick(120100);loop.Tick(130000);
        Assert(!log[^1].Down && loop.Read(130000).Paused,"jump release and no backlog after sleep");
        focus=false;log.Clear();
        uint idle=0;
        loop=new Runner(r with{Delay=900},0,()=>focus,log.Add,true,"Space",cutoff:DateTimeOffset.Now.AddHours(1),idle:()=>idle);
        loop.Tick(10);focus=true;loop.Tick(250);
        Assert(loop.Read(250).Message.StartsWith("ROB RUN is focused.")&&loop.Read(250).Paused,"restoring focus updates the pause explanation");
        Assert(loop.Read(250) is {Detail:"Auto-resume in",Seconds:300},"show idle recovery instead of the frozen route delay");
        idle=300000;
        Assert(loop.Read(1250).Seconds==4,"an idle desktop still requires five seconds of stable focus");
        idle=30000;
        Assert(loop.Read(1500).Seconds==270,"new activity resets the displayed recovery deadline");
        idle=299999;loop.Tick(300000);
        Assert(loop.Read(300000).Paused&&log.Count==0,"no overnight inputs while user is active");
        idle=300000;loop.Tick(300001);
        Assert(!loop.Read(300001).Paused&&loop.Read(300001).Seconds==600&&log.Count==0,"idle recovery preserves the next scheduled start");
        loop.Pause(310000);loop.Tick(800000);
        Assert(loop.Read(800000).Paused,"manual pause never resumes on inactivity");
        loop=new Runner(r,0,()=>true,log.Add,false,"Space",cutoff:DateTimeOffset.UtcNow.AddSeconds(-1));
        loop.Tick(1);
        Assert(loop.Read(1).Phase=="done"&&log.Count==0,"expired overnight sessions cannot emit input");
        var hud=new FakeScene();
        loop=new Runner(r,0,()=>true,log.Add,true,"Space",only:true,vision:hud,cutoff:DateTimeOffset.Now.AddHours(1));
        for(int ms=0;ms<=120100;ms+=100)loop.Tick(ms);
        Assert(log.Count==2&&log[0] is {Key:"Space",Down:true}&&!log[1].Down,"final overnight wait can only jump");
        hud.Active.Add("inventory");
        for(int ms=120200;ms<=240000;ms+=100)loop.Tick(ms);
        Assert(loop.Read(240000).Paused&&log.Count==2,"final wait checks the HUD and blocks jumps in storage");
    }
    [STAThread]
    static int Main(string[] args){
        if(args is ["--simulate"]){
            try{Engine();FarmingSimulation.Run(Assert);return 0;}
            finally{Directory.Delete(dir,true);}
        }
        if(args.Length>0&&args[0]=="--displays"){
            try{DisplayTests.Run(dir,Assert,args.ElementAtOrDefault(1));return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        if(args is ["--built-in" or "--scaled"]){
            try{RoomReplay.BuiltIn(dir,Assert,args[0]=="--scaled");return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        if(args.Length==1&&args[0]=="--game-view")
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            var client=new RobRun();
            if(!client.Select()||!client.Focused())return 1;
            using var frame=client.Capture();
            using var small=new OpenCvSharp.Mat();
            OpenCvSharp.Cv2.Resize(frame,small,new OpenCvSharp.Size(960,540),0,0,OpenCvSharp.InterpolationFlags.Area);
            Console.Write(Convert.ToBase64String(small.ToBytes(".jpg")));
            return 0;
        }
        if(args.Length==2&&args[0]=="--read-position"){
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            try{ReferenceTests.Position(args[1]);return 0;}
            catch(Exception e){Console.WriteLine(e.Message);return 1;}
        }
        if(args.Length==3&&args[0]=="--inspect"){
            try{ReferenceTests.Inspect(args[1],args[2],dir,Assert);return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        if(args.Length==2&&args[0]=="--corner"){
            try{ReferenceTests.CheckCorner(args[1],dir,Assert);return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        if(args.Length==2&&args[0]=="--replay"){
            try{ReferenceTests.Run(args[1],dir,Assert);return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
        if(args is ["--recovery"]){
            try{RecoveryTests.Run(dir,Assert);return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        if(args is ["--sights",var seen]){FailureReplay.Sights(seen);return 0;}
        if(args is ["--failures",var profile,..]){FailureReplay.Run(profile,args.ElementAtOrDefault(2));return 0;}
        if(args.Length>=2&&args[0]=="--calibrate"){Calibrate.Check(args[1],args.Contains("--store"));return 0;}
        if(args.Length==2&&args[0]=="--prepare"){Calibrate.Prepare(args[1]);return 0;}
        if(args is ["--worth",var path,var bag,var stored]){
            WorthTests.Replay(path,bag=="none"?null:new(long.Parse(bag),long.Parse(stored)),Assert);
            return 0;
        }
        if(args is ["--inventory-timing",var imageFile]){InventoryTiming.Run(imageFile);return 0;}
        if(args is ["--containers",var samplesDir]){ContainerTests.Replay(samplesDir);return 0;}
        if(args is ["--stability",_,..]){ContainerStability.Replay(args[1..]);return 0;}
        if(args is ["--small-storage",var pathToShot]){ContainerTests.SmallStorage(pathToShot);return 0;}
        if(args is ["--stacks",var folder]){StackTests.Replay(folder);return 0;}
        if(args is ["--catalog",var samples]){CatalogTests.Replay(samples);return 0;}
        if(args is ["--collections",var sets]){CatalogTests.Replay(sets,true);return 0;}
        if(args is ["--exotic",var research]){ExoticTests.Replay(research);return 0;}
        if(args is ["--keys",var bagShot]){KeyTests.Replay(bagShot);return 0;}
        if(args is ["--bag-replay",var shotPath]){BagReplay.Run(shotPath);return 0;}
        ContainerTests.Run(Assert);
        InventoryTiming.Check(Assert);
        SteadyTests.Run(Assert);
        BagReplay.Colors(Assert);
        ExoticTests.Run(dir,Assert);
        CatalogTests.Run(dir,Assert);
        StackTests.Run(dir,Assert);
        KeyTests.Run(dir,Assert);
        WorthTests.Run(dir,Assert);
        Engine();
        FarmingSimulation.Run(Assert);
        SmartTests.Run(Assert);
        VisualTests.Run(dir,Assert);
        bool popupOnly=args.Contains("--popup-only");
        if(!popupOnly&&!args.Contains("--window"))return 0;
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
            "--disable-gpu --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling");
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); Application.EnableVisualStyles();
        if(!popupOnly)VisualTests.Overlay(Assert);
        using var signal=new AutoResetEvent(false);
        var game=new SimulatedGame();
        new KeyBag(DateTimeOffset.UtcNow,[new("room_key_9",1),new("vip_key_4",1),new("room_key_13",2),new("vip_key_5",1)]).Save(Path.Combine(dir,"keys.json"));
        using var app=new Popup(signal,dir,game);
        int exit=1;
        app.Shown+=async(_,_)=>{
            var w=(WebView2)app.Controls[0];
            async Task<string> Eval(string js)=>await w.ExecuteScriptAsync(js).WaitAsync(TimeSpan.FromSeconds(8));
            async Task Click(string act){
                Console.WriteLine("Popup control "+act);
                var result=await Eval("(()=>{const b=document.querySelector('[data-act=\""+act+"\"]');if(!b)return false;b.click();return true})()");
                if(result!="true")throw new Exception("Missing control "+act+" "+await Eval("document.body.innerText"));
                await Task.Delay(160);
            }
            async Task Until(string test,int ms=5000){
                var timer=Stopwatch.StartNew();
                while(timer.ElapsedMilliseconds<ms){
                    if(w.CoreWebView2!=null && await Eval(test)=="true")return;
                    await Task.Delay(100);
                }
                throw new Exception("Timeout "+test+" "+(w.CoreWebView2!=null?await Eval("document.body.innerText"):"no webview"));
            }
            async Task Snap(string name){
                if(popupOnly||args.Contains("--no-previews"))return;
                await Until("!snow.moving && !$('frame').getAnimations().length");
                await Eval("document.activeElement?.blur()"); // scripted clicks count as keyboard use
                using var image=new MemoryStream();
                await w.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,image)
                    .WaitAsync(TimeSpan.FromSeconds(10));
                image.Position=0;
                using var full=new Bitmap(image);
                int height=Math.Min(full.Height,app.PanelBounds.Height);
                using var crop=full.Clone(new Rectangle(0,full.Height-height,full.Width,height),full.PixelFormat);
                crop.Save(Path.Combine(dir,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            try{
                Console.WriteLine("Captures "+dir);
                await Until("!!document.querySelector('[data-act=farm]')",15000);
                await Task.Delay(350);await Snap("first");
                var viewport=app.Size;
                Assert(await Eval("document.documentElement.matches('.blackout.snowfall') && document.querySelector('h1').textContent==='Let it grow' && document.fonts.check('800 58px Archivo')")=="true",
                    "Blackout opens with the embedded font and the small live headline");
                await Eval("kind='pilot';status={phase:'running',seconds:103,completed:0,detail:'Table 4 · navigating',pilot:{tables:6,collected:7,active:4,carrying:true,growing:0}};go('mini')");
                await Until("!snow.moving && !!document.querySelector('.mini')");
                await Snap("strip");
                Assert(app.Size==viewport&&app.PanelBounds.Height<viewport.Height/2&&app.Region?.IsVisible(10,10)==false,
                    "a run shrinks the visible panel and releases desktop hit testing above it");
                await Eval("go('pilot')");
                await Click("settings");await Click("winter:scene");await Click("saveSettings");
                await Until("screen==='pilot'&&document.documentElement.matches('.winter.snowfall')");
                Assert(await Eval("document.documentElement.matches('.winter.snowfall') && (matchMedia('(prefers-reduced-motion: reduce)').matches ? getComputedStyle(document.querySelector('.flurry'),'::before').animationName==='none' : getComputedStyle(document.querySelector('.flurry'),'::before').animationName==='winter-drift')")=="true",
                    "winter scene follows the system motion preference");
                Assert(await Eval("getComputedStyle(document.querySelector('.primary')).backgroundImage.includes('rgb(168, 230, 255)')")=="true",
                    "main action uses the light winter gradient");
                Assert(await Eval("getComputedStyle(document.querySelector('[data-act=farm]'),'::after').backgroundImage.startsWith('url(\"data:image/svg+xml') && getComputedStyle(document.querySelector('[data-act=farm]'),'::after').pointerEvents==='none'")=="true",
                    "the snow cap leaves the farming button clickable");
                app.Hide();
                await Until("getComputedStyle(document.querySelector('.flurry'),'::before').animationPlayState==='paused'");
                Assert(await Eval("""
                    (()=>{
                      const layers=document.querySelector('.flurry').getAnimations({subtree:true});
                      const reduced=matchMedia('(prefers-reduced-motion: reduce)').matches;
                      if(layers.length!==(reduced?0:2))return false;
                      layers.forEach((layer,i)=>layer.currentTime=1234+i*500);
                      render();
                      const times=winter.phases();
                      return times.length===layers.length&&times.every((t,i)=>Math.abs(t-(1234+i*500))<1);
                    })()
                    """)=="true","refresh preserves both snow layers and respects reduced motion");
                app.Show();
                await Until("getComputedStyle(document.querySelector('.flurry'),'::before').animationPlayState==='running'");
                Assert(await Eval("document.body.innerText.includes('Six tables') && document.body.innerText.includes('Stand in your usual corner') && document.querySelectorAll('.primary').length===1")=="true"&&game.Log.Count==0,
                    "clean profile opens the built-in room without sending input");
                Assert(await Eval("!document.querySelector('[data-act=switchStart]') && document.body.innerText.includes('Start farming')")=="true"&&game.Log.Count==0,
                    "corner starts need no position selector");
                await Click("settings");await Click("winter:blackout");await Click("saveSettings");
                await Until("screen==='pilot'&&blackout()");
                Assert(new Storage(dir).Load().Theme=="blackout","Blackout selection persists");
                Assert(await Eval("document.querySelector('.keyStrip small').textContent==='5 in your bag'")=="true","home shows the keys from the last look in the Bag");
                await Click("keys");await Until("[...document.querySelectorAll('.keysPage img')].every(i=>i.naturalWidth>0)");await Snap("keys");
                Assert(await Eval("(()=>{const t=[...document.querySelectorAll('.keyTile')],p=t.map(b=>b.querySelector('b').textContent);return t.length===19&&p[0]==='$835k'&&p[1]==='$98k'&&p.at(-1)==='Unknown'&&t.filter(b=>b.querySelector('.keyHeld')).length===4})()")=="true",
                    "every key is listed by estimate with its picture, and the four in the Bag are marked");
                await Click("keys:pick:room_key_13");
                Assert(await Eval("['Strip Club','You have 2','$98k','$78k to $118k','2 Mini Drills'].every(t=>document.querySelector('.keyInfo').innerText.includes(t))")=="true",
                    "a key shows its room, estimate and drills");
                await Click("keys:scan");await Until("!!document.querySelector('.keyWait')");
                await Click("keys:scan");await Until("!document.querySelector('.keyWait')");
                Assert(game.Log.Count==0&&KeyBag.Load(Path.Combine(dir,"keys.json")).Keys.Length==4,"a cancelled scan keeps the list and sends no input");
                await Click("back");
                await Click("worth:open");await Snap("net-worth-empty");
                await Click("price:toggle");
                await Click("price:open");await Snap("stack-prices");
                Assert(await Eval("document.querySelectorAll('.priceItem').length===512&&document.querySelector('.switch').getAttribute('aria-checked')==='true'")=="true",
                    "stack overlay works independently of net worth scans");
                await Eval("$('priceCollection').value='All';$('priceCollection').dispatchEvent(new Event('input',{bubbles:true}))");
                Assert(await Eval("document.querySelectorAll('.priceItem').length===108")=="true","all collection variants show in one filter");
                await Eval("$('priceCollection').value='Basic Collection 1';$('priceCollection').dispatchEvent(new Event('input',{bubbles:true}))");
                await Snap("collections");
                Assert(await Eval("document.querySelectorAll('.priceItem').length===4")=="true","filter shows just four required items");
                await Click("price:edit:alcohol_box_1");await Snap("collection-detail");
                Assert(await Eval("document.querySelectorAll('.lootUses b').length===2&&document.body.innerText.includes('×10')")=="true","an item shows both collections and quantities");
                await Click("back");
                await Eval("$('priceCollection').value='';$('priceCollection').dispatchEvent(new Event('input',{bubbles:true}))");
                await Click("price:editor");await Until("$('lootPreview')?.naturalWidth===764");await Snap("loot-editor");
                await Click("price:flip:solo");
                Assert(await Eval("document.querySelector('[aria-label=\"Solo sale total (+50%)\"]').ariaChecked==='false'")=="true","solo estimates can be switched off");
                await Click("price:flip:solo");
                var preview=await Eval("$('lootPreview').src");
                await Click("price:display:Per slot");await Click("price:tab:Highlights");
                await Until("$('lootPreview')?.naturalWidth===764");await Snap("loot-highlights");
                Assert(preview!=await Eval("$('lootPreview').src"),"slot pricing changes the native preview");
                await Eval("document.querySelector('[data-loot=collection]').value='Basic Collection 1';document.querySelector('[data-loot=collection]').dispatchEvent(new Event('input',{bubbles:true}))");
                await Click("price:flip:pulse");
                await Click("price:tab:Colors");await Snap("loot-colors");
                await Eval("document.querySelector('[data-loot=epic]').value='#88aaff';document.querySelector('[data-loot=epic]').dispatchEvent(new Event('input',{bubbles:true}))");
                await Click("price:apply");await Until("!!$('priceQuery')");
                Assert(PriceBook.Load(Path.Combine(dir,"stack-prices.json")).Overlay is {PerSlot:true,Pulse:true,Epic:"#88AAFF",Collection:"Basic Collection 1"},"editor changes survive save and reload");
                await Click("price:format");
                await Until("document.querySelector('.priceExample').textContent==='$60,000'");
                await Click("price:format");
                await Until("document.querySelector('.priceExample').textContent==='$60K'");
                await Eval("$('priceQuery').value='Harvest Bag';$('priceQuery').dispatchEvent(new Event('input',{bubbles:true}))");
                Assert(await Eval("document.querySelectorAll('.priceItem').length===3")=="true","price search finds all harvest tiers");
                await Eval("$('priceTier').value='Epic';$('priceTier').dispatchEvent(new Event('input',{bubbles:true}))");
                Assert(await Eval("document.querySelectorAll('.priceItem').length===1")=="true","rarity filter isolates one price");
                await Click("price:edit:0-Epic");
                await Eval("$('priceUnit').value='6,400'");
                await Click("price:save");
                await Until("document.body.innerText.includes('$6,400')");
                await Click("price:edit:0-Epic");await Click("price:reset");
                await Until("document.body.innerText.includes('$6,000')");
                await Click("price:toggle");await Click("back");
                await Click("worth:toggle");
                Assert(await Eval("document.querySelector('.switch').getAttribute('aria-checked')==='true'")=="true","net worth scanning is opt-in");
                await Click("worth:add");
                await Eval("$('bagValue').value='-5';$('storageValue').value='1.506.000'");
                await Click("worth:save");
                Assert(await Eval("!!document.querySelector('.notice')")=="true","net worth rejects negative amounts");
                await Eval("$('bagValue').value='548,158';$('excludedValue').value='2,054,159'");
                await Click("worth:save");
                Assert(await Eval("!!$('excludedValue')&&document.body.innerText.includes('combined balance')")=="true","excluded amount cannot exceed the balance");
                await Eval("$('excludedValue').value='25,000'");
                await Click("worth:save");
                await Until("document.body.innerText.includes('$2,054,158')");
                Assert(await Eval("document.querySelector('.soloPayout').textContent==='$3,043,737'")=="true","manual solo sale estimate excludes cash entirely");
                foreach(int amount in new[]{606000,610000,599200,675000,700300,698500,780000})
                {
                    await Click("worth:add");
                    await Eval($"$('bagValue').value='{amount}';$('excludedValue').value='25000'");
                    await Click("worth:save");
                }
                await Snap("net-worth");
                Assert(await Eval("document.querySelectorAll('.worthPlot circle').length===8 && document.body.innerText.includes('+$231,842')")=="true","chart and change agree with manual entries");
                await Click("worth:history");await Snap("net-worth-history");
                Assert(await Eval("document.querySelector('.worthBonus').textContent==='Solo $3,391,500 · +$1,130,500 bonus'")=="true","history bonus uses only qualifying loot");
                await Click("worth:clear");await Click("back");
                Assert(await Eval("document.querySelectorAll('.worthRecord').length===8")=="true","cancel keeps net worth snapshots");
                await Click("worth:clear");await Click("yes");
                await Until("document.body.innerText.includes('Track your first total')");
                await Click("back");
                Assert(game.Log.Count==0,"net worth controls never send game inputs");
                await Click("visuals");
                await Until("document.getElementById('vScene')?.dataset.ready==='true'");
                await Click("vis:tone:1");await Snap("colours");
                var graded=await Eval("$('vScene').toDataURL()");
                await Click("vis:compare");
                Assert(graded!=await Eval("$('vScene').toDataURL()"),"screenshot changes when comparing Competitive to Original");
                await Click("vis:compare");
                Assert(graded==await Eval("$('vScene').toDataURL()"),"comparison restores the preset preview");
                await Click("vis:adjust");
                Assert(await Eval("document.querySelector('[data-range=saturation]').value==='40'")=="true","Competitive opens with increased vibrance");
                await Click("vis:sights");
                var initialSight=app.PreviewPixels;
                Assert(initialSight is {Length:96*96*4}&&initialSight.Any(x=>x!=0),"gallery previews at native size with no saved visual settings");
                await Eval("document.querySelectorAll('.vGrid button')[8].dispatchEvent(new PointerEvent('pointermove',{pointerType:'mouse'}))");
                await Task.Delay(100);
                var hovered=app.PreviewPixels!;
                Assert(!hovered.SequenceEqual(initialSight!)&&await Eval("document.querySelector('.vRow b').textContent==='Precision'")=="true",
                    "hover auditions another crosshair without selecting it");
                await Eval("document.querySelectorAll('.vGrid button')[8].dispatchEvent(new PointerEvent('pointerleave'))");
                await Task.Delay(100);
                Assert(app.PreviewPixels!.SequenceEqual(initialSight!),"leaving a preset restores the selection");
                await Click("vis:pick:8");await Snap("crosshairs");
                Assert(app.PreviewPixels!.SequenceEqual(hovered),"selecting a preset previews it on screen");
                await Click("vis:colour");
                Assert(app.PreviewPixels==null,"switching tabs removes the screen preview");
                await Click("vis:sights");
                Assert(await Eval("document.querySelectorAll('.vGrid button').length===24")=="true","24 preset crosshairs");
                await Click("vis:edit");await Click("vis:shape:0");await Click("vis:hex:2");await Snap("crosshair-editor");
                var edited=app.PreviewPixels!;
                Assert(!edited.SequenceEqual(hovered),"shape and colour edits update the screen preview");
                await Click("vis:zoom");
                Assert(edited.SequenceEqual(app.PreviewPixels!),"sample zoom never magnifies the screen preview");
                await Eval("(()=>{const n=document.querySelector('[data-range=size]');n.value=17;n.dispatchEvent(new Event('input',{bubbles:true}))})()");
                await Task.Delay(100);
                Assert(!edited.SequenceEqual(app.PreviewPixels!)&&!File.Exists(Path.Combine(dir,"visuals.json")),
                    "slider changes are live and do not write settings");
                await Click("back");
                Assert(hovered.SequenceEqual(app.PreviewPixels!),"leaving editor restores selected preset");
                await Click("back");
                Assert(app.PreviewPixels==null,"leaving gallery clears draft overlay");
                await Click("visuals");await Click("vis:colour");await Click("vis:tone:1");await Click("vis:sights");
                await Click("vis:edit");await Click("vis:hex:2");
                await Click("vis:save");
                await Until("!!document.querySelector('[data-act=farm]')");
                string visualFile=Path.Combine(dir,"visuals.json");
                Assert(app.PreviewPixels==null,"saving removes temporary pixels");
                var visual=VisualPrefs.Load(visualFile)!;
                Assert(visual.Enabled&&visual.Saved.Single().Hex=="#8CFF52"&&visual.Colour.Saturation==40&&game.Log.Count==0,
                       "popup saves a colour preset and custom crosshair without game input");
                await Click("visuals");await Click("vis:off");
                await Until("!!document.querySelector('[data-act=farm]')");
                Assert(VisualPrefs.Load(visualFile) is {Enabled:false,Saved.Length:1} clean&&clean.Colour==Colour.Original,
                    "disable both keeps saved designs");
                await Click("mode:repeat");await Snap("repeat");
                await Eval("(()=>{const i=document.querySelector('[data-field=interval]');i.value='60';i.dispatchEvent(new Event('change',{bubbles:true}))})()");
                await Until("room().settings.minutes===60");
                Assert(await Eval("chosenMode()==='repeat'")=="true","quick interval updates the selected room in place");
                await Eval("(()=>{const i=document.querySelector('[data-field=interval]');i.value='Custom…';i.dispatchEvent(new Event('change',{bubbles:true}))})()");
                Assert(await Eval("$('passes').value==='0'")=="true","repeat opens the schedule with repeat selected");
                await Click("back");await Click("mode:once");await Click("roomOptions");await Snap("options");
                await Click("roomOption:waitForAll");await Click("back");
                Assert(await Eval("document.body.innerText.includes('Skips unripe plants')")=="true","ready-only mode explains when it stops");
                await Click("roomOptions");await Click("roomOption:waitForAll");await Click("back");
                await Click("settings");
                await Eval("document.querySelector('[data-field=key0]').value='F2'");
                await Click("winter:snow");await Click("winter:classic");
                Assert(await Eval("!document.documentElement.matches('.winter,.snowfall') && document.querySelector('[data-field=key0]').value==='F2'")=="true",
                    "theme preview preserves edited shortcuts");
                await Click("back");
                Assert(await Eval("screen==='pilot' && document.documentElement.matches('.blackout.snowfall')")=="true","back discards the theme preview and returns to the room");
                await Click("settings");await Click("winter:classic");await Click("saveSettings");
                await Until("screen==='pilot' && !document.documentElement.matches('.winter')");
                await Snap("classic");
                Assert(await Eval("getComputedStyle(document.querySelector('[data-act=farm]'),'::after').content==='none'")=="true","classic has no snow cap");
                Assert(!new Storage(dir).Load().Winter,"classic theme persists");
                await Click("settings");await Click("winter:scene");await Click("winter:snow");await Click("saveSettings");
                await Until("screen==='pilot' && document.documentElement.matches('.winter:not(.snowfall)')");
                Assert(new Storage(dir).Load() is {Winter:true,Snowfall:false},"winter can be saved without snow");
                await Click("settings");await Click("winter:snow");await Click("saveSettings");
                await Until("screen==='pilot' && document.documentElement.matches('.winter.snowfall')");
                await Click("settings");await Click("winter:blackout");await Click("saveSettings");
                await Until("screen==='pilot'&&blackout()");
                await Eval("kind='pilot';status={phase:'paused',paused:true,detail:'Paused',seconds:5,message:'Start · Two different route positions still match. Set this corner or face Harvest and choose Resume.',pilot:{tables:6,collected:0,growing:0,locating:true,canSetStart:true}};go('mini')");
                await Until("!!document.querySelector('[data-act=setStart]')");
                await Snap("corner");
                Assert(await Eval("document.body.innerText.includes('Use this corner & start') && !document.body.innerText.includes('different route positions')")=="true","paused room shows local corner recovery");
                await Eval("go('pilot')");
                await Click("home");
                await Click("selectRoom:"+BuiltInRoom.Id);
                await Until("!!document.querySelector('[data-act=farm]')");
                Assert(new Rooms(dir).Selected==BuiltInRoom.Id&&game.Log.Count==0,"Macros opens the bundled room without starting it");
                await Click("home");
                await Click("new");await Click("motion");await Click("deposit");await Snap("record");
                await Click("capture");
                await Until("!!document.querySelector('[data-act=next]')",7000);
                game.Recorder!.Press("E",true,20);
                game.Recorder.Press("E",false,120);
                await Task.Delay(160);
                await Click("next");await Click("finish");await Click("save");
                await Until("!!document.querySelector('[data-act=edit]')");
                var route=new Storage(dir).Load().Routes[0];
                Assert(route.Parts[0].Any(s=>s.Key=="E"&&s.Ms>=50),"recording into saved route");
                await Click("hour");await Click("afk");await Snap("home");
                await Click("smart");await Snap("smart");await Click("calibrate");await Snap("calibration");await Click("back");await Click("smartSave");
                await Click("edit");await Snap("edit");
                await Click("test");await Until("!!document.querySelector('[data-act=save]')",9000);
                Assert(game.Log.Count==2&&game.Log[0].Down&&!game.Log[1].Down,"test once replayed the press and release to simulated target");
                await Click("back");await Click("run");await Click("stop");
                await Click("settings");await Snap("settings");await Click("saveSettings");
                Assert(await Eval("!!document.querySelector('[data-act=run]')")=="true","native settings and stop workflow");
                await Click("settings");await Click("calibrate");await Click("pair");
                app.Shortcut(1);
                game.Progress=true;app.Shortcut(2);
                await Until("!!document.querySelector('[data-act=saveRef]')");
                await Snap("crop");
                await Click("saveRef");await Until("document.body.innerText.includes('Harvest in progress')");
                await Click("saveRef");
                await Until("!!document.querySelector('[data-act=pair]')");
                var vision=new Vision(dir);
                Assert(vision.Load("harvest")!=null&&vision.Load("progress")!=null,"paired capture, crop and save");
                var rooms=new Rooms(dir);
                var id=Guid.NewGuid();
                var prompt=vision.Load("harvest")!;
                var fakeRoute=new Route("Grow Room 1","",true,[[new("W",500),new("E",180)],[new("S",500)]]);
                var home=new Landmark([]);
                rooms.Save(new(id,fakeRoute,[prompt,prompt with{Key="hud"}],home,[new(home,[]),new(home,[])]));
                var options=rooms.Get(id).Settings;
                await Eval($"send('selectRoom',{{id:'{id}'}})");
                await Until("!!document.querySelector('[data-act=farm]')");
                await Snap("autopilot");await Click("mode:night");await Snap("overnight");
                await Eval("$('endTime').value=localTimeAfter(-1)");
                await Click("farm");
                Assert(app.EndAt==null&&await Eval("!!document.querySelector('.notice')")=="true","overnight rejects an expired stop time");
                await Click("hours:2");await Click("farm");
                await Until("!!document.querySelector('[data-act=stop]')");
                Assert(app.EndAt is {} end&&(end-DateTimeOffset.Now).TotalMinutes is >118 and <=120,
                    "overnight popup arms the requested local cutoff");
                await Click("stop");
                await Until("!!document.querySelector('[data-act=farm]')");
                Assert(app.EndAt==null&&rooms.Get(id).Settings==options&&game.Log.Count==2,
                    "early stop clears overnight state without changing the room or sending inputs");
                exit=0;
            }
            catch(Exception e){Console.WriteLine(e);}
            finally{Application.Exit();}
        };
        Application.Run(app);
        return exit;
    }
}


sealed class SimulatedGame:IGame
{
    public bool Progress;
    public OpenCvSharp.Mat Capture()
    {
        var frame=OpenCvSharp.Mat.Zeros(600,1000,OpenCvSharp.MatType.CV_8UC1).ToMat();
        OpenCvSharp.Cv2.PutText(frame,Progress?"HARVEST":"Harvest",new OpenCvSharp.Point(422,315),OpenCvSharp.HersheyFonts.HersheySimplex,1,OpenCvSharp.Scalar.White,3);
        return frame;
    }
    public Recorder? Recorder;
    public List<Stroke> Log=[];
    public bool Select()=>true;
    public bool Focused()=>true;
    public void Activate(){}
    public void Record(nint window,Recorder? recorder)=>Recorder=recorder;
    public void Read(nint handle,Recorder recorder,int at){}
    public void Send(Stroke stroke)=>Log.Add(stroke);
}
