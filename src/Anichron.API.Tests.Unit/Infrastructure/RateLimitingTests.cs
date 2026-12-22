using Anichron.API.Infrastructure;
using Microsoft.AspNetCore.Http;
using System.Net;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class RateLimitingTests
{
    private static string KeyOf(string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return RateLimiting.PartitionKey(context);
    }

    [Fact]
    public void PartitionKey_IPv4Address_IsTheAddress()
    {
        KeyOf("203.0.113.5").Should().Be("203.0.113.5");
    }

    [Fact]
    public void PartitionKey_IPv4MappedAddress_IsTheIPv4Address()
    {
        KeyOf("::ffff:203.0.113.5").Should().Be("203.0.113.5");
    }

    [Fact]
    public void PartitionKey_TwoIPv4MappedAddresses_AreTwoBuckets()
    {
        KeyOf("::ffff:203.0.113.5").Should().NotBe(KeyOf("::ffff:198.51.100.7"));
    }

    [Fact]
    public void PartitionKey_IPv6Address_IsItsSlash64Prefix()
    {
        KeyOf("2001:db8:1:2:aaaa:bbbb:cccc:dddd").Should().Be("2001:db8:1:2::/64");
    }

    [Fact]
    public void PartitionKey_TwoAddressesInOneSlash64_ShareABucket()
    {
        KeyOf("2001:db8:1:2::1").Should().Be(KeyOf("2001:db8:1:2:ffff:ffff:ffff:ffff"));
    }

    [Fact]
    public void PartitionKey_TwoSlash64s_AreTwoBuckets()
    {
        KeyOf("2001:db8:1:2::1").Should().NotBe(KeyOf("2001:db8:1:3::1"));
    }

    [Fact]
    public void PartitionKey_IPv6Loopback_IsItsSlash64Prefix()
    {
        KeyOf("::1").Should().Be("::/64");
    }

    [Fact]
    public void PartitionKey_RemoteAddressUnknown_SharesTheUnresolvedBucket()
    {
        RateLimiting.PartitionKey(new DefaultHttpContext()).Should().Be("unresolved");
    }
}
