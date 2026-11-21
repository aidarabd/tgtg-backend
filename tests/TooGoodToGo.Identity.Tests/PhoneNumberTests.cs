namespace TooGoodToGo.Identity.Tests;

public class PhoneNumberTests
{
    [Theory]
    [InlineData("+996555123456")]
    [InlineData("996555123456")]
    [InlineData("0555123456")]
    [InlineData("555123456")]
    [InlineData("+996 (555) 12-34-56")]
    [InlineData("  0555 123 456 ")]
    public void Normalizes_kyrgyz_numbers(string input)
    {
        Assert.True(PhoneNumber.TryNormalize(input, out var e164));
        Assert.Equal("+996555123456", e164);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("+77001234567")]    // not Kyrgyzstan
    [InlineData("+9965551234567")]  // too long
    public void Rejects_invalid_numbers(string? input)
    {
        Assert.False(PhoneNumber.TryNormalize(input, out var e164));
        Assert.Equal("", e164);
    }
}
