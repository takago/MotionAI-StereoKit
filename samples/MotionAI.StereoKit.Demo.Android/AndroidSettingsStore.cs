using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using MotionAI.DotNet;

namespace MotionAI.StereoKit.Demo;

internal sealed class AndroidSettingsStore(string directory)
{
    const string Alias = "motionai.engine.settings.v1";
    const int IvLength = 12;
    string FilePath => Path.Combine(directory, "engine.settings.enc");
    string LegacyPath => Path.Combine(directory, "engine.json");
    readonly object gate = new();

    static IKey GetKey(bool create)
    {
        using var store = KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null, null);
        var key = store.GetKey(Alias, null);
        if (key != null) return key;
        if (!create) throw new IOException("Engine settings key unavailable.");
        using var generator = KeyGenerator.GetInstance("AES", "AndroidKeyStore")!;
        using var builder = new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt);
        using var spec = builder.SetBlockModes("GCM").SetEncryptionPaddings("NoPadding").SetKeySize(256).Build();
        generator.Init(spec);
        return generator.GenerateKey()!;
    }
    public EngineConnectionSettings Load()
    {
        lock (gate)
        {
            if (File.Exists(FilePath))
            {
                using var input = File.OpenRead(FilePath);
                if (input.Length < 1 + IvLength + 16 || input.Length > EngineConnectionSettings.MaxBytes + 1 + IvLength + 16) throw new IOException("Invalid encrypted settings.");
                byte[] data = new byte[(int)input.Length]; input.ReadExactly(data);
                if (data[0] != 1) throw new IOException("Unsupported encrypted settings version.");
                using var key = GetKey(false);
                using var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
                using var parameters = new GCMParameterSpec(128, data[1..(1 + IvLength)]);
                cipher.Init(CipherMode.DecryptMode, key, parameters);
                byte[] plain = cipher.DoFinal(data[(1 + IvLength)..])!;
                try { using var stream = new MemoryStream(plain, false); return EngineConnectionSettings.Read(stream, httpsOnly: true); }
                finally { Array.Clear(plain); }
            }
            if (File.Exists(LegacyPath))
            {
                EngineConnectionSettings old;
                using (var input = File.OpenRead(LegacyPath)) old = EngineConnectionSettings.Read(input, httpsOnly: true);
                Save(old); // Migration deletes legacy plaintext only after successful encrypted save.
                return old;
            }
            return new EngineConnectionSettings();
        }
    }
    public void Save(EngineConnectionSettings settings)
    {
        lock (gate)
        {
            byte[] plain = settings.Encode(httpsOnly: true);
            string tmp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var key = GetKey(true);
                using var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
                cipher.Init(CipherMode.EncryptMode, key);
                byte[] iv = cipher.GetIV()!;
                if (iv.Length != IvLength) throw new IOException("Unexpected settings encryption IV.");
                byte[] encrypted = cipher.DoFinal(plain)!;
                using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { output.WriteByte(1); output.Write(iv); output.Write(encrypted); output.Flush(true); }
                File.Move(tmp, FilePath, true);
                try { if (File.Exists(LegacyPath)) File.Delete(LegacyPath); }
                catch (Exception) { global::Android.Util.Log.Warn("MotionAI", "Encrypted settings saved; legacy private plaintext cleanup failed."); }
            }
            finally { Array.Clear(plain); if (File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
