namespace RobAFK;

internal static class Checkpoints
{
    // Find groups of repeated interaction taps, then put the approach after
    // the last harvest wait into the following section. Never split a hold.
    public static Route Split(Route input)
    {
        input.Validate();
        var flat=new List<(Step Step,int At,int End,int Before)>();
        int end=0;
        foreach(var part in input.Parts)
        {
            int origin=end;
            foreach(var step in part)
            {
                int at=Math.Max(origin,end-step.Overlap);
                flat.Add((step,at,at+step.Ms,end));
                end=Math.Max(end,at+step.Ms);
            }
        }
        var groups=new List<int>();
        int previous=-10000;
        for(int i=0;i<flat.Count;i++)
        {
            var s=flat[i];
            if(s.Step.Key!="E")continue;
            if(s.At-previous>=2200)groups.Add(i);
            previous=s.End;
        }
        int g=flat.FindLastIndex(s=>s.Step.Key=="G");
        int tab=flat.FindLastIndex(s=>s.Step.Key=="Tab");
        bool deposit=g>=0 && tab>g && groups.Count>1 && groups[^1]<g;
        int tables=groups.Count-(deposit?1:0);
        if(tables is <1 or >6 || (g>=0&&!deposit))
            throw new InvalidDataException("Could not isolate 1–6 tables and an optional E/G/Tab deposit. Use manual markers.");
        bool Safe(int i)=>i==flat.Count || (flat[i].Step.Overlap==0 && flat.Skip(i).All(x=>x.At>=flat[i].Before));
        var cuts=new List<int>{0};
        for(int j=0;j<groups.Count;j++)
        {
            int first=groups[j],until=j+1<groups.Count?groups[j+1]:flat.Count;
            int start=deposit&&j==groups.Count-1?tab+1:first+1;
            int next=until;
            for(int i=start;i<until;i++)
            {
                var s=flat[i];
                if(!Safe(i))continue;
                if(s.Step.Key is "W" or "A" or "S" or "D" or "Shift" ||
                    (s.Step.Key=="Move" && s.Step.Ms>=70 && s.At-flat[first].At>3000))
                {next=i;break;}
            }
            if(!Safe(next))throw new InvalidDataException("Overlapping actions cross a table boundary. Separate them in Edit first.");
            cuts.Add(next);
        }
        cuts.Add(flat.Count);
        var parts=cuts.Zip(cuts.Skip(1),(a,b)=>flat.GetRange(a,b-a).Select(x=>x.Step).ToArray()).ToArray();
        var result=input with{Parts=parts,Deposit=deposit,Name=input.Name[..Math.Min(input.Name.Length,40)]+" · split",Smart=new()};
        var before=Timeline.Build(input);
        var after=Timeline.Build(result);
        if(before.Duration!=after.Duration || !before.Events.SequenceEqual(after.Events))
            throw new InvalidDataException("Could not preserve timing across sections.");
        return result;
    }
    public static Route Section(Route r,int i)
    {
        if(i<0||i>=r.Parts.Length)throw new ArgumentException("Select a section first.");
        return r with {Parts=[r.Parts[i],[]],Deposit=false,Smart=null};
    }
}
