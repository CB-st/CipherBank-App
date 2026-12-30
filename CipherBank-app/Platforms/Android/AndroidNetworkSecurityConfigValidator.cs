// <copyright file="AndroidNetworkSecurityConfigValidator.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;
using CipherBank_app.Security;
using AndroidResources = Android.Content.Res.Resources;

namespace CipherBank_app.Platforms.Android;

internal static class AndroidNetworkSecurityConfigValidator
{
    private const string DomainConfigElement = "domain-config";
    private const string DomainElement = "domain";
    private const string PinElement = "pin";
    private const string Sha256DigestName = "SHA-256";
    private const string PlaceholderMarker = "REPLACE_WITH_";

    internal static void Validate(AndroidResources resources)
    {
        ArgumentNullException.ThrowIfNull(resources);

        using XmlReader reader = resources.GetXml(Resource.Xml.network_security_config);
        Dictionary<string, List<string>> pinsByHost = ReadPinsByHost(XDocument.Load(reader));

        ValidateConfiguredHost(
            pinsByHost,
            CertificatePinPolicy.ProductionHost,
            CertificatePinPolicy.ProductionPin,
            CertificatePinPolicy.BackupPin);
        ValidateConfiguredHost(
            pinsByHost,
            CertificatePinPolicy.SandboxHost,
            CertificatePinPolicy.SandboxPin,
            CertificatePinPolicy.SandboxBackupPin);
    }

    private static Dictionary<string, List<string>> ReadPinsByHost(XDocument document)
    {
        Dictionary<string, List<string>> pinsByHost = new(StringComparer.Ordinal);

        foreach (XElement pinElement in document.Descendants(PinElement))
        {
            if (!string.Equals(
                    pinElement.Attribute("digest")?.Value,
                    Sha256DigestName,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Android network security pins must use digest=\"SHA-256\".");
            }

            ValidatePinFormat(pinElement.Value.Trim());
        }

        foreach (XElement domainConfig in document.Descendants(DomainConfigElement))
        {
            XElement[] domains = [.. domainConfig.Elements(DomainElement)];
            if (domains.Length != 1 || string.IsNullOrWhiteSpace(domains[0].Value))
            {
                throw new InvalidOperationException(
                    "Each Android network security domain-config must name one domain.");
            }

            string host = domains[0].Value.Trim();
            List<string> pins =
            [
                .. domainConfig.Descendants(PinElement).Select(static pin => pin.Value.Trim()),
            ];
            if (!pinsByHost.TryAdd(host, pins))
            {
                throw new InvalidOperationException(
                    $"Android network security config contains duplicate settings for {host}.");
            }
        }

        return pinsByHost;
    }

    private static void ValidatePinFormat(string pin)
    {
        if (pin.Contains(PlaceholderMarker, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Android network security config contains a certificate pin placeholder.");
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        if (!Convert.TryFromBase64String(pin, digest, out int bytesWritten)
            || bytesWritten != SHA256.HashSizeInBytes
            || !string.Equals(Convert.ToBase64String(digest), pin, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Android network security pins must be canonical Base64 SHA-256 digests.");
        }
    }

    private static void ValidateConfiguredHost(
        Dictionary<string, List<string>> pinsByHost,
        string host,
        string primaryPolicyPin,
        string backupPolicyPin)
    {
        if (!pinsByHost.TryGetValue(host, out List<string>? configuredPins))
        {
            throw new InvalidOperationException(
                $"Android network security config has no pin set for {host}.");
        }

        string[] expectedPins =
        [
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(primaryPolicyPin),
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(backupPolicyPin),
        ];
        if (configuredPins.Count != expectedPins.Length
            || !configuredPins.ToHashSet(StringComparer.Ordinal).SetEquals(expectedPins))
        {
            throw new InvalidOperationException(
                $"Android network security pins do not match CertificatePinPolicy for {host}.");
        }
    }
}
