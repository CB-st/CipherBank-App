// <copyright file="MainApplication.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using Android.App;
using Android.Runtime;

namespace CipherBank_app;

[Application]
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp()
    {
#if !DEBUG
        Platforms.Android.AndroidNetworkSecurityConfigValidator.Validate(
            Resources ?? throw new InvalidOperationException("Android resources are unavailable."));
#endif
        return MauiProgram.CreateMauiApp();
    }
}
