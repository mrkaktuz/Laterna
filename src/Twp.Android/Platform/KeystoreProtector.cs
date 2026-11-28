using System.Security.Cryptography;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Twp.Core.Abstractions;

namespace Twp.Android.Platform;

/// <summary>
/// The session and keys.dat at rest (stage 3, I1.5): AES-256-GCM with a key that lives in the Android Keystore and never
/// leaves it (not exportable, not in backups). A file copied to another device, or left from a reinstall, cannot be
/// opened there: the app starts with a new sign-in, as on Windows with a file of another user.
/// Format: 1 (version) · IV length · IV · ciphertext with the 16-byte tag.
/// Errors: the file cannot be opened with this phone's key (no key, a wrong tag, not our envelope) →
/// CryptographicException (a new sign-in); the key store failing now (keystore2 busy right after a boot, a provider
/// error) → IOException, so the session is kept and tried again (SecureSessionStream lets it through).
/// </summary>
internal sealed class KeystoreProtector : ISecretProtector
{
    private const string Store = "AndroidKeyStore";
    private const string Alias = "laterna-secrets-v1";
    private const byte Version = 1;
    private readonly Lock _gate = new();
    private IKey? _key;

    public byte[] Protect(ReadOnlySpan<byte> data)
    {
        try
        {
            var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
            cipher.Init(Javax.Crypto.CipherMode.EncryptMode, Key()); // the Keystore picks a fresh random IV
            var iv = cipher.GetIV()!;
            var sealedData = cipher.DoFinal(data.ToArray())!;
            var output = new byte[2 + iv.Length + sealedData.Length];
            output[0] = Version;
            output[1] = (byte)iv.Length;
            iv.CopyTo(output, 2);
            sealedData.CopyTo(output, 2 + iv.Length);
            return output;
        }
        catch (Java.Lang.Exception ex) { throw new IOException($"Keystore encryption failed now ({ex.GetType().Name}).", ex); }
    }

    public byte[] Unprotect(ReadOnlySpan<byte> data)
    {
        // The Keystore always gives a 12-byte GCM IV: any other length is a damaged file, not a key store failing now.
        if (data.Length < 2 + 12 + 16 || data[0] != Version || data[1] != 12)
            throw new CryptographicException("Not a Laterna Keystore envelope.");
        var ivLength = data[1];
        try
        {
            var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
            cipher.Init(Javax.Crypto.CipherMode.DecryptMode, Key(create: false), new GCMParameterSpec(128, data.Slice(2, ivLength).ToArray()));
            return cipher.DoFinal(data[(2 + ivLength)..].ToArray())!;
        }
        catch (AEADBadTagException ex) { throw new CryptographicException("Not encrypted with this phone's key.", ex); }
        catch (Java.Lang.Exception ex) { throw new IOException($"Keystore decryption failed now ({ex.GetType().Name}).", ex); }
    }

    private IKey Key(bool create = true)
    {
        lock (_gate)
        {
            if (_key is not null) return _key;
            IKey? existing;
            try
            {
                var ks = KeyStore.GetInstance(Store)!;
                ks.Load(null);
                existing = ks.GetKey(Alias, null);
            }
            catch (Java.Lang.Exception ex) { throw new IOException($"Keystore not reachable now ({ex.GetType().Name}).", ex); }
            if (existing is not null) return _key = existing;
            // No key (first start, or the app's data was cleared): nothing old can be opened with a new one.
            if (!create) throw new CryptographicException("No Keystore key yet.");
            try
            {
                var gen = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, Store)!;
                gen.Init(new KeyGenParameterSpec.Builder(Alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
                    .SetBlockModes(KeyProperties.BlockModeGcm)
                    .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
                    .SetKeySize(256)
                    .SetRandomizedEncryptionRequired(true)
                    .Build());
                return _key = gen.GenerateKey()!;
            }
            catch (Java.Lang.Exception ex) { throw new IOException($"Keystore key not created now ({ex.GetType().Name}).", ex); }
        }
    }
}
