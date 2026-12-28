using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RobAFK;

internal interface IGame
{
    bool Select();
    bool Focused();
    void Activate();
    void Record(nint window,Recorder? recorder);
    void Read(nint handle,Recorder recorder,int at);
    void Send(Stroke stroke);
    OpenCvSharp.Mat Capture();
}

internal sealed class RobRun:IGame
{
    (nint Window,uint Pid) target;
    internal Rectangle? ScreenBounds=>GameFrame.ScreenBounds(target.Window);
    public bool Select(){target=Input.Game();return target.Window!=0;}
    public bool Focused()=>Input.Focused(target)&&!Input.ShortcutHeld();
    public void Activate()=>Input.SetForegroundWindow(target.Window);
    public void Record(nint window,Recorder? recorder)=>Input.Listen(window);
    public void Read(nint handle,Recorder recorder,int at)=>Input.Read(handle,recorder,at);
    public OpenCvSharp.Mat Capture()=>GameFrame.Grab(target);
    public void Send(Stroke stroke)
    {
        if(stroke.Key is "Cursor" or "VerifyCursor")
        {
            var p=new Point(stroke.X,stroke.Y);
            if(!stroke.ClientSize.IsEmpty&&ScreenBounds?.Size!=stroke.ClientSize)
                throw new InvalidOperationException("Game size changed. Stop and restart before depositing.");
            if(!Focused()||!GameFrame.ClientToScreen(target.Window,ref p))
                throw new InvalidOperationException("Container window lost focus.");
            if(stroke.Key=="Cursor")Cursor.Position=p;
            if(Cursor.Position!=p || Input.WindowFromPoint(p)!=target.Window)
                throw new InvalidOperationException("The inventory slot is covered or the cursor moved. Check the container.");
            return;
        }
        Input.Send(stroke);
    }
}

internal static class Input
{
    // Only gameplay controls. Function keys and system shortcuts are never steps.
    public static readonly Dictionary<string,int> Keys=new(){
        ["W"]=87,["A"]=65,["S"]=83,["D"]=68,["E"]=69,["Space"]=32,["Shift"]=160,
        ["Ctrl"]=162,["Q"]=81,["R"]=82,["F"]=70,["G"]=71,["C"]=67,["X"]=88,
        ["Z"]=90,["B"]=66,["V"]=86,["T"]=84,["I"]=73,["Tab"]=9,
        ["Left"]=37,["Up"]=38,["Right"]=39,["Down"]=40,
        ["1"]=49,["2"]=50,["3"]=51,["4"]=52,["5"]=53,["6"]=54,["7"]=55,["8"]=56,["9"]=57,["0"]=48
    };
    static readonly Dictionary<int,string> Codes=Keys.ToDictionary(p=>p.Value,p=>p.Key);
    static readonly string[] Mouse=["Left click","Right click","Middle click","Mouse 4","Mouse 5"];
    public static readonly string[] All=[..Keys.Keys,..Mouse,"Wheel up","Wheel down","Wait","Move"];

    [StructLayout(LayoutKind.Sequential)]
    struct Device { public ushort Page,Usage; public uint Flags; public nint Window; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public uint Type,Size; public nint Device,Param; }
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct Payload {
        [FieldOffset(0)] public ushort Make;
        [FieldOffset(2)] public ushort KeyFlags;
        [FieldOffset(4)] public ushort Buttons;
        [FieldOffset(6)] public short Delta;
        [FieldOffset(6)] public ushort Vk;
        [FieldOffset(12)] public int X;
        [FieldOffset(16)] public int Y;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Raw {public Header Header;public Payload Data;}
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Packet {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Vk;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint KeyFlags;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(16)] public int Data;
        [FieldOffset(20)] public uint Flags;
    }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterRawInputDevices(Device[] devices,uint count,uint size);
    [DllImport("user32.dll")]
    static extern uint GetRawInputData(nint handle,uint type,out Raw data,ref uint size,uint headerSize);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint SendInput(uint count,ref Packet packet,int size);
    [DllImport("user32.dll")]static extern uint MapVirtualKeyW(uint code,uint type);
    [DllImport("user32.dll")]internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]internal static extern nint WindowFromPoint(Point pt);
    [DllImport("user32.dll")]internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);
    [DllImport("user32.dll",SetLastError=true)]internal static extern bool RegisterHotKey(nint hwnd,int id,uint modifiers,uint vk);
    [DllImport("user32.dll")]internal static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int code);
    [StructLayout(LayoutKind.Sequential)]
    struct LastInput { public uint Size,Time; }
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput info);
    internal static uint IdleMilliseconds()
    {
        var info=new LastInput{Size=8};
        return GetLastInputInfo(ref info)?unchecked((uint)Environment.TickCount-info.Time):0;
    }
    internal static int InventoryKeys()=>(GetAsyncKeyState(9)<0?1:0)|(GetAsyncKeyState(27)<0?2:0)|(GetAsyncKeyState(69)<0?4:0);
    // Only the mouse is registered while the inventory is visible. No hooks,
    // input suppression or recording. A registration failure leaves polling active.
    internal static bool ListenForScroll(nint hwnd)
    {
        Device[] devices=[new(){Page=1,Usage=2,Flags=hwnd!=0?256u:1u,Window=hwnd}];
        return RegisterRawInputDevices(devices,1,(uint)Marshal.SizeOf<Device>());
    }
    internal static bool IsWheel(nint handle)
    {
        uint size=(uint)Marshal.SizeOf<Raw>();
        return GetRawInputData(handle,0x10000003,out var raw,ref size,(uint)Marshal.SizeOf<Header>())!=uint.MaxValue
            &&raw.Header.Type==0&&(raw.Data.Buttons&1024)!=0;
    }
    internal static bool PriceShortcutHeld()=>GetAsyncKeyState(17)<0&&GetAsyncKeyState(16)<0&&GetAsyncKeyState(72)<0;
    internal static bool ShortcutHeld()=>GetAsyncKeyState(18)<0 || GetAsyncKeyState(91)<0 || GetAsyncKeyState(92)<0;
    public static (nint Window,uint Pid) Game()
    {
        foreach(var p in Process.GetProcessesByName("ROB RUN"))
        using(p)
        {
            try{if(p.MainWindowHandle!=0)return (p.MainWindowHandle,(uint)p.Id);}
            catch(InvalidOperationException){}
        }
        return default;
    }
    public static bool Focused((nint Window,uint Pid) target)
        =>target.Window!=0 && GetForegroundWindow()==target.Window &&
          GetWindowThreadProcessId(target.Window,out var pid)!=0 && pid==target.Pid;

    internal static (nint Window,uint Pid) ForegroundGame(nint window)
    {
        if(window==0||GetWindowThreadProcessId(window,out var pid)==0)return default;
        try
        {
            using var process=Process.GetProcessById((int)pid);
            if(process.ProcessName.Equals("ROB RUN",StringComparison.OrdinalIgnoreCase)&&process.MainWindowHandle==window)
                return (window,pid);
        }
        catch(Exception e) when(e is InvalidOperationException or ArgumentException or Win32Exception){}
        return default;
    }

    public static void Listen(nint hwnd)
    {
        var flags=hwnd!=0?256u:1u;
        Device[] devices=[new(){Page=1,Usage=2,Flags=flags,Window=hwnd},new(){Page=1,Usage=6,Flags=flags,Window=hwnd}];
        if(!RegisterRawInputDevices(devices,2,(uint)Marshal.SizeOf<Device>()) && hwnd!=0)
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }
    public static void Read(nint handle,Recorder rec,int at)
    {
        uint size=(uint)Marshal.SizeOf<Raw>();
        if(GetRawInputData(handle,0x10000003,out var raw,ref size,(uint)Marshal.SizeOf<Header>())==uint.MaxValue)return;
        var d=raw.Data;
        if(raw.Header.Type==1)
        {
            int code=d.Vk switch{16=>160,17=>162,_=>d.Vk};
            if(Codes.TryGetValue(code,out var key))rec.Press(key,(d.KeyFlags&1)==0,at);
        }
        else if(raw.Header.Type==0)
        {
            if((d.Make&1)==0)rec.Move(d.X,d.Y,at);
            for(int i=0;i<Mouse.Length;i++) {
                if((d.Buttons&(1<<(2*i)))!=0)rec.Press(Mouse[i],true,at);
                if((d.Buttons&(2<<(2*i)))!=0)rec.Press(Mouse[i],false,at);
            }
            if((d.Buttons&1024)!=0)rec.Press(d.Delta>0?"Wheel up":"Wheel down",true,at);
        }
    }
    internal static void Send(Stroke e)
    {
        Packet packet=new();
        if(Keys.TryGetValue(e.Key,out var vk))
        {
            packet.Type=1;
            packet.Scan=(ushort)MapVirtualKeyW((uint)vk,0);
            packet.KeyFlags=8u | (e.Down?0u:2u) | (vk>=37 && vk<=40?1u:0u);
        }
        else if(e.Key=="Move"){packet.Flags=1;packet.X=e.X;packet.Y=e.Y;}
        else if(e.Key.StartsWith("Wheel")){packet.Flags=2048;packet.Data=e.Key=="Wheel up"?120:-120;}
        else {
            int n=Array.IndexOf(Mouse,e.Key);
            if(n<0)throw new InvalidDataException("Unknown mouse action.");
            packet.Flags=1u << (1+2*Math.Min(n,3)+(e.Down?0:1));
            if(n>2)packet.Data=n-2;
        }
        if(SendInput(1,ref packet,40)!=1)throw new InvalidOperationException("Windows blocked a game input. Check that Rob Run and RobAFK run at the same privilege level.");
    }
}
