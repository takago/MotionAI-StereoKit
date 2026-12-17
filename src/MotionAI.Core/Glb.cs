using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace MotionAI.Core;

// Embedded GLB 2.0 only. No network or external buffer access.
public sealed class Glb : IDisposable
{
    readonly JsonDocument doc;
    public JsonElement Json => doc.RootElement;
    public byte[] Binary { get; }
    Glb(JsonDocument doc, byte[] binary) { this.doc = doc; Binary = binary; }
    public static Glb Read(string path, int limit = 256 * 1024 * 1024)
    {
        using var f = File.OpenRead(path);
        return ReadStream(f, limit);
    }
    public static Glb Read(byte[] bytes, int limit = 256 * 1024 * 1024)
    {
        using var f = new MemoryStream(bytes, writable: false);
        return ReadStream(f, limit);
    }
    static Glb ReadStream(Stream f, int limit)
    {
        if (f.Length < 20 || f.Length > limit) throw new FormatException("GLB size outside limit");
        using var r = new BinaryReader(f);
        if (r.ReadUInt32() != 0x46546c67 || r.ReadUInt32() != 2 || r.ReadUInt32() != f.Length)
            throw new FormatException("Invalid GLB 2.0 header");
        byte[]? json = null, bin = null;
        while (f.Position < f.Length)
        {
            if (f.Length - f.Position < 8) throw new FormatException("Truncated chunk header");
            uint size = r.ReadUInt32(), type = r.ReadUInt32();
            if (size % 4 != 0 || size > f.Length - f.Position) throw new FormatException("Invalid chunk size");
            var bytes = r.ReadBytes((int)size);
            if (type == 0x4e4f534a && json == null) json = bytes;
            else if (type == 0x004e4942 && bin == null) bin = bytes;
        }
        if (json == null) throw new FormatException("Missing JSON chunk");
        return new Glb(JsonDocument.Parse(json), bin ?? Array.Empty<byte>());
    }
    public float[] Accessor(int index, int width)
    {
        var a = Json.GetProperty("accessors")[index];
        if (a.TryGetProperty("sparse", out _) || a.GetProperty("componentType").GetInt32() != 5126 ||
            a.GetProperty("type").GetString() != (width == 1 ? "SCALAR" : width == 3 ? "VEC3" : "VEC4"))
            throw new NotSupportedException("Only dense FLOAT animation accessors are supported");
        var v = Json.GetProperty("bufferViews")[a.GetProperty("bufferView").GetInt32()];
        if (v.GetProperty("buffer").GetInt32() != 0) throw new NotSupportedException("External buffer");
        int count = a.GetProperty("count").GetInt32(), stride = v.Int("byteStride", width * 4),
            offset = a.Int("byteOffset"), start = v.Int("byteOffset"), length = v.GetProperty("byteLength").GetInt32();
        if (count < 1 || count > 500000 || stride < width * 4 || offset < 0 || start < 0 || length < 0 ||
            (long)offset + (long)(count - 1) * stride + width * 4 > length || (long)start + length > Binary.Length)
            throw new FormatException("Accessor out of bounds");
        var result = new float[count * width];
        for (int i = 0; i < count; i++) for (int j = 0; j < width; j++)
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(Binary.AsSpan(start + offset + i * stride + j * 4, 4));
            if (!float.IsFinite(value)) throw new FormatException("Nonfinite accessor");
            result[i * width + j] = value;
        }
        return result;
    }
    public void Dispose() => doc.Dispose();
}

internal static class JsonMath
{
    public static int Int(this JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out var x) ? x.GetInt32() : fallback;
    public static Vector3 Vec(this JsonElement a) => new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
    public static Quaternion Quat(this JsonElement a) => Unit(new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle(), a[3].GetSingle()));
    public static Quaternion Unit(Quaternion q)
    {
        if (!float.IsFinite(q.LengthSquared()) || q.LengthSquared() < 1e-12f) throw new FormatException("Invalid quaternion");
        return Quaternion.Normalize(q);
    }
}
