using Xunit;

namespace GPUControlLab.Tests
{
    public sealed class UpdateServiceTests
    {
        [Theory]
        [InlineData("sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
        [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789")]
        public void Sha256DigestValidationAcceptsOnlyCanonicalHex(string digest)
        {
            Assert.True(UpdateService.IsValidSha256Digest(digest, out string normalized));
            Assert.Equal(64, normalized.Length);
        }

        [Theory]
        [InlineData("")]
        [InlineData("sha256:short")]
        [InlineData("sha256:zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
        public void Sha256DigestValidationRejectsMalformedValues(string digest)
        {
            Assert.False(UpdateService.IsValidSha256Digest(digest, out _));
        }

        [Theory]
        [InlineData("https://github.com/XxGMDxX/VYRON/releases/download/v1.0.6/VYRON-win-x64.zip", true)]
        [InlineData("http://github.com/XxGMDxX/VYRON/releases/download/v1.0.6/VYRON-win-x64.zip", false)]
        [InlineData("https://evil.example/VYRON-win-x64.zip", false)]
        [InlineData("https://user:pass@github.com/VYRON-win-x64.zip", false)]
        public void DownloadUriPolicyRequiresGithubHttps(string uri, bool expected)
        {
            Assert.Equal(expected, UpdateService.IsAllowedDownloadUri(uri));
        }

        [Fact]
        public void WindowsArgumentQuotingPreservesPathsWithSpaces()
        {
            Assert.Equal("\"C:\\Program Files\\VYRON\"", UpdateService.QuoteWindowsArgument("C:\\Program Files\\VYRON"));
            Assert.Equal("\"--restart\"", UpdateService.QuoteWindowsArgument("--restart"));
        }
    }
}
