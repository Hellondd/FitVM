using FitVM;
using System.Net;
using Xunit;

public class AccessTests
{
    const string Proxy = "172.29.73.10";
    [Fact]
    public void DirectClientCannotForgeLocalAccess()
    {
        var result = Gate.Source(IPAddress.Parse("192.168.1.2"), null, "127.0.0.1", "local");
        Assert.False(result.Admin);
        Assert.Equal("192.168.1.2", result.Ip);
    }

    [Fact]
    public void WrongProxyIsDenied() =>
        Assert.False(Gate.Source(IPAddress.Loopback, Proxy, "127.0.0.1", "local").Allowed);

    [Theory]
    [InlineData("127.0.0.1", "phone", true, false)]
    [InlineData("10.0.0.2", "local", true, true)]
    [InlineData("10.0.0.2", "denied", false, false)]
    [InlineData("10.0.0.2, 127.0.0.1", "local", false, false)]
    public void OnlyOneAddressFromTrustedProxy(string ip, string channel, bool allowed, bool admin)
    {
        var result = Gate.Source(IPAddress.Parse(Proxy), Proxy, ip, channel);
        Assert.Equal(allowed, result.Allowed);
        Assert.Equal(admin, result.Admin);
    }

    [Fact]
    public void AdminPagesAreNotForMembers()
    {
        Assert.False(Gate.CanEnter(false,"У-101","/Import"));
        Assert.False(Gate.CanEnter(false,null,"/Club"));
        Assert.True(Gate.CanEnter(false,"У-101","/Club"));
    }

    [Theory]
    [InlineData(0, 1, null)]
    [InlineData(2, null, null)]
    [InlineData(1, 0, "Визиты закончились")]
    [InlineData(-1, 1, "Срок ещё не начался")]
    [InlineData(3, 5, "Абонемент истёк")]
    public void CheckInIncludesBothBoundaryDates(int day, int? balance, string? expected)
    {
        var start = new DateTime(2026,12,20);
        Assert.Equal(expected, CheckIn.Refusal(start.AddDays(day),start,start.AddDays(2),balance));
    }
}
