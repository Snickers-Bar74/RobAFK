using RobAFK;
using OpenCvSharp;
using System.Text.Json;
internal static class Calibrate
{
    public static void Prepare(string root)
    {
        var storage=new Storage(root);
        var library=storage.Load();
        const string label="Smart · Six tables + nightstand";
        if(library.Routes.Any(r=>r.Name==label))throw new InvalidDataException("The copy already exists.");
        var split=Checkpoints.Split(library.Routes[library.Active]);
        if(split.Tables!=6 || !split.Deposit || split.Parts.Any(part=>part.Length==0))
            throw new InvalidDataException("Active route changed. Check the split before saving.");
        var copy=split with{Name=label,Smart=new(true),Limit=1,Note="Stand at the corner with the framed plan to your left"};
        // Validate the movement layout separately from reference availability.
        // The production runner always requires all real templates before starting.
        _=new SmartRun(copy,new FakeScene(),_=>throw new InvalidOperationException());
        string backup=Directory.CreateDirectory(Path.Combine(root,"BeforeSmart-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"))).FullName;
        foreach(string f in new[]{"routes.json","routes.json.bak"})
            if(File.Exists(Path.Combine(root,f)))File.Copy(Path.Combine(root,f),Path.Combine(backup,f));
        storage.Save(library with{Routes=[..library.Routes,copy]});
        var result=storage.Load();
        if(result.Active!=library.Active || result.Routes.Length!=library.Routes.Length+1 ||
            JsonSerializer.Serialize(result with{Routes=result.Routes[..^1]},Storage.Json)!=JsonSerializer.Serialize(library,Storage.Json))
            throw new InvalidOperationException("Verify library against "+backup);
        Console.WriteLine($"Appended one smart copy. Original {library.Routes.Length} routes and selection verified. Backup {backup}");
    }
    public static void Check(string folder,bool store)
    {
        var root=Path.GetDirectoryName(folder)!;
        var vision=new Vision(root);
        var pending=new List<Reference>();
        foreach(var line in File.ReadAllLines(Path.Combine(folder,"boxes.txt")))
        {
            if(string.IsNullOrWhiteSpace(line))continue;
            var p=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
            using var source=Cv2.ImRead(Path.Combine(folder,p[1]+".png"),ImreadModes.Grayscale);
            var box=new Rect(int.Parse(p[2]),int.Parse(p[3]),int.Parse(p[4]),int.Parse(p[5]));
            var r=Vision.Make(source,p[0],box,int.Parse(p[6]),double.Parse(p[7],System.Globalization.CultureInfo.InvariantCulture));
            Console.WriteLine(r.Key+" "+r.Threshold);
            if(r.Key=="grid"){
                var bag=Vision.Make(source,"bag",new Rect(1126,199,50,48),1,.86);
                Console.WriteLine("Detected slots "+string.Join(" ",Vision.Bags(source,r,bag)));
                pending.Add(r);
                continue;
            }
            foreach(var image in Directory.GetFiles(folder,"*.png"))
            {
                if(Path.GetFileName(image).Contains('-') && !Path.GetFileName(image).Contains("780419"))continue;
                using var frame=Cv2.ImRead(image,ImreadModes.Grayscale);
                var m=Vision.Find(frame,r);
                Console.WriteLine($"  {Path.GetFileNameWithoutExtension(image)} {m.Score:F3} {m.Dx},{m.Dy} {(m.Found?"match":"")}");
            }
            pending.Add(r);
        }
        if(store)foreach(var r in pending)vision.Store(r);
        string saved=Path.Combine(root,"routes.json");
        if(File.Exists(saved))
        {
            var db=new Storage(root).Load();
            var route=Checkpoints.Split(db.Routes[db.Active]);
            Console.WriteLine("Split: "+string.Join(", ",route.Parts.Select(p=>p.Length)));
            if(store&&vision.Load("progress")!=null){
                var session=new LiveVision(vision,()=>throw new Exception());
                _=new SmartRun(route,session,_=>{});
                Console.WriteLine("Smart route validated");
            }
        }
    }
}
