using System.Net.WebSockets;
using System.Text.Json;
using System.Diagnostics;
using System.Collections.Concurrent;

namespace MotionAI.Core;

/// <summary>One sender and one receiver per WebSocket; stale pose snapshots are never queued.</summary>
public sealed class EngineSocket : IDisposable
{
    readonly ClientWebSocket socket=new();
    readonly CancellationTokenSource life=new();
    readonly ConcurrentQueue<(JsonElement Json,double At)> incoming=new();
    readonly ConcurrentQueue<byte[]> controls=new();
    readonly object gate=new();
    byte[]? frame,state; double frameAt,stateAt;
    readonly Stopwatch clock=Stopwatch.StartNew();
    public double Now=>clock.Elapsed.TotalSeconds;
    public Task Completion {get;}
    public bool Ready {get;private set;}
    public string? SessionId {get;private set;}
    public bool SupportsBehavior {get;private set;}
    public bool SupportsPrefetch {get;private set;}
    public string Status {get;private set;}="Connecting";
    double ackAt=-100,ackSample=-100;long ackSeq=-1,sentSeq;
    public double AckAge=>Now-ackAt;
    public bool Fresh=>Ready&&!Completion.IsCompleted&&AckAge<1.25&&Now-ackSample<.85;
    public static Uri Address(string url,string path,bool allowHttp)
    {
        var u=new Uri(MotionApiClient.NormalizeBaseUrl(url)+path);
        if(u.Scheme=="http"&&!u.IsLoopback&&!allowHttp)throw new ArgumentException("Remote HTTP disabled");
        return new UriBuilder(u){Scheme=u.Scheme=="https"?"wss":"ws",Port=u.Port}.Uri;
    }
    public static ClientWebSocket Create(string key,bool skipTls)
    {
        var ws=new ClientWebSocket();if(!string.IsNullOrWhiteSpace(key))ws.Options.SetRequestHeader("Authorization","Bearer "+key.Trim());
        if(skipTls)ws.Options.RemoteCertificateValidationCallback=(_,_,_,_)=>true;
        return ws;
    }
    public EngineSocket(string url,string key,bool allowHttp,bool skipTls,bool recognize,string model,string output)
    {
        var address=Address(url,"/v1/motions/poses/realtime",allowHttp);
        if(!string.IsNullOrWhiteSpace(key))socket.Options.SetRequestHeader("Authorization","Bearer "+key.Trim());
        if(skipTls)socket.Options.RemoteCertificateValidationCallback=(_,_,_,_)=>true;
        Completion=Task.Run(()=>Run(address,new {type="start",version=1,recognize,window=4,hop=2,model,output_language=output}));
    }
    static byte[] Encode(object value){var bytes=JsonSerializer.SerializeToUtf8Bytes(value);if(bytes.Length>32768)throw new IOException("Pose message too large");return bytes;}
    public void Publish(object pose,long sequence,object? behavior)
    {
        var bytes=Encode(pose);var next=behavior==null?null:Encode(behavior);
        lock(gate){frame=bytes;frameAt=Now;sentSeq=sequence;state=next;stateAt=Now;}
    }
    public void Ack(string id,long revision,string status)
    {if(controls.Count>=64)throw new IOException("Control queue full");controls.Enqueue(Encode(new {type="behavior_ack",id,revision,status}));}
    async Task Send(byte[] bytes,CancellationToken ct)=>await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,ct);
    async Task Run(Uri uri,object hello)
    {
        try
        {
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(life.Token)){timeout.CancelAfter(TimeSpan.FromSeconds(15));await socket.ConnectAsync(uri,timeout.Token);await Send(Encode(hello),timeout.Token);}
            var rx=Receive(life.Token);var tx=Transmit(life.Token);
            try{await await Task.WhenAny(rx,tx);}finally{life.Cancel();socket.Abort();try{await Task.WhenAll(rx,tx);}catch{}}
        }
        catch(OperationCanceledException)when(life.IsCancellationRequested){}
        finally{socket.Dispose();}
    }
    async Task Transmit(CancellationToken ct)
    {
        double lastState=-100;byte[]? previous=null;
        while(!ct.IsCancellationRequested)
        {
            while(controls.TryDequeue(out var c))await Send(c,ct);
            byte[]? f,s;double fa,sa;lock(gate){f=frame;fa=frameAt;frame=null;s=state;sa=stateAt;}
            if(f!=null&&Now-fa<.5)await Send(f,ct);
            if(s!=null&&Now-sa<.75&&(Now-lastState>=.4||previous==null||!previous.AsSpan().SequenceEqual(s))){await Send(s,ct);lastState=Now;previous=s;}
            await Task.Delay(10,ct);
        }
    }
    async Task Receive(CancellationToken ct)
    {
        var buffer=new byte[16384];while(true)
        {
            using var data=new MemoryStream();WebSocketReceiveResult r;
            do{r=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),ct);if(r.MessageType!=WebSocketMessageType.Text)throw new IOException("Engine pose socket closed or invalid frame");if(data.Length+r.Count>12*1024*1024)throw new IOException("Pose event too large");data.Write(buffer,0,r.Count);}while(!r.EndOfMessage);
            using var doc=JsonDocument.Parse(data.ToArray());if(incoming.Count>=64)throw new IOException("Pose receive queue full");incoming.Enqueue((doc.RootElement.Clone(),Now));
        }
    }
    public static string Text(JsonElement j,string name)=>j.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    public IEnumerable<JsonElement> Drain()
    {
        if(!Ready&&!Completion.IsCompleted&&Now>20)throw new TimeoutException("Pose ready handshake timed out");
        if(Completion.IsCompleted){Ready=false;Status=Completion.Exception?.GetBaseException().Message??"Disconnected";}
        while(incoming.TryDequeue(out var item))
        {
            var j=item.Json;
            switch(Text(j,"type"))
            {
                case "ready":
                    if(j.GetProperty("version").GetInt32()!=1)throw new IOException("Unsupported pose protocol");
                    SessionId=Text(j,"session_id");Ready=!Completion.IsCompleted&&SessionId.Length>0;Status="Connected";
                    if(j.TryGetProperty("features",out var a)){var features=a.EnumerateArray().Select(x=>x.GetString()).ToArray();SupportsBehavior=features.Contains("behavior-v1");SupportsPrefetch=features.Contains("behavior-prefetch-v1");}break;
                case "pose_ready":
                    if(Ready&&Text(j,"session_id")==SessionId){long seq=j.GetProperty("seq").GetInt64();double t=j.GetProperty("time").GetDouble();long max;lock(gate)max=sentSeq;if(seq>ackSeq&&seq<=max&&t>=0&&t<=item.At){ackAt=item.At;ackSample=t;ackSeq=seq;}}break;
                case "error":throw new IOException("Engine pose protocol error: "+Text(j,"detail"));
            }
            yield return j;
        }
    }
    public void Dispose(){life.Cancel();_=Completion.ContinueWith(t=>{_=t.Exception;life.Dispose();},TaskScheduler.Default);}
}
