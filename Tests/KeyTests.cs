using RobAFK;
using OpenCvSharp;

internal static class KeyTests
{
    static readonly BagLocation bag=new(new(new(1920,1080),new(1920,1080),new(0,0,1920,1080)),1116,192);
    static StackTag Tag(string key,int col,int row=0,int x=1116)=>
        new(new(x+col*76,192+row*76,74,74),1,PriceBook.Default.Items.Single(i=>i.Key==key));
    static Dictionary<string,int> Keys(params string[] keys)=>keys.GroupBy(k=>k).ToDictionary(g=>g.Key,g=>g.Count());

    public static void Run(string dir,Action<bool,string> check)
    {
        var rooms=KeyRoom.All;
        var catalog=PriceBook.Default.Items.Select(i=>i.Key).ToArray();
        var expected=catalog.Where(k=>k.StartsWith("room_key_")||k.StartsWith("vip_key_")).Order().ToArray();
        check(expected.Length==19&&rooms.Select(r=>r.Key).Order().SequenceEqual(expected),
            "every room key and keycard has one entry, and Safe Keys have none");
        var pictures=KeyRoom.Pictures();
        check(rooms.All(r=>pictures.ContainsKey(r.Key)&&(r.Drills==0||pictures.ContainsKey(r.Tool)))&&
            pictures.ContainsKey("drill_symbol")&&pictures.Values.All(p=>p.StartsWith("data:image/webp;base64,UklGR")),"each key and drill has its game picture");
        check(rooms.All(r=>(r.Low==null)==(r.High==null)&&(r.Low==null||r.Low>0&&r.Low<=r.High)&&r.Drills is >=0 and <=3)&&
            rooms.Where(r=>r.Low==null).Select(r=>r.Key).Order().SequenceEqual(new[]{1,2,3,4,8,9,10,11,12}.Select(n=>"room_key_"+n).Order()),"estimates are ordered, and only rooms with random loot have none");

        var found=KeyBag.Find([Tag("vip_key_2",0),Tag("room_key_13",1),Tag("room_key_13",2),Tag("safe_key_3",3),
            Tag("laptop_4",4),Tag("vip_key_5",2,0,609)],bag);
        check(found.Count==2&&found["vip_key_2"]==1&&found["room_key_13"]==2,
            "only room keys in the Bag count, not Safe Keys or an open container");

        var at=DateTimeOffset.UtcNow;
        var watch=new KeyWatch(KeyBag.Empty);
        bool Look(KeyWatch w,long from,long to,Dictionary<string,int> keys,bool scroll=false)
        {
            bool changed=false;
            for(long t=from;t<=to;t+=50)changed|=w.Read(keys,t,at,scroll);
            return changed;
        }
        string Held(KeyWatch w)=>string.Join(" ",w.Bag.Keys.Select(k=>k.Key+"x"+k.Count).Order());
        check(!watch.Read(Keys("vip_key_1"),0,at)&&!Look(watch,50,300,Keys())&&Held(watch)=="","a single stray reading adds nothing");
        check(Look(watch,350,700,Keys("vip_key_1","vip_key_2"))&&Held(watch)=="vip_key_1x1 vip_key_2x1","a steady look fills the list");
        check(!Look(watch,750,2700,Keys("vip_key_1"))&&Look(watch,2750,3700,Keys("vip_key_1"))&&Held(watch)=="vip_key_1x1",
            "a covered slot is kept, a key that stays away is dropped");
        check(watch.Stale(4200)&&!watch.Close(at)&&!watch.Open,"closing an unchanged Bag keeps the list");
        check(!Look(watch,5000,5400,Keys())&&!watch.Close(at)&&Held(watch)=="vip_key_1x1","a glance is too short to drop a key");
        check(!Look(watch,6000,6800,Keys())&&watch.Close(at)&&Held(watch)=="","a proper look without the key drops it on close");

        watch=new(KeyBag.Empty);
        Look(watch,0,500,Keys("vip_key_1"));
        Look(watch,550,5000,Keys("room_key_6"),true);
        check(!watch.Close(at)&&Held(watch)=="room_key_6x1 vip_key_1x1","scrolling adds lower rows without losing the top ones");
        check(!Look(watch,6000,10000,Keys("vip_key_1"))&&!watch.Close(at)&&Held(watch)=="room_key_6x1 vip_key_1x1",
            "the top rows never drop a key found further down");
        Look(watch,10100,10500,Keys("vip_key_1"));
        watch.Partial();
        check(!Look(watch,10550,10950,Keys())&&!watch.Close(at)&&Held(watch)=="room_key_6x1 vip_key_1x1","the wheel also counts when stack prices are off");
        watch.Scan();
        check(watch.Fresh&&Look(watch,11000,11400,Keys("room_key_8","room_key_8"))&&!watch.Fresh&&Held(watch)=="room_key_8x2",
            "Scan bag starts a new list");
        watch.Scan();
        check(Look(watch,12000,12400,Keys())&&!watch.Fresh&&watch.Bag.Keys.Length==0,"an empty Bag finishes a scan too");

        string file=Path.Combine(dir,"keys.json");
        var saved=new KeyBag(at,[new("vip_key_2",1),new("room_key_6",2,true)]);
        saved.Save(file);
        check(KeyBag.Load(file) is {} loaded&&loaded.At==at&&loaded.Keys.SequenceEqual(saved.Keys)&&!File.Exists(file+".tmp"),"keys survive a restart");
        foreach(var bad in new[]{"{","null","""{"keys":[{"key":"safe_key_1","count":1}]}""","""{"keys":[{"key":"vip_key_1","count":0}]}""",
            """{"keys":[null]}""","""{"keys":[{"key":"vip_key_1","count":1},{"key":"vip_key_1","count":1}]}"""})
        {
            File.WriteAllText(file,bad);
            if(KeyBag.Load(file).Keys.Length!=0)throw new Exception("Accepted "+bad);
        }
        File.Delete(file);
        check(KeyBag.Load(file)==KeyBag.Empty,"a damaged or missing list starts empty");
    }

    // Local check: print the keys in a full game picture, one per line.
    public static void Replay(string path)
    {
        using var frame=Cv2.ImRead(path);
        var size=new System.Drawing.Size(frame.Width,frame.Height);
        var band=WorthReader.Band(size);
        using var strip=new Mat(frame,new Rect(band.X,band.Y,band.Width,band.Height));
        using var header=strip.CvtColor(ColorConversionCodes.BGR2GRAY);
        var spot=StackReader.Locate(header,size)??throw new InvalidDataException("No open Bag in the picture.");
        foreach(var tag in StackReader.Read(frame,PriceBook.Default)!.Tags)
            Console.WriteLine($"KEY {tag.Rate.Key} {tag.Slot.X},{tag.Slot.Y} {(KeyBag.Find([tag],spot).Count>0?"held":"skipped")}");
    }
}
