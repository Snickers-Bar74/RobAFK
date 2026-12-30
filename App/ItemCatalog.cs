using System.Collections.Concurrent;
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

    // Two pictures only differ in some of their bits, so the closer they are
    // the fewer bits can speak for either one. Ask for 2.4 standard deviations
    // of a coin toss over those. Nearly identical ones stay unread.
    static int Margin(Entry a,Entry b)
    {
        int apart=Apart.GetOrAdd((a.Key,b.Key),_=>{
            var x=MemoryMarshal.Cast<byte,ulong>(a.Signature);
            var y=MemoryMarshal.Cast<byte,ulong>(b.Signature);
            int nearest=512;
            for(int i=0;i<x.Length;i+=8)
            for(int j=0;j<y.Length;j+=8)
            {
                int distance=0;
                for(int k=0;k<8;k++)distance+=BitOperations.PopCount(x[i+k]^y[j+k]);
                nearest=Math.Min(nearest,distance);
            }
            return nearest;
        });
        return apart<24?22:Math.Min(22,(int)Math.Ceiling(2.4*Math.Sqrt(apart)));
    }
    static readonly ConcurrentDictionary<(string,string),int> Apart=new();

    // Either answer gives the same label. Some items even share one picture.
    // Keys open different doors, so those are always told apart.
    static bool Interchangeable(Entry a,Entry b)=>a.Price==b.Price&&a.Group!="Keys"&&b.Group!="Keys"&&
        (a.Signature.AsSpan().SequenceEqual(b.Signature)||a.Group==b.Group&&a.Max==b.Max&&
            LootCollections.Matches(a.Key,"All")==LootCollections.Matches(b.Key,"All"));

    // Items that are still being filled have a bar along the bottom: white up
    // to the current amount, then a paler strip than the slot around it.
    internal static bool PartlyFilled(Mat cell)
    {
        int y=cell.Height-10,filled=0,track=0,total=0;
        bool ended=false;
        for(int x=9;x<cell.Width-9;x++)
        {
            int bar=cell.At<byte>(y,x);
            total++;
            if(bar>=200&&!ended)filled++;
            else
            {
                ended=true;
                if(bar<200&&bar-cell.At<byte>(y+6,x)>=12&&Math.Abs(bar-cell.At<byte>(y,cell.Width-10))<=14)track++;
            }
        }
        return total-filled>=3&&track>=.9*(total-filled);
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
        // A bar that is not full rules out the finished version of an item.
        if(PartlyFilled(cell))
            for(int i=0;i<candidates.Length;i++)
                if(candidates[i].Key.EndsWith("_full"))distances[i]=512;
        int best=0;
        for(int i=1;i<candidates.Length;i++)
        {
            int nearer=distances[i]-distances[best];
            if(nearer<0||nearer==0&&candidates[i].Max>candidates[best].Max)best=i;
        }
        if(distances[best]>96)return null;
        // A cursor over an icon can make it resemble another item. Such a match
        // is weak and close to others. A weak match of the real item is not.
        int clear=Math.Clamp(22+3*(distances[best]-60),0,46);
        // Similar keys, variants or shared art must not borrow each other's price.
        for(int i=0;i<candidates.Length;i++)
            if(i!=best&&!Interchangeable(candidates[i],candidates[best])&&
                distances[i]-distances[best]<Math.Max(clear,Margin(candidates[i],candidates[best])))return null;
        return candidates[best].Key;
    }
}
