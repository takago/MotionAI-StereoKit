using System.Numerics;

namespace MotionAI.Core;

/// <summary>Rest-relative rotations in the right-handed VRM 1.0 basis, hip displacement normalized to 0.9m.</summary>
public sealed class HumanoidPose
{
    public Dictionary<string, Quaternion> Rotations { get; } = new(StringComparer.Ordinal);
    public Vector3 HipsOffset { get; set; }
    public Quaternion Rotation(string bone) => Rotations.GetValueOrDefault(bone, Quaternion.Identity);
    public static HumanoidPose Mix(HumanoidPose a, HumanoidPose b, float weight)
    {
        weight = Math.Clamp(weight,0,1);
        var pose = new HumanoidPose { HipsOffset = Vector3.Lerp(a.HipsOffset,b.HipsOffset,weight) };
        foreach(var n in a.Rotations.Keys.Union(b.Rotations.Keys)) pose.Rotations[n] = Quaternion.Slerp(a.Rotation(n),b.Rotation(n),weight);
        return pose;
    }
}

public sealed class Track<T>(float[] times, T[] values, bool step)
{
    public float Duration => times[^1];
    public T Sample(float time, Func<T,T,float,T> interpolate)
    {
        if(time <= times[0]) return values[0];
        if(time >= times[^1]) return values[^1];
        int index=Array.BinarySearch(times,time);
        if(index>=0) return values[index];
        index=~index;
        return step ? values[index-1] : interpolate(values[index-1],values[index],(time-times[index-1])/(times[index]-times[index-1]));
    }
}

public sealed class MotionClip
{
    public Dictionary<string, Track<Quaternion>> Rotations { get; } = new(StringComparer.Ordinal);
    public Track<Vector3>? Hips { get; private set; }
    public float Duration { get; private set; }
    public string Name { get; private set; } = "";
    public HumanoidPose Sample(float time)
    {
        var p=new HumanoidPose { HipsOffset=Hips?.Sample(time,Vector3.Lerp) ?? Vector3.Zero };
        foreach(var (name,track) in Rotations) p.Rotations[name]=track.Sample(time,Quaternion.Slerp);
        return p;
    }
    public static MotionClip Read(string path)
    {
        using var glb=Glb.Read(path,32*1024*1024);
        return ReadGlb(glb,Path.GetFileName(path));
    }
    public static MotionClip Read(byte[] bytes, string name="generated.vrma")
    {
        using var glb=Glb.Read(bytes,32*1024*1024);
        return ReadGlb(glb,name);
    }
    static MotionClip ReadGlb(Glb glb,string nameOfClip)
    {
        var rig=Skeleton.Read(glb.Json,true);
        var mapping=rig.Bones.ToDictionary(x=>x.Value,x=>x.Key);
        var animation=glb.Json.GetProperty("animations")[0];
        var clip=new MotionClip { Name=nameOfClip };
        foreach(var channel in animation.GetProperty("channels").EnumerateArray())
        {
            var target=channel.GetProperty("target");
            if(!target.TryGetProperty("node",out var node) || !mapping.TryGetValue(node.GetInt32(),out var name)) continue;
            var kind=target.GetProperty("path").GetString();
            if(kind!="rotation" && !(kind=="translation" && name=="hips")) continue;
            var sampler=animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()];
            var interpolation=sampler.TryGetProperty("interpolation",out var ip)?ip.GetString():"LINEAR";
            if(interpolation!="LINEAR" && interpolation!="STEP") throw new NotSupportedException("Unsupported interpolation: "+interpolation);
            var t=glb.Accessor(sampler.GetProperty("input").GetInt32(),1);
            for(int k=0;k<t.Length;k++) if(t[k]<0 || (k>0 && t[k]<=t[k-1])) throw new FormatException("Invalid key times");
            var values=glb.Accessor(sampler.GetProperty("output").GetInt32(),kind=="rotation"?4:3);
            var rest=rig.Nodes[node.GetInt32()]; bool step=interpolation=="STEP";
            if(kind=="rotation")
            {
                if(values.Length!=4*t.Length) throw new FormatException("Rotation count mismatch");
                var keys=new Quaternion[t.Length];
                var w=rest.WorldRotation; var l=rest.LocalRotation;
                for(int k=0;k<t.Length;k++)
                {
                    var q=JsonMath.Unit(new(values[k*4],values[k*4+1],values[k*4+2],values[k*4+3]));
                    keys[k]=JsonMath.Unit(w*Quaternion.Inverse(l)*q*Quaternion.Inverse(w));
                }
                if(!clip.Rotations.TryAdd(name,new(t,keys,step))) throw new FormatException("Duplicate rotation track");
            }
            else
            {
                if(clip.Hips!=null || values.Length!=3*t.Length) throw new FormatException("Invalid hip track");
                var keys=new Vector3[t.Length]; var parent=rest.Parent<0?Matrix4x4.Identity:rig.Nodes[rest.Parent].World;
                for(int k=0;k<t.Length;k++) keys[k]=Vector3.TransformNormal(new Vector3(values[k*3],values[k*3+1],values[k*3+2])-rest.LocalPosition,parent)*(.9f/rig.HipHeight);
                clip.Hips=new(t,keys,step);
            }
            clip.Duration=Math.Max(clip.Duration,t[^1]);
        }
        if(clip.Rotations.Count==0 && clip.Hips==null) throw new FormatException("No supported body tracks");
        return clip;
    }
}

public static class HumanoidBones
{
    public static IReadOnlyDictionary<string,string> Parents { get; } = Build();
    static Dictionary<string,string> Build()
    {
        var p=new Dictionary<string,string>();
        void Chain(params string[] n){for(int i=1;i<n.Length;i++) p[n[i]]=n[i-1];}
        Chain("hips","spine","chest","upperChest","neck","head","jaw");
        foreach(var s in new[]{"left","right"})
        {
            Chain("upperChest",s+"Shoulder",s+"UpperArm",s+"LowerArm",s+"Hand");
            Chain("hips",s+"UpperLeg",s+"LowerLeg",s+"Foot",s+"Toes");
            Chain("head",s+"Eye"); Chain(s+"Hand",s+"ThumbMetacarpal",s+"ThumbProximal",s+"ThumbDistal");
            foreach(var f in new[]{"Index","Middle","Ring","Little"}) Chain(s+"Hand",s+f+"Proximal",s+f+"Intermediate",s+f+"Distal");
        }
        return p;
    }
    public static Quaternion Fold(HumanoidPose p,string name,IReadOnlyDictionary<string,int> available)
    {
        var q=p.Rotation(name); string n=name;
        while(Parents.TryGetValue(n,out var parent) && !available.ContainsKey(parent)) { q=p.Rotation(parent)*q; n=parent; }
        return Quaternion.Normalize(q);
    }
}

/// <summary>Local clip playback; all methods are called on the application thread.</summary>
public sealed class MotionPlayer
{
    public MotionClip? Clip { get; private set; }
    public float Time { get; private set; }
    public bool Playing { get; private set; }
    public bool Loop { get; set; } = true;
    public float Speed { get; set; } = 1;
    public bool RootMotion { get; set; }
    public HumanoidPose Current { get; private set; } = new();
    public Vector3 Travel { get; private set; }
    HumanoidPose from=new(); float fadeDuration,fadeTime;
    public void Play(MotionClip clip,float fade=.3f)
    {
        Clip=clip; Time=0; from=Current; fadeTime=0; fadeDuration=Math.Max(0,fade); Playing=true;
        if(fadeDuration==0) Current=clip.Sample(0);
    }
    public void Pause()=>Playing=false;
    public void Resume(){if(Clip!=null){if(Time>=Clip.Duration) Play(Clip,0);else Playing=true;}}
    public void Stop(){Playing=false;Clip=null;Time=0;Current=new();Travel=Vector3.Zero;}
    public void Seek(float time){if(Clip==null)return; Time=Math.Clamp(time,0,Clip.Duration);fadeTime=fadeDuration;Current=Clip.Sample(Time);}
    public void Update(float dt)
    {
        if(!Playing || Clip==null || !float.IsFinite(dt) || dt<=0)return;
        var clip=Clip; float advance=dt*Math.Clamp(Speed,0,4); float next=Time+advance; int cycles=0;
        if(Loop && clip.Duration>0 && next>=clip.Duration){cycles=(int)(next/clip.Duration);next%=clip.Duration;}
        else if(next>=clip.Duration){next=clip.Duration;Playing=false;}
        var target=clip.Sample(next);
        if(RootMotion)
        {
            var delta=target.HipsOffset-clip.Sample(Time).HipsOffset;
            if(cycles>0)delta+=cycles*(clip.Sample(clip.Duration).HipsOffset-clip.Sample(0).HipsOffset);
            Travel+=new Vector3(delta.X,0,delta.Z);
        }
        Time=next;fadeTime+=dt;
        Current=fadeDuration>0 && fadeTime<fadeDuration?HumanoidPose.Mix(from,target,fadeTime/fadeDuration):target;
    }
}
