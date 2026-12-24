// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core;
using System.IO;

namespace Snap.Hutao.Remastered.Service.Metadata;

[Service(ServiceLifetime.Singleton)]
public sealed partial class MetadataOptions
{
    private readonly CultureOptions cultureOptions;

    [GeneratedConstructor]
    public partial MetadataOptions(IServiceProvider serviceProvider);

    [field: MaybeNull]
    public string LocalizedDataFolder
    {
        get
        {
            if (field is null)
            {
                string localBundleDir = Path.Combine(
                    AppContext.BaseDirectory,
                    "Snap.Hutao.Remastered.ContentDelivery",
                    "Snap.Metadata",
                    "Genshin",
                    cultureOptions.LocaleName);

                if (Directory.Exists(localBundleDir))
                {
                    field = localBundleDir;
                }
                else
                {
                    field = Path.Combine(HutaoRuntime.GetDataRepositoryDirectory(), "Snap.Metadata", "Genshin", cultureOptions.LocaleName);
                    Directory.CreateDirectory(field);
                }
            }

            return field;
        }
    }

    public string GetLocalizedLocalPath(string fileNameWithExtension)
    {
        return Path.Combine(LocalizedDataFolder, fileNameWithExtension);
    }
}