using System.IO;
using System.Text;
using LanShifter.Update;
using Xunit;

namespace LanShifter.Tests.Update
{
    public class ChecksumTests
    {
        private const string Hash = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08"; // sha256("test")

        [Theory]
        [InlineData(Hash + "  LanShifter-v1.2.0-win.zip")]
        [InlineData(Hash + " *LanShifter-v1.2.0-win.zip\r\n")]
        [InlineData("# checksums\n0000000000000000000000000000000000000000000000000000000000000000  other.zip\n" + Hash + "  LanShifter-v1.2.0-win.zip\n")]
        [InlineData(Hash + "  out/LanShifter-v1.2.0-win.zip")]
        [InlineData(Hash)]
        [InlineData("9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08  LanShifter-v1.2.0-win.zip")]
        public void ReadsTheExpectedHash(string file) =>
            Assert.Equal(Hash, Checksums.ExpectedHash(file, "LanShifter-v1.2.0-win.zip"));

        [Theory]
        [InlineData("")]
        [InlineData("not a checksum")]
        [InlineData(Hash + "  LanShifter-v1.1.0-win.zip")]
        [InlineData("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a0  LanShifter-v1.2.0-win.zip")]
        public void FindsNoHashForTheWrongFileOrBadContent(string file) =>
            Assert.Null(Checksums.ExpectedHash(file, "LanShifter-v1.2.0-win.zip"));

        [Fact]
        public void VerifiesAFile()
        {
            using (var dir = new TempDir())
            {
                string path = dir.Sub("p.zip");
                File.WriteAllText(path, "test", new UTF8Encoding(false));
                Assert.Equal(Hash, Checksums.Sha256OfFile(path));
                Checksums.Verify(path, Hash);
                Checksums.Verify(path, Hash.ToUpperInvariant());

                var bad = Assert.Throws<UpdateException>(() => Checksums.Verify(path, Hash.Replace('9', '8')));
                Assert.Equal(UpdateErrorKind.ChecksumMismatch, bad.Kind);
                var missing = Assert.Throws<UpdateException>(() => Checksums.Verify(path, null));
                Assert.Equal(UpdateErrorKind.NoChecksum, missing.Kind);
            }
        }
    }
}
