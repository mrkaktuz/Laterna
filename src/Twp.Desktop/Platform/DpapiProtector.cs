using System.Runtime.Versioning;
using System.Security.Cryptography;
using Twp.Core.Abstractions;

namespace Twp.Desktop.Platform;

/// <summary>DPAPI, CurrentUser scope: the file is useless for another Windows user or machine.</summary>
[SupportedOSPlatform("windows")]
internal sealed class DpapiProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "Laterna.session.v1"u8.ToArray();

    public byte[] Protect(ReadOnlySpan<byte> data) =>
        ProtectedData.Protect(data.ToArray(), Entropy, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(ReadOnlySpan<byte> data) =>
        ProtectedData.Unprotect(data.ToArray(), Entropy, DataProtectionScope.CurrentUser);
}
