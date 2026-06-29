using Xunit;
using ApiGateway.Services;

namespace ApiGateway.Tests.Services
{
    public class EmailCanonicalizerTests
    {
        private readonly EmailCanonicalizer _canonicalizer = new();

        [Theory]
        [InlineData("User@Example.COM", "user@example.com")]
        [InlineData("  user@example.com  ", "user@example.com")]
        public void Canonicalize_LowercasesAndTrims(string input, string expected)
        {
            Assert.Equal(expected, _canonicalizer.Canonicalize(input));
        }

        [Theory]
        [InlineData("user+tag@gmail.com", "user@gmail.com")]
        [InlineData("user+foo+bar@example.com", "user@example.com")]
        public void Canonicalize_StripsPlusSuffix(string input, string expected)
        {
            Assert.Equal(expected, _canonicalizer.Canonicalize(input));
        }

        [Theory]
        [InlineData("u.s.e.r@gmail.com", "user@gmail.com")]
        [InlineData("u.s.e.r@googlemail.com", "user@gmail.com")]
        public void Canonicalize_RemovesDotsForGmail(string input, string expected)
        {
            Assert.Equal(expected, _canonicalizer.Canonicalize(input));
        }

        [Fact]
        public void Canonicalize_PreservesDotsForNonGmail()
        {
            Assert.Equal("first.last@outlook.com", _canonicalizer.Canonicalize("first.last@outlook.com"));
        }

        [Fact]
        public void Canonicalize_NormalizesGoogleMailToGmail()
        {
            Assert.Equal("user@gmail.com", _canonicalizer.Canonicalize("user@googlemail.com"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Canonicalize_ReturnsEmptyForInvalidInput(string? input)
        {
            Assert.Equal(string.Empty, _canonicalizer.Canonicalize(input!));
        }

        [Fact]
        public void Canonicalize_HandlesNoAtSign()
        {
            Assert.Equal("noemail", _canonicalizer.Canonicalize("noemail"));
        }

        [Fact]
        public void Canonicalize_CombinesDotAndPlusForGmail()
        {
            Assert.Equal("user@gmail.com", _canonicalizer.Canonicalize("u.s.e.r+tag@gmail.com"));
        }
    }
}
