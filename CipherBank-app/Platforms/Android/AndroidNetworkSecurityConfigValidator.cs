// <copyright file="AndroidNetworkSecurityConfigValidator.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using System.Xml;
using System.Xml.Linq;
using CipherBank_app.Security;
using AndroidResources = Android.Content.Res.Resources;

namespace CipherBank_app.Platforms.Android;

internal static class AndroidNetworkSecurityConfigValidator
{
    internal static void Validate(AndroidResources resources)
    {
        ArgumentNullException.ThrowIfNull(resources);

        using XmlReader reader = resources.GetXml(Resource.Xml.network_security_config);
        AndroidNetworkSecurityConfigXmlValidator.Validate(
            XDocument.Load(reader),
            TimeProvider.System,
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(CertificatePinPolicy.ProductionPin),
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(CertificatePinPolicy.BackupPin),
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(CertificatePinPolicy.SandboxPin),
            AndroidCertificatePinPolicy.ToAndroidNetworkSecurityPin(CertificatePinPolicy.SandboxBackupPin));
    }
}
