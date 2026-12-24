// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.Web.Endpoint.Hutao;
using System.Net.Http;

namespace Snap.Hutao.Remastered.Core.LifeCycle;

[Service(ServiceLifetime.Transient)]
public sealed partial class SentryIpAddressEnricher
{
    private readonly IHutaoEndpointsFactory hutaoEndpointsFactory;
    private readonly HttpClient httpClient;

    [GeneratedConstructor]
    public partial SentryIpAddressEnricher(IServiceProvider serviceProvider, HttpClient httpClient);

    public ValueTask ConfigureAsync()
    {
        // Offline/local mode: skip remote IP lookup against discontinued server.
        return ValueTask.CompletedTask;
    }
}