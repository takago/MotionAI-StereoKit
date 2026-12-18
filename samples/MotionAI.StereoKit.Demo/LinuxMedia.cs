using System.Diagnostics;
using System.Net.WebSockets;
using MotionAI.DotNet;
using System.Text.Json;

namespace MotionAI.StereoKit.Demo;

internal static class LinuxMedia
{
    static Process Start(params string[] args)
    {
        var info=new ProcessStartInfo("ffmpeg"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in args)info.ArgumentList.Add(a);var p=Process.Start(info)??throw new IOException("Cannot start ffmpeg");
        p.ErrorDataReceived+=(_,e)=>{if(e.Data!=null)Console.Error.WriteLine(e.Data);};p.BeginErrorReadLine();return p;
    }
    static void Kill(Process p){try{if(!p.HasExited)p.Kill(true);}catch{}}
    static async Task Expect(ClientWebSocket ws,string kind,CancellationToken ct)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var b=new byte[8192];using var stream=new MemoryStream();WebSocketReceiveResult r;
        do{r=await ws.ReceiveAsync(new ArraySegment<byte>(b),timeout.Token);if(r.MessageType!=WebSocketMessageType.Text||stream.Length+r.Count>32768)throw new IOException("Invalid camera ACK");stream.Write(b,0,r.Count);}while(!r.EndOfMessage);
        using var j=JsonDocument.Parse(stream.ToArray());if(EngineSocket.Text(j.RootElement,"type")!=kind)throw new IOException("Expected camera "+kind);
    }
    public static async Task CameraAsync(string url,string key,bool http,bool skipTls,string id,string device,int fps,CancellationToken ct)
    {
        using var ws=EngineSocket.Create(key,skipTls);using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){timeout.CancelAfter(TimeSpan.FromSeconds(15));await ws.ConnectAsync(EngineSocket.Address(url,"/v1/motions/captures/"+id+"/camera",http),timeout.Token);}await Expect(ws,"ready",ct);
        using var p=Start("-nostdin","-hide_banner","-loglevel","error","-f","v4l2","-framerate",fps.ToString(),"-i",device,"-vf","scale=640:-2","-c:v","mjpeg","-q:v","5","-f","image2pipe","pipe:1");
        using var cancel=ct.Register(()=>Kill(p));var input=p.StandardOutput.BaseStream;var buf=new byte[32768];using var jpeg=new MemoryStream();bool inside=false;int prev=-1,n;
        try{while((n=await input.ReadAsync(buf.AsMemory(),ct))>0)
        {
            for(int i=0;i<n;i++)
            {
                int b=buf[i];if(!inside&&prev==255&&b==216){jpeg.SetLength(0);jpeg.Position=0;jpeg.WriteByte(255);inside=true;}
                if(inside){jpeg.WriteByte((byte)b);if(jpeg.Length>2*1024*1024)throw new IOException("JPEG exceeds 2 MiB");if(prev==255&&b==217){await ws.SendAsync(new ArraySegment<byte>(jpeg.ToArray()),WebSocketMessageType.Binary,true,ct);await Expect(ws,"ack",ct);inside=false;}}
                prev=b;
            }
        }throw new IOException("Camera input ended");}finally{Kill(p);}
    }
}
