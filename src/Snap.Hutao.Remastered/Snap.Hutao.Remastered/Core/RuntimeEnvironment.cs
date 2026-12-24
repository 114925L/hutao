// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using Windows.ApplicationModel;

namespace Snap.Hutao.Remastered.Core;

public static class RuntimeEnvironment
{
    public static bool IsPackaged { get; }
    public static bool IsUnpackaged => !IsPackaged;

    static RuntimeEnvironment()
    {
        try
        {
            // A child process can inherit a package identity from the application that
            // launched it. Package.Current then succeeds even though this executable is
            // outside the package. Treat the process as packaged only when its executable
            // actually resides in that package's installed location.
            Package package = Package.Current;
            string packageDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(package.InstalledLocation.Path));
            string executableDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(AppContext.BaseDirectory));
            IsPackaged = string.Equals(packageDirectory, executableDirectory, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            IsPackaged = false;
        }
    }

    public static void TryRegisterProtocol()
    {
        if (IsPackaged)
        {
            // In packaged mode, protocol is registered via Package.appxmanifest
            return;
        }

        try
        {
            string? executablePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(executablePath))
            {
                return;
            }

            using (RegistryKey? key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\hutao"))
            {
                if (key is null)
                {
                    return;
                }

                key.SetValue(string.Empty, "URL:hutao");
                key.SetValue("URL Protocol", string.Empty);

                using (RegistryKey? commandKey = key.CreateSubKey(@"shell\open\command"))
                {
                    commandKey?.SetValue(string.Empty, $"\"{executablePath}\" \"%1\"");
                }
            }
        }
        catch
        {
            // Best effort registration
        }
    }
}
