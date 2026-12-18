using MotionAI.DotNet;
using System.Text.Json;
using System.Numerics;

namespace MotionAI.StereoKit.Demo;

internal sealed class LiveCapture : IDisposable
{
    readonly CancellationTokenSource life=new();
    HumanoidPose? latest; string status="Starting";
    public string Status=>Volatile.Read(ref status);
    public HumanoidPose? Latest=>Volatile.Read(ref latest);
    public Task<byte[]?> Completion {get;}
    public LiveCapture(string url,string key,bool http,bool tls,string source,string device,int fps,object? initial)
    {Completion=Task.Run(()=>Run(url,key,http,tls,source,device,fps,initial));}
    static HumanoidPose? Parse(JsonElement j)
    {
        if(!j.TryGetProperty("rotations",out var rotations)||rotations.ValueKind!=JsonValueKind.Object)return null;
        var p=new HumanoidPose();foreach(var b in rotations.EnumerateObject())
        {
            if(b.Value.ValueKind!=JsonValueKind.Array||b.Value.GetArrayLength()!=4)continue;var q=new Quaternion(b.Value[0].GetSingle(),b.Value[1].GetSingle(),b.Value[2].GetSingle(),b.Value[3].GetSingle());
            if(float.IsFinite(q.LengthSquared())&&q.LengthSquared()>1e-8f)p.Rotations[b.Name]=Quaternion.Normalize(q);
        }
        if(j.TryGetProperty("root",out var root)&&root.ValueKind==JsonValueKind.Array&&root.GetArrayLength()==3)p.HipsOffset=new Vector3(root[0].GetSingle(),root[1].GetSingle()-.95f,root[2].GetSingle())*(.9f/.95f);
        return p.Rotations.Count==0?null:p;
    }
    async Task<byte[]?> Run(string url,string key,bool http,bool tls,string source,string device,int fps,object? initial)
    {
        using var api=new MotionApiClient(url,key,http,TimeSpan.FromSeconds(15),skipTlsVerification:tls);
        string id="";Task? camera=null;using var cameraLife=CancellationTokenSource.CreateLinkedTokenSource(life.Token);bool terminal=false;
        try
        {
            // Avoid intentionally replacing a capture started by another client.
            var current=await api.CaptureCurrentAsync(life.Token);
            if(current.ValueKind==JsonValueKind.Object&&(EngineSocket.Text(current,"state") is "running" or "waiting"))throw new IOException("An Engine capture is already active; stop it in its owning client first.");
            var start=await api.StartCaptureAsync(source,fps,initial,life.Token);id=EngineSocket.Text(start,"id");if(id.Length!=32)throw new IOException("Missing capture ID");
            if(source=="browser-camera")camera=LinuxMedia.CameraAsync(url,key,http,tls,id,device,fps,cameraLife.Token);
            while(!life.IsCancellationRequested)
            {
                if(camera?.IsCompleted==true)await camera;
                var j=await api.CapturePoseAsync(id,life.Token);string state=EngineSocket.Text(j,"state");Volatile.Write(ref status,state);var p=Parse(j);if(p!=null)Volatile.Write(ref latest,p);
                if(state is not ("running" or "waiting")){terminal=true;break;}await Task.Delay(1000/fps,life.Token);
            }
        }
        catch(OperationCanceledException)when(life.IsCancellationRequested){}
        finally
        {
            cameraLife.Cancel();if(camera!=null){try{await camera;}catch{}}
            if(id.Length==32&&!terminal){try{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));await api.StopCaptureAsync(id,stop.Token);}catch(Exception e){Console.Error.WriteLine("Capture stop: "+e.Message);}}
        }
        if(id.Length!=32)return null;
        using var download=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        for(int i=0;i<12;i++){try{return await api.CaptureFileAsync(id,download.Token);}catch(MotionHttpException)when(i<11){await Task.Delay(500,download.Token);}}
        return null;
    }
    public void Stop()=>life.Cancel();
    public void Dispose(){life.Cancel();_=Completion.ContinueWith(t=>{_=t.Exception;life.Dispose();},TaskScheduler.Default);}
}
