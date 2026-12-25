using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace EscPos.NET.UnitTest.GlobalTests
{
    public class SambaPrinterTests
    {
        [Fact]
        public async Task SambaPrinter_WritesBufferedJobToDestination()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "EscPos.NET.Tests", Guid.NewGuid().ToString("N"));
            var staging = Path.Combine(tempRoot, "staging");
            var destination = Path.Combine(tempRoot, "printer.bin");
            Directory.CreateDirectory(tempRoot);
            var payload = new byte[] { 0x1B, 0x40, 0x53, 0x61, 0x6D, 0x62, 0x61, 0x0A };

            try
            {
                using (var printer = new SambaPrinter(staging, destination))
                {
                    printer.Write(payload);

                    var deadline = DateTime.UtcNow.AddSeconds(5);
                    while (DateTime.UtcNow < deadline && !File.Exists(destination))
                    {
                        await Task.Delay(25);
                    }

                    Assert.True(File.Exists(destination), "SambaPrinter did not copy the job to the destination.");
                    Assert.Equal(payload, File.ReadAllBytes(destination));
                }

                Assert.Empty(Directory.GetFiles(staging));
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
            }
        }
    }
}
