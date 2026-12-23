using Optimizer.Core.Platform;

namespace Optimizer.Core.Tests;

/// <summary>Sizes as the Storage page, the cleanup rows and the install media show them.</summary>
public class ByteSizeTests
{
    [Theory]
    [InlineData(0L, "0 KB")]
    [InlineData(1L, "1 KB")]
    [InlineData(511L, "1 KB")] // a Recycle Bin with one small file read "0 KB in 1 file"
    [InlineData(1023L, "1 KB")]
    [InlineData(1024L, "1 KB")]
    [InlineData(12L * 1024, "12 KB")]
    [InlineData(1023L * 1024, "1023 KB")]
    [InlineData((1L << 20) - 1, "1 MB")] // read "1024 KB" before
    [InlineData(512L << 20, "512 MB")]
    [InlineData(1023L << 20, "1023 MB")]
    [InlineData((1L << 30) - 1, "1 GB")] // read "1024 MB" before
    [InlineData(2L << 30, "2 GB")]
    [InlineData(1023L << 30, "1023 GB")]
    [InlineData((1L << 40) - 1, "1 TB")]
    [InlineData(1L << 40, "1 TB")]
    [InlineData(2L << 40, "2 TB")]
    public void ASizeIsNeverZeroForSomething(long bytes, string text) => Assert.Equal(text, ByteSize.Format(bytes));
}
