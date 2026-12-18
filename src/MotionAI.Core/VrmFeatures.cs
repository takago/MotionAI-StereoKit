using System.Text.Json;

namespace MotionAI.Core;

/// <summary>Reports imported VRM extensions without implying the renderer implements them.</summary>
public sealed record VrmFeatures(int MToonMaterials,int SpringChains,int ExpressionPresets,int MorphTargets)
{
    public static VrmFeatures Read(JsonElement root)
    {
        int toon=0,springs=0,expressions=0,morphs=0;
        if(root.TryGetProperty("materials",out var materials))foreach(var m in materials.EnumerateArray())
            if(m.TryGetProperty("extensions",out var e)&&e.TryGetProperty("VRMC_materials_mtoon",out _))toon++;
        if(root.TryGetProperty("meshes",out var meshes))foreach(var mesh in meshes.EnumerateArray())foreach(var p in mesh.GetProperty("primitives").EnumerateArray())
            if(p.TryGetProperty("targets",out var t))morphs+=t.GetArrayLength();
        if(root.TryGetProperty("extensions",out var ext))
        {
            if(ext.TryGetProperty("VRMC_springBone",out var sb)&&sb.TryGetProperty("springs",out var ss))springs=ss.GetArrayLength();
            if(ext.TryGetProperty("VRMC_vrm",out var vrm)&&vrm.TryGetProperty("expressions",out var es))foreach(var group in es.EnumerateObject())if(group.Value.ValueKind==JsonValueKind.Object)expressions+=group.Value.EnumerateObject().Count();
            if(ext.TryGetProperty("VRM",out var legacy))
            {
                if(legacy.TryGetProperty("materialProperties",out var ms))foreach(var m in ms.EnumerateArray())if(m.TryGetProperty("shader",out var sh)&&sh.GetString()=="VRM/MToon")toon++;
                if(legacy.TryGetProperty("secondaryAnimation",out var sa)&&sa.TryGetProperty("boneGroups",out var bg))springs=bg.GetArrayLength();
                if(legacy.TryGetProperty("blendShapeMaster",out var bs)&&bs.TryGetProperty("blendShapeGroups",out var groups))expressions=groups.GetArrayLength();
            }
        }
        return new(toon,springs,expressions,morphs);
    }
}
