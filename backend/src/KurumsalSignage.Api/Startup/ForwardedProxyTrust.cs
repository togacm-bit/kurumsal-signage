using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.HttpOverrides;

namespace KurumsalSignage.Api.Startup;

/// <summary>
/// Ters proxy güven ayarı (B-2): uygulama ters proxy arkasındaysa giriş rate-limit'i istemciyi
/// proxy IP'siyle değil gerçek istemci IP'siyle ayırmalıdır. Yalnız yapılandırılmış güvenilir
/// proxy/ag adreslerinden gelen <c>X-Forwarded-For</c> başlığı işlenir; yapılandırma yoksa
/// <c>UseForwardedHeaders</c> eklenmez ve mevcut davranış (yalnız doğrudan bağlantı IP'si) korunur.
/// </summary>
public static class ForwardedProxyTrust
{
    public const string SectionName = "ReverseProxy";
    public const int ForwardLimit = 1;

    public static ForwardedHeadersOptions? FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var proxies = ReadList(section, "KnownProxies");
        var networks = ReadList(section, "KnownNetworks");
        if (proxies.Length == 0 && networks.Length == 0)
        {
            return null;
        }

        // Varsayılan loopback güveni kapalı: yalnız açıkça listelenen proxy'ler güvenilirdir.
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor,
            ForwardLimit = ForwardLimit
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();

        foreach (var raw in proxies)
        {
            if (!IPAddress.TryParse(raw?.Trim(), out var address))
            {
                throw new InvalidOperationException(
                    $"{SectionName}:KnownProxies geçersiz IP adresi içeriyor: '{raw}'.");
            }

            options.KnownProxies.Add(address);
        }

        foreach (var raw in networks)
        {
            if (!TryParseNetwork(raw, out var network))
            {
                throw new InvalidOperationException(
                    $"{SectionName}:KnownNetworks geçersiz CIDR içeriyor: '{raw}'.");
            }

            options.KnownIPNetworks.Add(network);
        }

        return options;
    }

    /// <summary>
    /// Dizi binding (<c>KnownProxies:0</c>) ve skaler ortam değişkeni (<c>ReverseProxy__KnownProxies=10.0.0.10,10.0.0.11</c>)
    /// biçimlerini birlikte okur; skaler biçim sessizce yok sayılıp katman kapanmasın (B-2 review L-1).
    /// </summary>
    private static string[] ReadList(IConfigurationSection section, string key)
    {
        var entries = new List<string>();
        var scalar = section[key];
        if (!string.IsNullOrWhiteSpace(scalar))
        {
            entries.AddRange(scalar.Split(','));
        }

        var array = section.GetSection(key).Get<string[]>();
        if (array is not null)
        {
            entries.AddRange(array);
        }

        return entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry))
            .Select(entry => entry.Trim())
            .ToArray();
    }

    private static bool TryParseNetwork(string? raw, out System.Net.IPNetwork network)
    {
        network = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var parts = raw.Trim().Split('/');
        if (parts.Length != 2
            || !IPAddress.TryParse(parts[0], out var address)
            || !int.TryParse(parts[1], out var prefixLength))
        {
            return false;
        }

        var maxLength = address.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
        if (prefixLength < 0 || prefixLength > maxLength)
        {
            return false;
        }

        network = new System.Net.IPNetwork(address, prefixLength);
        return true;
    }
}
