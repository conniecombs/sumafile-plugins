using System.Text;
using Xunit;
using TextReport = SumaFile.TextInspector.Report;
using TypeReport = SumaFile.FileMix.Report;

namespace SumaFile.Plugins.Tests;

public sealed class MarketplaceReportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("sumafile-reports-").FullName;

    [Fact]
    public void TextInspectorDistinguishesBomCrLfLfCrTrailingSpaceAndUnterminatedLastLine()
    {
        var data = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes("a \r\nb\nc\rd\t")).ToArray();
        var report = TextReport.Analyze(data);
        Assert.Equal("UTF-16BE with BOM", report.Format);
        Assert.Equal((4, 1, 1, 1, 2, false), (report.Lines, report.Windows, report.Unix, report.Classic, report.Trailing, report.FinalNewline));
        Assert.Equal(0, TextReport.Analyze([]).Lines);
        Assert.Equal(1, TextReport.Analyze("abc\n"u8.ToArray()).Lines);
        Assert.True(TextReport.Analyze("abc\n"u8.ToArray()).FinalNewline);
        Assert.Throws<InvalidDataException>(() => TextReport.Analyze([0xff]));
        Assert.Throws<InvalidDataException>(() => TextReport.Analyze([0, 0, 0]));
        Assert.Throws<OperationCanceledException>(() => TextReport.Analyze([], new CancellationToken(true)));
    }

    [Fact]
    public void FileMixGroupsByExtensionWithoutFollowingSubfolders()
    {
        var one = Path.Combine(_folder, "file.TxT");
        File.WriteAllText(one, "abc");
        File.WriteAllText(Path.Combine(_folder, "other.txt"), "hello");
        var sub = Directory.CreateDirectory(Path.Combine(_folder, "nested")).FullName;
        File.WriteAllText(Path.Combine(sub, "nested.txt"), "abc");
        Assert.Contains(".txt   ·   2   ·   8 bytes", TypeReport.Describe(_folder, [], default));
        Assert.Contains(".txt   ·   1   ·   3 bytes", TypeReport.Describe(null, [one, sub], default));
        Assert.Throws<OperationCanceledException>(() => TypeReport.Describe(_folder, [], new CancellationToken(true)));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
