using SmartFlow.Api.Endpoints;

namespace SmartFlow.Api.Tests.Endpoints;

public sealed class ApiKeyComparisonTests
{
    // SF-02: CryptographicOperations.FixedTimeEquals returns early when the inputs differ in length,
    // so timing could reveal the key length. Every key must therefore become the same number of bytes.
    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("test-api-key")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("ä€😀 non-ASCII key")]
    public void Comparable_bytes_have_the_same_length_for_every_key(string key)
    {
        Assert.Equal(32, ApiKeyComparison.ToComparableBytes(key).Length);
    }

    [Fact]
    public void Comparable_bytes_of_a_very_long_key_have_the_same_length()
    {
        Assert.Equal(32, ApiKeyComparison.ToComparableBytes(new string('x', 10_000)).Length);
    }

    [Fact]
    public void Identical_keys_match()
    {
        Assert.True(ApiKeyComparison.Matches("secret-key", "secret-key"));
    }

    [Theory]
    [InlineData("secret-kez")]   // same length, one character different
    [InlineData("secret-key-2")] // longer
    [InlineData("secret")]       // shorter
    [InlineData("")]             // missing header
    [InlineData("SECRET-KEY")]   // comparison is case-sensitive
    public void Different_keys_do_not_match(string provided)
    {
        Assert.False(ApiKeyComparison.Matches("secret-key", provided));
    }
}
