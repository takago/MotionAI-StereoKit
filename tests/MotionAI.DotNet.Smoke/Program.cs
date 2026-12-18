using System.Numerics;
using MotionAI.DotNet;

if(args.Length<2){Console.Error.WriteLine("Usage: smoke avatar.vrm motion.vrma [more.vrma ...]");return 2;}
using var glb=Glb.Read(args[0]);var rig=Skeleton.Read(glb.Json);
Console.WriteLine($"VRM bones={rig.Bones.Count}, hip={rig.HipHeight:F3}m");
foreach(var path in args.Skip(1))
{
    var clip=MotionClip.Read(path);
    if(clip.Duration<=0)throw new Exception("Expected nonempty sample");
    for(int i=0;i<=60;i++)
    {
        var pose=clip.Sample(clip.Duration*i/60f);
        foreach(var q in pose.Rotations.Values)if(Math.Abs(q.Length()-1)>1e-4f)throw new Exception("Non-unit rotation");
        foreach(var (name,idx) in rig.Bones)
        {
            var node=rig.Nodes[idx];var w=rig.CanonicalBasis*node.WorldRotation;var l=node.LocalRotation;
            var delta=HumanoidBones.Fold(pose,name,rig.Bones);
            var local=Quaternion.Normalize(l*Quaternion.Inverse(w)*delta*w);
            var captured=Quaternion.Normalize(w*Quaternion.Inverse(l)*local*Quaternion.Inverse(w));
            if(Math.Abs(Quaternion.Dot(captured,delta))<.9999f)throw new Exception("Retarget round trip: "+name);
        }
    }
    var player=new MotionPlayer();player.Play(clip,0);player.Update(clip.Duration*.5f);player.Pause();var time=player.Time;player.Update(.1f);if(time!=player.Time)throw new Exception("Pause");player.Resume();player.Update(clip.Duration);if(Math.Abs(player.Time-time)>.001f)throw new Exception("Loop");player.Stop();if(player.Playing||player.Time!=0)throw new Exception("Stop");
    Console.WriteLine($"OK {clip.Name}: {clip.Duration:F3}s, {clip.Rotations.Count} tracks");
}
return 0;
