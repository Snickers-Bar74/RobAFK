using RobAFK;

internal static class FarmingSimulation
{
    public static void Run(Action<bool,string> check)
    {
        const int seed=81273, runs=10000;
        var random=new Random(seed);
        int completed=0, paused=0, accepted=0, rejected=0;
        for(int run=0;run<runs;run++)
        {
            void Require(bool ok,string issue)
            {
                if(!ok)throw new Exception($"seed {seed}, run {run}: {issue}");
            }
            var parts=Enumerable.Range(0,6).Select(_=>new Step[]{
                new("W",random.Next(150,600)),new("E",5000)
            }).Append([new Step("S",900)]).ToArray();
            var route=new Route("Simulation","",false,parts,Delay:0,Limit:1);
            bool focused=true;
            var held=new HashSet<string>();
            int harvests=0;
            var runner=new Runner(route,0,()=>focused,s=>{
                Require(!s.Down||focused,"input after focus loss");
                Require(s.Down?held.Add(s.Key):held.Remove(s.Key),"unpaired input");
                if(s.Down&&s.Key=="E")harvests++;
            },false,"Space");
            int fault=random.Next(3), at=random.Next(50,30000);
            for(int t=0;t<40000;t+=random.Next(15,110))
            {
                if(t>=at&&fault!=0)
                {
                    focused=fault!=1;
                    runner.Tick(t+(fault==2?750:0));
                    Require(runner.Read(t).Paused&&held.Count==0,"unsafe interruption");
                    paused++;
                    break;
                }
                runner.Tick(t);
            }
            if(fault==0)
            {
                Require(runner.Read(40000).Completed==1&&harvests==6&&held.Count==0,"incomplete route");
                completed++;
            }

            // Independent HUD traces test evidence, including a stall just after the first sample.
            var bar=new HarvestEvidence();
            int trace=random.Next(5);
            int gap=trace==4?random.Next(800,940):0;
            bar.Observe(0,true,0,false);
            for(int t=gap+100;t<=5100;t+=random.Next(70,135))
                bar.Observe(t,true,trace switch{1=>0,2=>20,3=>Math.Min(70,t/50),_=>t/50},false);
            bar.Observe(5200,false,0,true);
            bar.Observe(5300,false,0,true);
            bool ok=bar.Observe(5400,false,0,true);
            Require(ok==(trace<2),$"HUD trace {trace} returned {ok}");
            if(ok)accepted++;else rejected++;

            long bag=random.Next(1,2000000), storage=random.Next(1,2000000);
            long a=random.NextInt64(bag+1), b=random.NextInt64(storage+1);
            SoloTotal[] panels=[new(default,bag,a,false,false),new(default,storage,b,false,true)];
            var pair=new Balances(bag,storage);
            Require(SoloTotal.Combined(panels,pair)==a+b &&
                SoloTotal.Estimate(a+b)==(long)Math.Ceiling((a+b)*1.5m),"loot rounding");
            Require(SoloTotal.Combined(panels,new(bag,storage+1))==null,"stale storage");
            panels[0]=panels[0] with{VisibleOnly=true};
            Require(SoloTotal.Combined(panels,pair)==null,"partial scan");
        }
        check(completed+paused==runs,$"{runs} routes ({completed} completed, {paused} interrupted), HUD ({accepted} accepted, {rejected} rejected), {runs} loot pairs");
    }
}
