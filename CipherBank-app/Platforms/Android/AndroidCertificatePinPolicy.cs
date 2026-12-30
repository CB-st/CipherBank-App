// <copyright file="AndroidCertificatePinPolicy.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

namespace CipherBank_app.Platforms.Android;

internal static class AndroidCertificatePinPolicy
{
    private const string SpkiSha256Prefix = "sha256/";

    internal static string ToAndroidNetworkSecurityPin(string policyPin)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policyPin);
        if (!policyPin.StartsWith(SpkiSha256Prefix, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "C# SPKI pins must start with sha256/. Android network security config stores only the Base64 digest.",
                nameof(policyPin));
        }

        return policyPin[SpkiSha256Prefix.Length..];
    }
}
