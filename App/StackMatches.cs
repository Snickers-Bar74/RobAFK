using OpenCvSharp;

namespace RobAFK;

// One reader, one inventory session. A key only selects a candidate. The
// entire recognition sample must match before reusing the item identity.
// Re-evaluate quantities and rarity whenever a grid changes.
internal sealed class StackMatches
{
    readonly Dictionary<(string,int,int,ulong),(byte[] Pixels,ItemRate Item)> entries=new();
    sealed record Panel(LootGrid Grid,byte[] Pixels,StackTag[] Tags);
    readonly Panel?[] panels=new Panel?[2];
    PriceBook? prices;
    BagLocation? location;

    public void Begin(PriceBook book,BagLocation bag)
    {
        if(ReferenceEquals(prices,book)&&location==bag)return;
        entries.Clear();
        Array.Clear(panels);
        prices=book;
        location=bag;
    }

    static (string,int,int,ulong) Key(Mat cell,string tier)=>
        (tier,cell.Width,cell.Height,BitConverter.ToUInt64(cell.RowSpan<byte>(cell.Height/2).Slice(cell.Width/2-4)));

    // Union of the legacy template search and all +/-1 catalog offsets.
    static Rect Sample(Mat cell)=>new(6,15,cell.Width-12,cell.Height-34);

    public ItemRate? Find(Mat cell,string tier)
    {
        if(!entries.TryGetValue(Key(cell,tier),out var entry))return null;
        using var sample=new Mat(cell,Sample(cell));
        using var saved=Mat.FromPixelData(sample.Height,sample.Width,MatType.CV_8UC1,entry.Pixels);
        return Cv2.Norm(saved,sample,NormTypes.INF)==0?entry.Item:null;
    }

    public void Remember(Mat cell,ItemRate item)
    {
        if(entries.Count>=128)entries.Clear();
        using var sample=new Mat(cell,Sample(cell));
        var bytes=new byte[sample.Width*sample.Height];
        using var saved=Mat.FromPixelData(sample.Height,sample.Width,MatType.CV_8UC1,bytes);
        sample.CopyTo(saved);
        entries[Key(cell,item.Tier)]=(bytes,item);
    }

    // Scrolling one side does not require matching the other side again.
    // Check the entire panel, including colors, digits and empty cells.
    public StackTag[]? Unchanged(int index,LootGrid grid,Mat image)
    {
        var last=panels[index];
        if(last==null||last.Grid!=grid)return null;
        using var current=new Mat(image,grid.Area);
        if(last.Pixels.Length!=current.Width*current.Height*image.Channels())return null;
        using var previous=Mat.FromPixelData(current.Height,current.Width,image.Type(),last.Pixels);
        return Cv2.Norm(current,previous,NormTypes.INF)==0?last.Tags:null;
    }

    public void Save(int index,LootGrid grid,Mat image,StackTag[] tags)
    {
        using var current=new Mat(image,grid.Area);
        int size=current.Width*current.Height*image.Channels();
        var pixels=panels[index]?.Pixels;
        if(pixels==null||pixels.Length!=size)pixels=new byte[size];
        using var target=Mat.FromPixelData(current.Height,current.Width,image.Type(),pixels);
        current.CopyTo(target);
        panels[index]=new(grid,pixels,tags);
    }
}
