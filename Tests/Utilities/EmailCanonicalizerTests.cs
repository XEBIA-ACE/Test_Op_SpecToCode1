using Xunit;
using ApiGateway.Utilities;

namespace ApiGateway.Tests.Utilities
{
    public class EmailCanonicalizerTests
    {
        [Theory]
        [InlineData("User@Example.COM", "user@example.com")]
        [InlineData("  user@example.com  ", "user@example.com")]
        [InlineData("user+tag@example.com", "user@example.com")]
        [InlineData("u.s.e.r@gmail.com", "user@gmail.com")]
        [InlineData("u.s.e.r+tag@gmail.com", "user@gmail.com")]
        [InlineData("u.s.e.r@googlemail.com", "user@googlemail.com")]
        [InlineData("user+tag@outlook.com", "user@outlook.com")]
        [InlineData("user.name@outlook.com", "user.name@outlook.com")]
        public void Canonicalize_ReturnsExpected(string input, string expected)
        {
            Assert.Equal(expected, EmailCanonicalizer.Canonicalize(input));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Canonicalize_NullOrWhitespace_ReturnsEmpty(string? input)
        {
            Assert.Equal(string.Empty, EmailCanonicalizer.Canonicalize(input!));
        }

        [Fact]
        public void Canonicalize_NoAtSign_ReturnsLowercasedInput()
        {
            Assert.Equal("noemail", EmailCanonicalizer.Canonicalize("NoEmail"));
        }
    }
}
