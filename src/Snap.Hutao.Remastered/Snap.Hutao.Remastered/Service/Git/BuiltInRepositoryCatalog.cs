// Copyright (c) Snap Hutao RP. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Core.Text.Json;
using Snap.Hutao.Remastered.Web.Hutao;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using System.Collections.Immutable;

namespace Snap.Hutao.Remastered.Service.Git;

public static class BuiltInRepositoryCatalog
{
    // Snapshot supplied for emergency use only after the live catalogue fails.
    // Mirrors the live api.snaphutaorp.org/git-repository/all catalogue: for each
    // repository the no-auth Gitcode mirror is tried before the auth-required
    // GitHub remote, so a fallback clone does not stall on missing credentials.
    private const string Snapshot = """
        {"data":[
          {"Id":3,"name":"Snap.Metadata","friendly_name":"Gitcode","https_url":"https://gitcode.com/SnapHutaoRemasteringProject/Snap.Metadata.git","web_url":"https://gitcode.com/SnapHutaoRemasteringProject/Snap.Metadata/","type":"Public","CreatedAt":"2026-04-07T17:12:48","UpdatedAt":"2026-04-07T17:12:52"},
          {"Id":10,"name":"Snap.Metadata","friendly_name":"","https_url":"https://github.com/SnapHutaoRemasteringProject/Snap.Metadata.git","web_url":"https://github.com/SnapHutaoRemasteringProject/Snap.Metadata.git","type":"Public","CreatedAt":"2026-04-07T17:12:48","UpdatedAt":"2026-04-07T17:12:52"},
          {"Id":11,"name":"Snap.ContentDelivery","friendly_name":"Gitcode","https_url":"https://gitcode.com/SnapHutaoRemasteringProject/Snap.ContentDelivery.git","web_url":"https://gitcode.com/SnapHutaoRemasteringProject/Snap.ContentDelivery/","type":"Public","CreatedAt":"2026-04-07T17:12:48","UpdatedAt":"2026-04-07T17:12:52"},
          {"Id":12,"name":"Snap.ContentDelivery","friendly_name":"","https_url":"https://github.com/SnapHutaoRemasteringProject/Snap.ContentDelivery.git","web_url":"https://github.com/SnapHutaoRemasteringProject/Snap.ContentDelivery.git","type":"Public","CreatedAt":"2007-01-06T17:04:46","UpdatedAt":"2006-05-10T15:47:46"}
        ],"retcode":0,"code":0,"message":"OK"}
        """;

    public static ImmutableArray<GitRepository> Create()
    {
        return JsonSerializer.Deserialize<HutaoResponse<ImmutableArray<GitRepository>>>(Snapshot, JsonOptions.Default)!.Data;
    }
}
