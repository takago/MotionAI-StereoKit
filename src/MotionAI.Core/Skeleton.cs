using System.Numerics;
using System.Text.Json;

namespace MotionAI.Core;

public sealed class Skeleton
{
    public sealed record Node(string Name, int Parent, Matrix4x4 Local, Matrix4x4 World, int Depth)
    {
        public Quaternion LocalRotation => Rotation(Local);
        public Quaternion WorldRotation => Rotation(World);
        public Vector3 LocalPosition => Local.Translation;
    }
    public Node[] Nodes { get; }
    public IReadOnlyDictionary<string, int> Bones { get; }
    public bool IsVrm0 { get; }
    public float HipHeight => Nodes[Bones["hips"]].World.Translation.Y;
    public Quaternion CanonicalBasis => IsVrm0 ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) : Quaternion.Identity;
    Skeleton(Node[] nodes, Dictionary<string,int> bones, bool legacy) { Nodes = nodes; Bones = bones; IsVrm0 = legacy; }
    public static Quaternion Rotation(Matrix4x4 m) => Matrix4x4.Decompose(m, out _, out var q, out _) ? JsonMath.Unit(q) : throw new FormatException("Cannot decompose node transform");
    public static Skeleton Read(JsonElement root, bool animation = false)
    {
        var ns = root.GetProperty("nodes"); int n = ns.GetArrayLength();
        if (n < 1 || n > 8192) throw new FormatException("Unsupported node count");
        int[] parents = Enumerable.Repeat(-1, n).ToArray(); var locals = new Matrix4x4[n];
        for (int i = 0; i < n; i++)
        {
            var node = ns[i];
            if (node.TryGetProperty("matrix", out var matrix))
            {
                if (animation) throw new NotSupportedException("VRMA matrix nodes are not supported");
                var x = matrix.EnumerateArray().Select(v => v.GetSingle()).ToArray();
                if (x.Length != 16) throw new FormatException("Invalid matrix");
                locals[i] = new(x[0],x[1],x[2],x[3],x[4],x[5],x[6],x[7],x[8],x[9],x[10],x[11],x[12],x[13],x[14],x[15]);
            }
            else
            {
                var p = node.TryGetProperty("translation",out var t) ? t.Vec() : Vector3.Zero;
                var q = node.TryGetProperty("rotation",out var r) ? r.Quat() : Quaternion.Identity;
                var s = node.TryGetProperty("scale",out var sc) ? sc.Vec() : Vector3.One;
                if (animation && Vector3.DistanceSquared(s, Vector3.One) > 1e-8f) throw new NotSupportedException("Scaled VRMA nodes");
                locals[i] = Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(p);
            }
            if (node.TryGetProperty("children",out var children)) foreach(var c in children.EnumerateArray())
            {
                int j = c.GetInt32(); if (j < 0 || j >= n || parents[j] != -1) throw new FormatException("Invalid hierarchy"); parents[j] = i;
            }
        }
        var result = new Node[n]; var state = new byte[n];
        void Resolve(int i, int depth)
        {
            if (state[i] == 2) return;
            if (state[i] == 1 || depth > 256) throw new FormatException("Cyclic or too deep hierarchy");
            state[i] = 1; int p = parents[i];
            if (p >= 0) Resolve(p, depth+1);
            var name = ns[i].TryGetProperty("name",out var v) ? v.GetString() : null;
            result[i] = new(name ?? "node"+i, p, locals[i], p < 0 ? locals[i] : locals[i]*result[p].World, p < 0 ? 0 : result[p].Depth+1);
            state[i] = 2;
        }
        for(int i=0;i<n;i++) Resolve(i,0);
        var ext = root.GetProperty("extensions"); bool legacy = false;
        var map = new Dictionary<string,int>(StringComparer.Ordinal);
        void Add(string name,int i)
        {
            if (i < 0 || i >= n || map.ContainsValue(i) || !map.TryAdd(name,i)) throw new FormatException("Invalid humanoid mapping: "+name);
        }
        if (animation || ext.TryGetProperty("VRMC_vrm", out _))
        {
            var spec = ext.GetProperty(animation ? "VRMC_vrm_animation" : "VRMC_vrm");
            if (animation && spec.GetProperty("specVersion").GetString() != "1.0") throw new NotSupportedException("VRMA 1.0 required");
            foreach(var b in spec.GetProperty("humanoid").GetProperty("humanBones").EnumerateObject()) Add(b.Name,b.Value.GetProperty("node").GetInt32());
        }
        else
        {
            legacy = true;
            foreach(var b in ext.GetProperty("VRM").GetProperty("humanoid").GetProperty("humanBones").EnumerateArray())
            {
                string name=b.GetProperty("bone").GetString()!;
                if(name.EndsWith("ThumbProximal")) name=name.Replace("ThumbProximal","ThumbMetacarpal");
                else if(name.EndsWith("ThumbIntermediate")) name=name.Replace("ThumbIntermediate","ThumbProximal");
                Add(name,b.GetProperty("node").GetInt32());
            }
        }
        if (!map.ContainsKey("hips")) throw new FormatException("Missing hips");
        var skeleton = new Skeleton(result,map,legacy);
        if (!float.IsFinite(skeleton.HipHeight) || skeleton.HipHeight <= .001f) throw new FormatException("Invalid rest hip height");
        return skeleton;
    }
}
