using System.IO.Compression;
using System.Text.Json;

namespace RobAFK;

// The bundled room is a read-only baseline. Settings, progress and any
// locally relearned harvest use the same per-room files as a personal room.
internal record BuiltInRoom(RoomMap Map, Dictionary<int,Landmark> Views, ReturnObstacle Obstacle, CornerApproach Corner)
{
    public static readonly Guid Id=new("38231a69-10a2-44fb-a0e1-65ac575dcfd2");
    static readonly Lazy<BuiltInRoom> bundled=new(Load);
    public static BuiltInRoom Default=>bundled.Value;
    public static RoomSummary Summary=>new(Id,Default.Map.Route.Name,6,true,new(Afk:true),0,false);

    static BuiltInRoom Load()
    {
        using var input=typeof(BuiltInRoom).Assembly.GetManifestResourceStream("RobAFK.SixTables")
            ??throw new InvalidDataException("Missing built-in six-table route.");
        using var data=new GZipStream(input,CompressionMode.Decompress);
        var room=JsonSerializer.Deserialize<BuiltInRoom>(data,Storage.Json)
            ??throw new InvalidDataException("Cannot read the built-in route.");
        var map=room.Map;
        map.Route.Validate();
        if(map.Id!=Id||map.Route.Tables!=6||!map.Route.Deposit||map.Legs.Length!=8)
            throw new InvalidDataException("Invalid built-in room.");
        return room;
    }
}
