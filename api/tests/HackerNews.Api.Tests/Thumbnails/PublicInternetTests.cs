using System.Net;
using HackerNews.Api.Thumbnails;

namespace HackerNews.Api.Tests.Thumbnails;

public sealed class PublicInternetTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("0.255.255.255")]
    [InlineData("10.0.0.0")]
    [InlineData("10.255.255.255")]
    [InlineData("100.64.0.0")]
    [InlineData("100.127.255.255")]
    [InlineData("127.0.0.1")]
    [InlineData("127.255.255.255")]
    [InlineData("169.254.169.254")]
    [InlineData("172.16.0.0")]
    [InlineData("172.31.255.255")]
    [InlineData("192.0.0.1")]
    [InlineData("192.0.2.1")]
    [InlineData("192.168.0.0")]
    [InlineData("192.168.255.255")]
    [InlineData("198.18.0.0")]
    [InlineData("198.19.255.255")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("224.0.0.1")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:192.168.1.1")]
    [InlineData("::2")]
    [InlineData("::a00:1")]
    [InlineData("64:ff9b::a00:1")]
    [InlineData("64:ff9b:1::a00:1")]
    [InlineData("2001::1")]
    [InlineData("2001:0:ffff::1")]
    [InlineData("2002:a00:1::1")]
    [InlineData("2002:ffff::1")]
    [InlineData("2001:db8::1")]
    [InlineData("fc00::1")]
    [InlineData("fdff:ffff::1")]
    [InlineData("fe80::1")]
    [InlineData("fec0::1")]
    [InlineData("ff02::1")]
    public void Refuses_addresses_that_are_not_on_the_public_internet(string address) =>
        Assert.False(PublicInternet.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("1.0.0.0")]
    [InlineData("8.8.8.8")]
    [InlineData("9.255.255.255")]
    [InlineData("11.0.0.0")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.0")]
    [InlineData("126.255.255.255")]
    [InlineData("128.0.0.0")]
    [InlineData("169.253.255.255")]
    [InlineData("169.255.0.0")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.0")]
    [InlineData("192.0.1.0")]
    [InlineData("192.0.3.0")]
    [InlineData("192.167.255.255")]
    [InlineData("192.169.0.0")]
    [InlineData("198.17.255.255")]
    [InlineData("198.20.0.0")]
    [InlineData("198.51.99.255")]
    [InlineData("198.51.101.0")]
    [InlineData("203.0.112.255")]
    [InlineData("203.0.114.0")]
    [InlineData("223.255.255.255")]
    [InlineData("::1:0:1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9a::1")]
    [InlineData("64:ff9b:2::1")]
    [InlineData("2001:1::1")]
    [InlineData("2003::1")]
    [InlineData("2001:db7::1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("fbff::1")]
    [InlineData("fe7f::1")]
    public void Allows_public_addresses(string address) =>
        Assert.True(PublicInternet.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://localhost/")]
    [InlineData("https://[::1]/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    public async Task Does_not_connect_to_a_private_address(string url)
    {
        using var client = new HttpClient(PublicInternet.CreateHandler());

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(url, Token));

        Assert.Contains("is not a public address", exception.ToString());
    }

    [Theory]
    [InlineData("http://example.com:8080/")]
    [InlineData("https://example.com:22/")]
    [InlineData("http://example.com:444/")]
    public async Task Does_not_connect_to_a_port_other_than_the_web_ports(string url)
    {
        using var client = new HttpClient(PublicInternet.CreateHandler());

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(url, Token));

        Assert.Contains("is not allowed", exception.ToString());
    }

    [Fact]
    public void Follows_few_redirects_and_keeps_no_cookies_or_proxy()
    {
        using var handler = PublicInternet.CreateHandler();

        Assert.NotNull(handler.ConnectCallback);
        Assert.True(handler.AllowAutoRedirect);
        Assert.Equal(3, handler.MaxAutomaticRedirections);
        Assert.Equal(DecompressionMethods.All, handler.AutomaticDecompression);
        Assert.Equal(TimeSpan.FromMinutes(2), handler.PooledConnectionLifetime);
        Assert.False(handler.UseCookies);
        Assert.False(handler.UseProxy);
    }
}
