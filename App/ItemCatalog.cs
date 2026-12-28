using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenCvSharp;

namespace RobAFK;

internal static class ItemCatalog
{
    internal record Entry(string Key,string Name,string Tier,int Price,int Max,string Group,int Cols,int Rows,byte[] Signature);
    public static readonly Entry[] Entries=Load();
    static readonly Dictionary<(int,int,string),Entry[]> Groups=Entries
        .GroupBy(r=>(r.Cols,r.Rows,r.Tier)).ToDictionary(g=>g.Key,g=>g.ToArray());

    static Entry[] Load()
    {
        using var stream=typeof(ItemCatalog).Assembly.GetManifestResourceStream("RobAFK.Presets.ItemCatalog.json")!;
        return JsonSerializer.Deserialize<Entry[]>(stream,Storage.Json)!;
    }

    // A signature holds the signs of two randomized Walsh-Hadamard transforms.
    // Only 512 bits per scale are stored, independent of average brightness.
    static void Describe(Mat sample,Span<ulong> bits)
    {
        using var small=sample.Resize(new OpenCvSharp.Size(20,12),0,0,InterpolationFlags.Area);
        Span<int> values=stackalloc int[256];
        Span<byte> pixels=stackalloc byte[240];
        int sum=0;
        small.AsSpan<byte>().CopyTo(pixels);
        foreach(byte pixel in pixels)sum+=pixel;
        uint seed=199371;
        bits.Clear();
        for(int round=0;round<2;round++)
        {
            values.Clear();
            for(int i=0;i<240;i++)
            {
                seed=unchecked(seed*1664525+1013904223);
                int centered=pixels[i]*240-sum;
                values[i]=seed<0x80000000?centered:-centered;
            }
            for(int stride=1;stride<256;stride*=2)
            for(int start=0;start<256;start+=2*stride)
            for(int i=start;i<start+stride;i++)
            {
                int a=values[i],b=values[i+stride];
                values[i]=a+b;
                values[i+stride]=a-b;
            }
            for(int i=0;i<256;i++)
                if(values[i]>0)bits[round*4+i/64]|=1UL<<(i%64);
        }
    }

    internal static string? Identify(Mat cell,string tier)
    {
        int w=cell.Width,h=cell.Height;
        if(!Groups.TryGetValue(((w+2)/76,(h+2)/76,tier),out var candidates))return null;
        Span<ulong> bits=stackalloc ulong[8];
        Span<int> distances=stackalloc int[candidates.Length];
        distances.Fill(512);
        // The game can round the center of an icon to either side of a pixel.
        for(int y=-1;y<=1;y++)
        for(int x=-1;x<=1;x++)
        {
            using var sample=new Mat(cell,new Rect(7+x,17+y,w-14,h-38));
            Describe(sample,bits);
            for(int i=0;i<candidates.Length;i++)
            {
                var reference=MemoryMarshal.Cast<byte,ulong>(candidates[i].Signature);
                for(int offset=0;offset<reference.Length;offset+=8)
                {
                    int distance=0;
                    for(int j=0;j<8;j++)distance+=BitOperations.PopCount(bits[j]^reference[offset+j]);
                    distances[i]=Math.Min(distances[i],distance);
                }
            }
        }
        int best=512,next=512;
        string? key=null;
        for(int i=0;i<candidates.Length;i++)
        {
            if(distances[i]<best){next=best;best=distances[i];key=candidates[i].Key;}
            else next=Math.Min(next,distances[i]);
        }
        // Similar keys, variants or shared art must not borrow each other's price.
        return best<=96&&next-best>=22?key:null;
    }
}
