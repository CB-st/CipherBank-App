// <copyright file="AndroidNetworkSecurityConfigXmlValidator.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using CipherBank_app.Security;

namespace CipherBank_app.Platforms.Android;

internal static class AndroidNetworkSecurityConfigXmlValidator
{
    private const string BaseConfigElement = "base-config";
    private const string CertificatesElement = "certificates";
    private const string CleartextTrafficPermittedAttribute = "cleartextTrafficPermitted";
    private const string DebugOverridesElement = "debug-overrides";
    private const string DigestAttribute = "digest";
    private const string DomainConfigElement = "domain-config";
    private const string DomainElement = "domain";
    private const string ExpirationAttribute = "expiration";
    private const string ExpirationFormat = "yyyy-MM-dd";
    private const string IncludeSubdomainsAttribute = "includeSubdomains";
    private const string NetworkSecurityConfigElement = "network-security-config";
    private const string OverridePinsAttribute = "overridePins";
    private const string PinElement = "pin";
    private const string PinSetElement = "pin-set";
    private const string Sha256DigestName = "SHA-256";
    private const string PlaceholderMarker = "REPLACE_WITH_";
    private const string TrueValue = "true";
    private const string FalseValue = "false";

    internal static void Validate(
        XDocument document,
        TimeProvider timeProvider,
        string productionPrimaryPin,
        string productionBackupPin,
        string sandboxPrimaryPin,
        string sandboxBackupPin)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentException.ThrowIfNullOrWhiteSpace(productionPrimaryPin);
        ArgumentException.ThrowIfNullOrWhiteSpace(productionBackupPin);
        ArgumentException.ThrowIfNullOrWhiteSpace(sandboxPrimaryPin);
        ArgumentException.ThrowIfNullOrWhiteSpace(sandboxBackupPin);

        RejectBypassSettings(document);
        ValidatePinFormats(document);
        ValidatePinSetExpirations(document, timeProvider);

        Dictionary<string, List<string>> pinsByHost = ReadPinsByHost(document);
        RequireConfiguredHost(pinsByHost, CertificatePinPolicy.ProductionHost);
        RequireConfiguredHost(pinsByHost, CertificatePinPolicy.SandboxHost);
        ValidatePinnedHostPins(
            pinsByHost,
            productionPrimaryPin,
            productionBackupPin,
            sandboxPrimaryPin,
            sandboxBackupPin);
    }

    private static void RejectBypassSettings(XDocument document)
    {
        foreach (XElement element in document.Descendants())
        {
            if (IsTrue(element.Attribute(OverridePinsAttribute)?.Value))
            {
                throw new InvalidOperationException(
                    "Android network security config must not set overridePins=\"true\".");
            }
        }

        foreach (XElement debugOverrides in document.Descendants(DebugOverridesElement))
        {
            foreach (XElement certificates in debugOverrides.Descendants(CertificatesElement))
            {
                string? overridePins = certificates.Attribute(OverridePinsAttribute)?.Value;
                if (overridePins is not null && !IsFalse(overridePins))
                {
                    throw new InvalidOperationException(
                        "Android network security config must not set overridePins=\"true\".");
                }
            }
        }
    }

    private static void ValidatePinFormats(XDocument document)
    {
        foreach (XElement pinElement in document.Descendants(PinElement))
        {
            if (!string.Equals(
                    pinElement.Attribute(DigestAttribute)?.Value,
                    Sha256DigestName,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Android network security pins must use digest=\"SHA-256\".");
            }

            ValidatePinFormat(pinElement.Value.Trim());
        }
    }

    private static void ValidatePinSetExpirations(XDocument document, TimeProvider timeProvider)
    {
        DateOnly today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        foreach (XElement pinSet in document.Descendants(PinSetElement))
        {
            string? expirationValue = pinSet.Attribute(ExpirationAttribute)?.Value;
            if (string.IsNullOrWhiteSpace(expirationValue)
                || !DateOnly.TryParseExact(
                    expirationValue,
                    ExpirationFormat,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateOnly expiration))
            {
                throw new InvalidOperationException(
                    "Android network security pin-set expiration is missing or invalid.");
            }

            if (today >= expiration)
            {
                throw new InvalidOperationException(
                    "Android network security pin-set expiration is expired.");
            }
        }
    }

    private static Dictionary<string, List<string>> ReadPinsByHost(XDocument document)
    {
        Dictionary<string, List<string>> pinsByHost = new(StringComparer.Ordinal);

        foreach (XElement domainConfig in document.Descendants(DomainConfigElement))
        {
            XElement[] domains = [.. domainConfig.Elements(DomainElement)];
            if (domains.Length != 1 || string.IsNullOrWhiteSpace(domains[0].Value))
            {
                throw new InvalidOperationException(
                    "Each Android network security domain-config must name one domain.");
            }

            string host = domains[0].Value.Trim();
            if (CertificatePinPolicy.RequiresPinning(host))
            {
                RequirePinnedDomainCoverage(document, domainConfig, domains[0], host);
            }

            List<string> pins =
            [
                .. domainConfig.Elements(PinSetElement)
                    .Elements(PinElement)
                    .Select(static pin => pin.Value.Trim()),
            ];
            if (!pinsByHost.TryAdd(host, pins))
            {
                throw new InvalidOperationException(
                    $"Android network security config contains duplicate settings for {host}.");
            }
        }

        return pinsByHost;
    }

    private static void RequirePinnedDomainCoverage(
        XDocument document,
        XElement domainConfig,
        XElement domain,
        string host)
    {
        if (!IsTrue(domain.Attribute(IncludeSubdomainsAttribute)?.Value))
        {
            throw new InvalidOperationException(
                $"Android network security pinned domain {host} must set includeSubdomains=\"true\".");
        }

        if (IsCleartextTrafficPermitted(document, domainConfig))
        {
            throw new InvalidOperationException(
                $"Android network security pinned domain {host} must not set cleartextTrafficPermitted=\"true\".");
        }
    }

    private static bool IsCleartextTrafficPermitted(XDocument document, XElement domainConfig)
    {
        for (XElement? current = domainConfig; current is not null; current = current.Parent)
        {
            if (current.Name.LocalName is DomainConfigElement or BaseConfigElement)
            {
                string? value = current.Attribute(CleartextTrafficPermittedAttribute)?.Value;
                if (value is not null)
                {
                    return IsTrue(value);
                }
            }

            if (string.Equals(
                    current.Name.LocalName,
                    NetworkSecurityConfigElement,
                    StringComparison.Ordinal))
            {
                break;
            }
        }

        XElement? baseConfig = document.Root?.Element(BaseConfigElement);
        return IsTrue(baseConfig?.Attribute(CleartextTrafficPermittedAttribute)?.Value);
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

    private static void RequireConfiguredHost(
        Dictionary<string, List<string>> pinsByHost,
        string host)
    {
        if (!pinsByHost.ContainsKey(host))
        {
            throw new InvalidOperationException(
                $"Android network security config has no pin set for {host}.");
        }
    }

    private static void ValidatePinnedHostPins(
        Dictionary<string, List<string>> pinsByHost,
        string productionPrimaryPin,
        string productionBackupPin,
        string sandboxPrimaryPin,
        string sandboxBackupPin)
    {
        foreach (KeyValuePair<string, List<string>> entry in pinsByHost)
        {
            if (!CertificatePinPolicy.RequiresPinning(entry.Key))
            {
                continue;
            }

            bool productionHost = HostMatches(entry.Key, CertificatePinPolicy.ProductionHost);
            string primaryPin = productionHost ? productionPrimaryPin : sandboxPrimaryPin;
            string backupPin = productionHost ? productionBackupPin : sandboxBackupPin;
            ValidatePinSet(entry.Key, entry.Value, primaryPin, backupPin);
        }
    }

    private static void ValidatePinSet(
        string host,
        List<string> configuredPins,
        string primaryPin,
        string backupPin)
    {
        string[] expectedPins = [primaryPin, backupPin];
        if (configuredPins.Count != expectedPins.Length
            || !configuredPins.ToHashSet(StringComparer.Ordinal).SetEquals(expectedPins))
        {
            throw new InvalidOperationException(
                $"Android network security pins do not match CertificatePinPolicy for {host}.");
        }
    }

    private static bool HostMatches(string hostname, string pinnedHost) =>
        string.Equals(hostname, pinnedHost, StringComparison.OrdinalIgnoreCase)
        || hostname.EndsWith("." + pinnedHost, StringComparison.OrdinalIgnoreCase);

    private static bool IsTrue(string? value) =>
        string.Equals(value, TrueValue, StringComparison.OrdinalIgnoreCase);

    private static bool IsFalse(string? value) =>
        string.Equals(value, FalseValue, StringComparison.OrdinalIgnoreCase);
}
