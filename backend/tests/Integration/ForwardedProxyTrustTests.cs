using System.Net;
using KurumsalSignage.Api.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class ForwardedProxyTrustTests
{
    private static ForwardedHeadersOptions? Parse(params (string Key, string? Value)[] entries)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(entries.ToDictionary(entry => entry.Key, entry => entry.Value))
            .Build();
        return ForwardedProxyTrust.FromConfiguration(configuration);
    }

    [Fact]
    public void WithoutConfiguration_ReturnsNullSoMiddlewareIsNotAdded()
    {
        Assert.Null(Parse());
        Assert.Null(Parse(("ReverseProxy:KnownProxies:0", " "), ("ReverseProxy:KnownNetworks:0", "")));
    }

    [Fact]
    public void ConfiguredProxiesAndNetworks_TrustOnlyListedForwardedFor()
    {
        var options = Parse(
            ("ReverseProxy:KnownProxies:0", "10.0.0.10"),
            ("ReverseProxy:KnownProxies:1", "::1"),
            ("ReverseProxy:KnownNetworks:0", "10.1.0.0/16"));

        Assert.NotNull(options);
        Assert.Equal(ForwardedHeaders.XForwardedFor, options!.ForwardedHeaders);
        Assert.Equal(1, options.ForwardLimit);
        Assert.Equal([IPAddress.Parse("10.0.0.10"), IPAddress.Parse("::1")], options.KnownProxies.ToArray());
        Assert.Single(options.KnownIPNetworks);
        Assert.Equal(IPAddress.Parse("10.1.0.0"), options.KnownIPNetworks.Single().BaseAddress);
        Assert.Equal(16, options.KnownIPNetworks.Single().PrefixLength);
    }

    [Fact]
    public void ScalarEnvironmentValues_AreAcceptedAsCommaSeparatedLists()
    {
        var options = Parse(
            ("ReverseProxy:KnownProxies", "10.0.0.10, 10.0.0.11"),
            ("ReverseProxy:KnownNetworks", "10.1.0.0/16, 10.2.0.0/16"));

        Assert.NotNull(options);
        Assert.Equal(
            [IPAddress.Parse("10.0.0.10"), IPAddress.Parse("10.0.0.11")],
            options!.KnownProxies.ToArray());
        Assert.Equal(2, options.KnownIPNetworks.Count);
    }

    [Theory]
    [InlineData("ReverseProxy:KnownProxies:0", "proxy.local")]
    [InlineData("ReverseProxy:KnownNetworks:0", "10.1.0.0")]
    [InlineData("ReverseProxy:KnownNetworks:0", "10.1.0.0/33")]
    public void InvalidEntries_FailAtStartup(string key, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Parse((key, value)));
        Assert.Contains("ReverseProxy", exception.Message, StringComparison.Ordinal);
    }
}
