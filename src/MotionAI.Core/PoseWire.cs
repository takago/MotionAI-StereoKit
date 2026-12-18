using System.Numerics;

namespace MotionAI.Core;

/// <summary>Engine pose-stream-v1 serialization in VRM's right-handed canonical basis.</summary>
public static class PoseWire
{
    public static IReadOnlyList<string> Body {get;}=Array.AsReadOnly("hips leftUpperLeg rightUpperLeg spine leftLowerLeg rightLowerLeg chest leftFoot rightFoot upperChest leftToes rightToes neck leftShoulder rightShoulder head leftUpperArm rightUpperArm leftLowerArm rightLowerArm leftHand rightHand".Split(' '));
    public static float[] Vec(Vector3 p)=>[p.X,p.Y,p.Z];
    public static Dictionary<string,float[]> Rotations(HumanoidPose pose)
    {
        var result=new Dictionary<string,float[]>();
        foreach(var b in Body){var q=Quaternion.Normalize(pose.Rotation(b));result[b]=[q.X,q.Y,q.Z,q.W];}
        return result;
    }
    public static object Initial(HumanoidPose p)=>new {rotations=Rotations(p),hipsOffset=new[]{0f,p.HipsOffset.Y,0f}};
    public static object Frame(HumanoidPose p, IReadOnlyDictionary<string,Vector3> points,long seq,double time)=>new
    {type="pose",seq,time,rotations=Rotations(p),hipsOffset=new[]{0f,p.HipsOffset.Y,0f},positions=Body.ToDictionary(b=>b,b=>Vec(points[b]))};
    public static void CompletePoints(Dictionary<string,Vector3> p)
    {
        void Fill(string n,string a,string b,float t){if(!p.ContainsKey(n)&&p.TryGetValue(a,out var x)&&p.TryGetValue(b,out var y))p[n]=Vector3.Lerp(x,y,t);}
        Fill("chest","spine","head",.45f);Fill("neck","chest","head",.65f);Fill("upperChest","chest","neck",.5f);
        foreach(var side in new[]{"left","right"})
        {Fill(side+"Shoulder","upperChest",side+"UpperArm",.5f);if(!p.ContainsKey(side+"Toes")&&p.TryGetValue(side+"Foot",out var foot))p[side+"Toes"]=foot+new Vector3(0,-.055f,.12f);}
        foreach(var b in Body)if(!p.ContainsKey(b))throw new InvalidOperationException("Missing pose joint: "+b);
    }
}
