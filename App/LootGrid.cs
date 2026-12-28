using OpenCvSharp;

namespace RobAFK;

// A visible section of a six-column loot grid, in the normalized inventory crop.
// The container can scroll independently of the player's Bag.
internal readonly record struct LootGrid(int X,int Y,int Rows=9)
{
    internal const int Pitch=76, Width=454;
    public Rect Area=>new(X,Y,Width,Rows*Pitch-2);

    // The gutter is a narrow, nearly uniform strip of the panel background.
    // Ignore bright highlight strokes and the text/edge of a price badge.
    static bool Divider(int a,int b)=>a+b is >=86 and <=185 && Math.Abs(a-b)<=36;

    public static LootGrid? Container(Mat frame,int bagX,int bagY)
    {
        int expected=bagX-507;
        if(expected<0)return null;
        // Look for the two-pixel vertical separators at five repeated positions.
        // Sample a few pixels on either side so this works over full, empty and
        // locked cells without relying on the name or language of the container.
        int best=0;
        int left=expected;
        Span<int> columns=stackalloc int[5];
        for(int dx=-10;dx<=10;dx++)
        {
            int x=expected+dx;
            if(x<0||x+Width>bagX)continue;
            int score=0;
            int support=0;
            columns.Clear();
            for(int y=bagY+6;y<bagY+680;y+=7)
            {
                var row=frame.RowSpan<byte>(y);
                for(int i=0;i<5;i++)
                {
                    int j=x+(i+1)*Pitch;
                    if(!Divider(row[j-2],row[j-1]))continue;
                    int middle=row[j-2]+row[j-1];
                    int a=Math.Abs(middle-row[j-5]-row[j-4]);
                    int b=Math.Abs(middle-row[j+1]-row[j+2]);
                    columns[i]+=Math.Min(Math.Min(a,b),36);
                }
            }
            foreach(int value in columns)
            {
                if(value>=950)support++;
                score+=value;
            }
            if(support>=3&&score>best){best=score;left=x;}
        }
        if(best<4600)return null;

        // A cell starts with a dark gradient or a bright highlight stroke.
        // Both give contrast against the gutter in the same position.
        int shift=0;
        best=0;
        for(int dy=-38;dy<38;dy++)
        {
            int support=0;
            int score=0;
            for(int n=1;n<=8;n++)
            {
                int y=bagY+dy+n*Pitch;
                var above=frame.RowSpan<byte>(y-3);
                var a=frame.RowSpan<byte>(y-2);
                var b=frame.RowSpan<byte>(y-1);
                var c=frame.RowSpan<byte>(y);
                var d=frame.RowSpan<byte>(y+1);
                int sum=0;
                for(int x=left+5;x<left+Width-4;x+=7)
                {
                    int mid=a[x]+b[x];
                    if(!Divider(a[x],b[x]))continue;
                    int edge=c[x]+d[x];
                    // Two neighboring highlights straddle a dark divider. A
                    // single stroke also has a bright edge inside the slot.
                    sum+=Math.Clamp(above[x]>100&&d[x]>100?edge-mid:mid-edge,0,52);
                }
                if(sum>740)support++;
                score+=sum;
            }
            if(support>=3&&score>best){best=score;shift=dy;}
        }
        if(best<5200)return null;
        // Vehicle tabs consume one row. A scrolled panel may expose a
        // fraction of a row at either end. Only scan fully visible cells.
        int offset=Math.Abs(shift)<=1?0:(shift+Pitch)%Pitch;
        int rows=offset==0?9:8;
        return new(left,bagY+offset,rows);
    }
}
