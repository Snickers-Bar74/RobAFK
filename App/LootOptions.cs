using System.Globalization;
using System.Text.Json;

namespace RobAFK;

internal static class LootCollections
{
    public static readonly Dictionary<string,Dictionary<string,int>> Sets=Load();
    static readonly HashSet<string> Members=Sets.Values.SelectMany(items=>items.Keys).ToHashSet();

    static Dictionary<string,Dictionary<string,int>> Load()
    {
        using var stream=typeof(LootCollections).Assembly.GetManifestResourceStream("RobAFK.Presets.Collections.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,int>>>(stream)!;
    }

    public static bool Matches(string item,string filter)=>
        filter=="All"?Members.Contains(item):Sets.TryGetValue(filter,out var items)&&items.ContainsKey(item);
}

internal sealed record LootOptions
{
    public bool PerSlot {get;init;}
    public bool Solo {get;init;}=true;
    public float Size {get;init;}=13.5f;
    public int Opacity {get;init;}=100;
    public string Align {get;init;}="Left";
    public int Minimum {get;init;}
    public int Highlight {get;init;}
    public bool Pulse {get;init;}
    public string Collection {get;init;}="All";
    public string Common {get;init;}="#D9DDE1";
    public string Uncommon {get;init;}="#63D98F";
    public string Epic {get;init;}="#B79CF6";
    public string Legendary {get;init;}="#F4C452";
    public string Exotic {get;init;}="#FF6B63";

    // Upgrade the previous stock appearance without discarding personal
    // prices, filters, palette edits or user-selected highlight thresholds.
    internal LootOptions UpgradeLabels()
    {
        var defaults=new LootOptions();
        bool stock=Size==12&&Align=="Center"&&Opacity==100;
        return this with {
            Size=stock?defaults.Size:Size,Align=stock?defaults.Align:Align,
            Highlight=Highlight==50000?0:Highlight,
            Common=Common=="#F5F5F5"?defaults.Common:Common,
            Uncommon=Uncommon=="#86E6A8"?defaults.Uncommon:Uncommon,
            Epic=Epic=="#CEABFF"?defaults.Epic:Epic,
            Legendary=Legendary=="#FFCB6E"?defaults.Legendary:Legendary,
            Exotic=Exotic=="#FF7F7F"?defaults.Exotic:Exotic
        };
    }

    public void Validate()
    {
        if(Size is <10 or >15||Opacity is <35 or >100||Align is not ("Left" or "Center" or "Right")||
            Minimum is <0 or >999999999||Highlight is <0 or >999999999||
            Collection==null||Collection is not ("All" or "Off")&&!LootCollections.Sets.ContainsKey(Collection))
            throw new InvalidDataException("Invalid overlay settings.");
        foreach(var color in new[]{Common,Uncommon,Epic,Legendary,Exotic})
            if(color is not {Length:7}||color[0]!='#'||!color[1..].All(Uri.IsHexDigit))
                throw new InvalidDataException("Choose a valid rarity color.");
    }
    public Color Accent(string tier)
    {
        var hex=tier switch{"Uncommon"=>Uncommon,"Epic"=>Epic,"Legendary"=>Legendary,"Exotic"=>Exotic,_=>Common};
        return Color.FromArgb(255,Color.FromArgb(int.Parse(hex.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture)));
    }

    public bool Mark(StackTag t)=>LootCollections.Matches(t.Rate.Key,Collection);
    public bool Valuable(StackTag t)=>Highlight>0&&t.Value>=(long)Highlight*t.Spaces;
    public bool ShowPrice(StackTag t)=>t.CountKnown&&t.Value>=(long)Minimum*t.Spaces;
    public string Text(StackTag t,bool full)
    {
        if(!PerSlot)return PriceOverlay.Amount(t.Value,full);
        return PriceOverlay.Amount((long)Math.Round((decimal)t.Value/t.Spaces,MidpointRounding.AwayFromZero),full)+"/slot";
    }
}
