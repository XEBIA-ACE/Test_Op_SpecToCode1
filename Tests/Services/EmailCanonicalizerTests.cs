using Xunit;
using ApiGateway.Services;

namespace ApiGateway.Tests.Services
{
    public class EmailCanonicalizerTests
    {
        private readonly EmailCanonicalizer _sut = new();

        [Fact]
        public void Canonicalize_LowercasesEmail()
        {
            Assert.Equal("user@example.com", _sut.Canonicalize("User@Example.COM"));
        }

        [Fact]
        public void Canonicalize_StripsSubAddress()
        {
            Assert.Equal("user@example.com", _sut.Canonicalize("user+tag@example.com"));
        }

        [Fact]
        public void Canonicalize_GmailRemovesDotsAndSubAddress()
        {
            Assert.Equal("firstname@gmail.com", _sut.Canonicalize("first.name+promo@gmail.com"));
        }

        [Fact]
        public void Canonicalize_GooglemailTreatedAsGmail()
        {
            Assert.Equal("user@googlemail.com", _sut.Canonicalize("u.s.e.r+spam@googlemail.com"));
        }

        [Fact]
        public void Canonicalize_NonGmailKeepsDots()
        {
            Assert.Equal("first.name@outlook.com", _sut.Canonicalize("first.name+tag@outlook.com"));
        }

        [Fact]
        public void Canonicalize_EmptyOrWhitespace_ReturnsEmpty()
        {
            Assert.Equal(string.Empty, _sut.Canonicalize(""));
            Assert.Equal(string.Empty, _sut.Canonicalize("   "));
        }

        [Fact]
        public void Canonicalize_NoAtSign_ReturnsLowered()
        {
            Assert.Equal("noemail", _sut.Canonicalize("NoEmail"));
        }

        [Fact]
        public void Canonicalize_TrimsWhitespace()
        {
            Assert.Equal("user@example.com", _sut.Canonicalize("  user@example.com  "));
        }
    }
}
