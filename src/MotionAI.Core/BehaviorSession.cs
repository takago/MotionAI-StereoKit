using System.Text.Json;

namespace MotionAI.Core;

public sealed record BehaviorClip(string Id,long Revision,string Prompt,MotionClip Clip,byte[] Bytes);
/// <summary>Frame-thread coordinator. Only transport and VRMA decode run on workers.</summary>
public sealed class BehaviorSession : IDisposable
{
    public EngineSocket Socket {get;}
    public string Mode {get;private set;}="off";
    public string Policy {get;private set;}="";
    public long Revision {get;private set;}
    public string Caption {get;private set;}="";
    public string Status {get;private set;}="";
    public string NextPrompt {get;private set;}="";
    public BehaviorClip? Active {get;private set;}
    Task<BehaviorClip>? pending;
    string pendingId="";long pendingRevision;double pendingAt;
    public BehaviorSession(EngineSocket socket)=>Socket=socket;
    public void SetMode(string mode,string policy)
    {
        if(mode is not ("off" or "recovery" or "autonomous"))throw new ArgumentException("Invalid behavior mode");
        if(mode!="off"&&!Socket.SupportsBehavior)throw new InvalidOperationException("Engine does not advertise behavior-v1");
        Interrupt();Mode=mode;Policy=policy;Status=mode;NextPrompt="";
    }
    public void Interrupt()
    {
        if(Active!=null){Socket.Ack(Active.Id,Active.Revision,"stopped");Active=null;}
        if(pending!=null){Socket.Ack(pendingId,pendingRevision,"rejected");Observe(pending);pending=null;}
        Revision++;Mode="off";
    }
    static void Observe(Task task)=>_=task.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);
    public object? State(bool busy)=>Socket.SupportsBehavior?new {type="behavior_state",mode=Mode,policy=Policy,revision=Revision,busy=busy||Active!=null||pending!=null,playing_id=Socket.SupportsPrefetch?Active?.Id:null}:null;
    public BehaviorClip? Poll(bool busy,bool completed)
    {
        if(Active!=null&&completed){Socket.Ack(Active.Id,Active.Revision,"finished");Active=null;}
        foreach(var j in Socket.Drain())
        {
            string type=EngineSocket.Text(j,"type");
            if(type=="caption")Caption=EngineSocket.Text(j,"text");
            if(type=="recognition_error")Status=EngineSocket.Text(j,"detail");
            if(type is "behavior_status" or "behavior_error")
            {
                if(j.TryGetProperty("revision",out var r)&&r.GetInt64()!=Revision)continue;
                Status=EngineSocket.Text(j,"stage")+" "+EngineSocket.Text(j,"detail");NextPrompt=EngineSocket.Text(j,"next_prompt");
            }
            if(type!="behavior_motion")continue;
            string id=EngineSocket.Text(j,"id");long rev=j.GetProperty("revision").GetInt64();if(id.Length==0)throw new IOException("Missing behavior motion id");
            if(Active?.Id==id||pending!=null&&pendingId==id)continue;
            if(!Socket.Ready||Mode=="off"||rev!=Revision||busy||Active!=null||pending!=null){Socket.Ack(id,rev,"rejected");continue;}
            string encoded=EngineSocket.Text(j,"vrma"),prompt=EngineSocket.Text(j,"prompt");pendingId=id;pendingRevision=rev;pendingAt=Socket.Now;
            pending=Task.Run(()=>{if(encoded.Length>11184812)throw new IOException("Behavior motion too large");var bytes=Convert.FromBase64String(encoded);if(bytes.Length>8*1024*1024)throw new IOException("Behavior motion too large");return new BehaviorClip(id,rev,prompt,MotionClip.Read(bytes,"behavior.vrma"),bytes);});
        }
        if(Socket.Completion.IsCompleted){Interrupt();Status=Socket.Status;return null;}
        if(pending==null)return null;
        if(Mode=="off"||pendingRevision!=Revision||busy||Socket.Now-pendingAt>2.5||(!Socket.Fresh&&Socket.Now-pendingAt>.75))
        {Socket.Ack(pendingId,pendingRevision,"rejected");Observe(pending);pending=null;return null;}
        if(!pending.IsCompleted||!Socket.Fresh)return null;
        try{Active=pending.GetAwaiter().GetResult();return Active;}
        catch(Exception e){Status=e.Message;Socket.Ack(pendingId,pendingRevision,"rejected");return null;}
        finally{pending=null;}
    }
    public void Dispose(){if(pending!=null)Observe(pending);Socket.Dispose();}
}
