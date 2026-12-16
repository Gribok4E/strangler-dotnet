using Gateway.Routing;

namespace Strangler.UnitTests;

public class RolloutBucketTests
{
    [Theory]
    [InlineData("client-1")]
    [InlineData("client-2")]
    [InlineData("Ünïcödé")]
    public void The_same_key_always_gets_the_same_bucket(string key)
    {
        var first = RolloutBucket.For(key);

        Assert.InRange(first, 0, 99);
        Assert.All(Enumerable.Range(0, 20), _ => Assert.Equal(first, RolloutBucket.For(key)));
    }

    [Fact]
    public void The_bucket_of_a_key_does_not_change_between_releases()
    {
        Assert.Equal(44, RolloutBucket.For("client-1"));
    }

    [Fact]
    public void Keys_spread_over_the_buckets()
    {
        var buckets = Enumerable.Range(0, 10_000).Select(index => RolloutBucket.For($"client-{index}")).ToList();

        Assert.Equal(100, buckets.Distinct().Count());
        Assert.InRange(buckets.Count(bucket => bucket < 10), 800, 1200);
        Assert.InRange(buckets.Count(bucket => bucket < 50), 4700, 5300);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_key_the_bucket_is_random(string? key)
    {
        var buckets = Enumerable.Range(0, 2_000).Select(_ => RolloutBucket.For(key)).ToList();

        Assert.All(buckets, bucket => Assert.InRange(bucket, 0, 99));
        Assert.True(buckets.Distinct().Count() > 50);
    }
}
