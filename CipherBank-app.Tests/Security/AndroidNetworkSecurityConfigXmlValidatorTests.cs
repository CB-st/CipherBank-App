// <copyright file="AndroidNetworkSecurityConfigXmlValidatorTests.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using CipherBank_app.Platforms.Android;
using CipherBank_app.Security;
using FluentAssertions;
using Xunit;

namespace CipherBank_app.Tests.Security;

public sealed class AndroidNetworkSecurityConfigXmlValidatorTests
{
    private static readonly DateTimeOffset ClockUtc = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly string ProductionPrimaryPin = CanonicalPin("production-primary");
    private static readonly string ProductionBackupPin = CanonicalPin("production-backup");
    private static readonly string SandboxPrimaryPin = CanonicalPin("sandbox-primary");
    private static readonly string SandboxBackupPin = CanonicalPin("sandbox-backup");
    private static readonly string NestedChildPrimaryPin = CanonicalPin("nested-child-primary");
    private static readonly string NestedChildBackupPin = CanonicalPin("nested-child-backup");

    [Fact]
    public void Validate_AcceptsValidPinnedConfig()
    {
        Action act = () => Validate(ValidConfigXml());

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_RejectsPlaceholderPins()
    {
        string xml = ValidConfigXml(
            productionPrimaryPin: "REPLACE_WITH_PRODUCTION_PIN=");

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*placeholder*");
    }

    [Fact]
    public void Validate_RejectsNonCanonicalBase64Pins()
    {
        string xml = ValidConfigXml(
            productionPrimaryPin: NonCanonicalPin(ProductionPrimaryPin));

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*canonical Base64*");
    }

    [Fact]
    public void Validate_RejectsPinsThatDoNotMatchExpectedDigests()
    {
        string xml = ValidConfigXml(
            productionPrimaryPin: CanonicalPin("mismatched-primary"));

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*do not match*");
    }

    [Fact]
    public void Validate_RejectsExpiredPinSet()
    {
        string xml = ValidConfigXml(expiration: "2026-12-28");

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*expired*");
    }

    [Fact]
    public void Validate_RejectsUnparseablePinSetExpiration()
    {
        string xml = ValidConfigXml(expiration: "31-12-2027");

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*expiration*");
    }

    [Fact]
    public void Validate_RejectsMissingPinSetExpiration()
    {
        string xml = ValidConfigXml(includeExpiration: false);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*expiration*");
    }

    [Fact]
    public void Validate_RejectsPinWithNonSha256Digest()
    {
        string xml = ValidConfigXml(productionDigest: "SHA-1");

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*SHA-256*");
    }

    [Fact]
    public void Validate_RejectsOverridePinsTrue()
    {
        string xml = ValidConfigXml(
            extraXml: """
                <debug-overrides>
                    <trust-anchors>
                        <certificates src="user" overridePins="true" />
                    </trust-anchors>
                </debug-overrides>
                """);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*overridePins*");
    }

    [Fact]
    public void Validate_AcceptsDebugOverridesCertificatesWithoutOverridePins()
    {
        string xml = ValidConfigXml(
            extraXml: """
                <debug-overrides>
                    <trust-anchors>
                        <certificates src="user" />
                    </trust-anchors>
                </debug-overrides>
                """);

        Action act = () => Validate(xml);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_AcceptsDebugOverridesCertificatesWithOverridePinsFalse()
    {
        string xml = ValidConfigXml(
            extraXml: """
                <debug-overrides>
                    <trust-anchors>
                        <certificates src="user" overridePins="false" />
                    </trust-anchors>
                </debug-overrides>
                """);

        Action act = () => Validate(xml);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_RejectsCleartextTrafficOnPinnedDomain()
    {
        string xml = ValidConfigXml(productionCleartextTrafficPermitted: "true");

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*cleartextTrafficPermitted*");
    }

    [Fact]
    public void Validate_RejectsPinnedDomainWithoutIncludeSubdomains()
    {
        string xml = ValidConfigXml(productionIncludeSubdomains: null);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*includeSubdomains*");
    }

    [Fact]
    public void Validate_RejectsSandboxHostWithoutIncludeSubdomains()
    {
        string xml = ValidConfigXml(sandboxIncludeSubdomains: null);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*includeSubdomains*");
    }

    [Fact]
    public void Validate_RejectsDuplicateHostEntries()
    {
        string xml = ValidConfigXml(
            extraXml: $"""
                <domain-config>
                    <domain includeSubdomains="true">{CertificatePinPolicy.ProductionHost}</domain>
                    <pin-set expiration="2027-12-31">
                        <pin digest="SHA-256">{ProductionPrimaryPin}</pin>
                        <pin digest="SHA-256">{ProductionBackupPin}</pin>
                    </pin-set>
                </domain-config>
                """);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*duplicate*");
    }

    [Fact]
    public void Validate_DoesNotMixNestedDomainConfigPinSets()
    {
        string xml = ValidConfigXml(
            nestedProductionChildXml: $"""
                    <domain-config>
                        <domain includeSubdomains="true">payments.{CertificatePinPolicy.ProductionHost}</domain>
                        <pin-set expiration="2027-12-31">
                            <pin digest="SHA-256">{ProductionPrimaryPin}</pin>
                            <pin digest="SHA-256">{ProductionBackupPin}</pin>
                        </pin-set>
                    </domain-config>
                """);

        Action act = () => Validate(xml);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_RejectsNestedPinnedHostWithDifferentPins()
    {
        string xml = ValidConfigXml(
            nestedProductionChildXml: $"""
                    <domain-config>
                        <domain includeSubdomains="true">payments.{CertificatePinPolicy.ProductionHost}</domain>
                        <pin-set expiration="2027-12-31">
                            <pin digest="SHA-256">{NestedChildPrimaryPin}</pin>
                            <pin digest="SHA-256">{NestedChildBackupPin}</pin>
                        </pin-set>
                    </domain-config>
                """);

        Action act = () => Validate(xml);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*do not match*");
    }

    private static void Validate(string xml)
    {
        AndroidNetworkSecurityConfigXmlValidator.Validate(
            XDocument.Parse(xml),
            new FixedTimeProvider(ClockUtc),
            ProductionPrimaryPin,
            ProductionBackupPin,
            SandboxPrimaryPin,
            SandboxBackupPin);
    }

    private static string ValidConfigXml(
        string? productionPrimaryPin = null,
        string expiration = "2027-12-31",
        bool includeExpiration = true,
        string productionDigest = "SHA-256",
        string? productionIncludeSubdomains = "true",
        string? sandboxIncludeSubdomains = "true",
        string? productionCleartextTrafficPermitted = null,
        string extraXml = "",
        string nestedProductionChildXml = "")
    {
        string productionDomainAttributes = productionIncludeSubdomains is null
            ? string.Empty
            : $" includeSubdomains=\"{productionIncludeSubdomains}\"";
        string sandboxDomainAttributes = sandboxIncludeSubdomains is null
            ? string.Empty
            : $" includeSubdomains=\"{sandboxIncludeSubdomains}\"";
        string productionConfigAttributes = productionCleartextTrafficPermitted is null
            ? string.Empty
            : $" cleartextTrafficPermitted=\"{productionCleartextTrafficPermitted}\"";
        string pinSetOpen = includeExpiration
            ? $"<pin-set expiration=\"{expiration}\">"
            : "<pin-set>";

        return $"""
            <network-security-config>
                <domain-config{productionConfigAttributes}>
                    <domain{productionDomainAttributes}>{CertificatePinPolicy.ProductionHost}</domain>
                    {pinSetOpen}
                        <pin digest="{productionDigest}">{productionPrimaryPin ?? ProductionPrimaryPin}</pin>
                        <pin digest="SHA-256">{ProductionBackupPin}</pin>
                    </pin-set>
            {nestedProductionChildXml}
                </domain-config>
                <domain-config>
                    <domain{sandboxDomainAttributes}>{CertificatePinPolicy.SandboxHost}</domain>
                    {pinSetOpen}
                        <pin digest="SHA-256">{SandboxPrimaryPin}</pin>
                        <pin digest="SHA-256">{SandboxBackupPin}</pin>
                    </pin-set>
                </domain-config>
                <base-config cleartextTrafficPermitted="false">
                    <trust-anchors>
                        <certificates src="system" />
                    </trust-anchors>
                </base-config>
            {extraXml}
            </network-security-config>
            """;
    }

    private static string CanonicalPin(string seed) =>
        Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));

    private static string NonCanonicalPin(string canonicalPin)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
        int index = canonicalPin.Length - 1;
        while (index >= 0 && canonicalPin[index] == '=')
        {
            index--;
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        foreach (char candidate in alphabet)
        {
            if (candidate == canonicalPin[index])
            {
                continue;
            }

            char[] chars = canonicalPin.ToCharArray();
            chars[index] = candidate;
            string mutated = new(chars);
            if (Convert.TryFromBase64String(mutated, digest, out int bytesWritten)
                && bytesWritten == SHA256.HashSizeInBytes
                && !string.Equals(Convert.ToBase64String(digest), mutated, StringComparison.Ordinal))
            {
                return mutated;
            }
        }

        throw new InvalidOperationException("Unable to construct a non-canonical Base64 pin.");
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
