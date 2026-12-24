using FitVM;
using System.Net;
using Xunit;

public class GateRulesTests
{
    const string Proxy = "172.29.73.10";

    [Fact]
    public void MappedIPv6PeerIsNormalizedToIPv4()
    {
        var result = Gate.Source(IPAddress.Parse("192.168.4.25").MapToIPv6(), null, "", "");
        Assert.Equal("192.168.4.25", result.Ip);
        Assert.False(result.Admin);
    }

    [Fact]
    public void LoopbackWithoutProxyIsAdmin()
    {
        var result = Gate.Source(IPAddress.Loopback, null, "", "");
        Assert.True(result.Admin);
        Assert.True(result.Allowed);
    }

    [Fact]
    public void MissingPeerIsDenied()
    {
        var result = Gate.Source(null, null, "", "");
        Assert.False(result.Allowed);
        Assert.False(result.Admin);
        Assert.Equal("unknown", result.Ip);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("999.1.1.1")]
    [InlineData("::1")]
    [InlineData("10.0.0.2, 10.0.0.3")]
    public void InvalidForwardedValueIsRejected(string forwarded)
    {
        var result = Gate.Source(IPAddress.Parse(Proxy), Proxy, forwarded, "phone");
        Assert.False(result.Allowed);
        Assert.False(result.Admin);
        Assert.Equal(Proxy, result.Ip);
    }

    [Fact]
    public void PhoneChannelGivesClientAddressWithoutAdminRights()
    {
        var result = Gate.Source(IPAddress.Parse(Proxy), Proxy, "192.168.4.25", "phone");
        Assert.True(result.Allowed);
        Assert.False(result.Admin);
        Assert.Equal("192.168.4.25", result.Ip);
        Assert.NotEqual(Proxy, result.Ip);
    }

    [Theory]
    [InlineData("")]
    [InlineData("admin")]
    [InlineData("LOCAL")]
    [InlineData("local ")]
    public void UnknownChannelIsNotAllowed(string channel)
    {
        var result = Gate.Source(IPAddress.Parse(Proxy), Proxy, "192.168.4.25", channel);
        Assert.False(result.Allowed);
        Assert.False(result.Admin);
    }

    [Fact]
    public void HeadersFromAnotherPeerAreIgnored()
    {
        var result = Gate.Source(IPAddress.Parse("172.29.73.99"), Proxy, "127.0.0.1", "local");
        Assert.False(result.Allowed);
        Assert.False(result.Admin);
        Assert.Equal("172.29.73.99", result.Ip);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/Club", true)]
    [InlineData("/site.css", true)]
    [InlineData("/Access", false)]
    [InlineData("/Audit", false)]
    [InlineData("/Cards", false)]
    [InlineData("/Overview", false)]
    [InlineData("/Import", false)]
    public void MemberSeesOnlyClientPages(string path, bool expected) =>
        Assert.Equal(expected, Gate.CanEnter(false, "У-101", path));

    [Theory]
    [InlineData("/Import")]
    [InlineData("/Access")]
    [InlineData("/Club")]
    public void AdminSeesEverything(string path) => Assert.True(Gate.CanEnter(true, null, path));

    [Fact]
    public void GuestSeesNothing() => Assert.False(Gate.CanEnter(false, null, "/"));
}
