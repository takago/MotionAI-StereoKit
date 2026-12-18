using System.Diagnostics;
using System.Buffers.Binary;
using System.Net.WebSockets;
using MotionAI.Core;
using System.Text.Json;

internal static class LinuxMedia
{
    static Process Start(params string[] args)
    {
        var info=new ProcessStartInfo("ffmpeg"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(var a in args)info.ArgumentList.Add(a);var p=Process.Start(info)??throw new IOException("Cannot start ffmpeg");
        p.ErrorDataReceived+=(_,e)=>{if(e.Data!=null)Console.Error.WriteLine(e.Data);};p.BeginErrorReadLine();return p;
    }
    static void Kill(Process p){try{if(!p.HasExited)p.Kill(true);}catch{}}
    // Explicit user-triggered recording. Simple RMS VAD, 1 s pre-roll, 600 ms trailing silence.
    public static async Task<byte[]> RecordAsync(string device,int seconds,bool vad,CancellationToken ct)
    {
        if(seconds<1||seconds>30)throw new ArgumentOutOfRangeException(nameof(seconds));
        using var p=Start("-nostdin","-hide_banner","-loglevel","error","-f","pulse","-i",device,"-t",seconds.ToString(),"-ac","1","-ar","16000","-f","s16le","pipe:1");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(seconds+8));
        using var cancel=deadline.Token.Register(()=>Kill(p));
        using var pcm=new MemoryStream();var history=new Queue<byte[]>();bool speech=!vad;int silence=0;var stream=p.StandardOutput.BaseStream;
        try
        {
            for(int i=0;i<seconds*50;i++)
            {
                byte[] frame=new byte[640];int count=0;
                while(count<frame.Length){int n=await stream.ReadAsync(frame.AsMemory(count),deadline.Token);if(n==0)break;count+=n;}
                if(count==0)break;
                if(count!=frame.Length)Array.Resize(ref frame,count&~1);
                double energy=0;for(int j=0;j<frame.Length;j+=2){double v=BinaryPrimitives.ReadInt16LittleEndian(frame.AsSpan(j,2))/32768.0;energy+=v*v;}
                bool active=frame.Length>0&&Math.Sqrt(energy/Math.Max(1,frame.Length/2))>=.012;
                if(!speech){history.Enqueue(frame);while(history.Count>50)history.Dequeue();if(active){speech=true;foreach(var f in history)pcm.Write(f);history.Clear();}}
                else{pcm.Write(frame);if(vad){silence=active?0:silence+1;if(silence>=30)break;}}
            }
            ct.ThrowIfCancellationRequested();if(!speech||pcm.Length<3200)throw new IOException("No speech detected or microphone unavailable");
            using var wav=new MemoryStream();using var w=new BinaryWriter(wav);w.Write("RIFF"u8);w.Write((int)pcm.Length+36);w.Write("WAVEfmt "u8);w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);w.Write("data"u8);w.Write((int)pcm.Length);w.Write(pcm.ToArray());w.Flush();return wav.ToArray();
        }
        finally{Kill(p);}
    }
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
