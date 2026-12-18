#nullable enable

using Content.Arcane.Client.NoticeBoard;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane;

[TestFixture]
public sealed class NoticeBoardPreviewTest
{
    [TestCase("Move supplies [east", "Move supplies [east")]
    [TestCase("[bold]Ready[/bold] [east", "Ready [east")]
    [TestCase(null, "")]
    public void PreviewShowsLiteralTextAndOmitsFormatting(string? content, string expected)
    {
        Assert.That(NoticeBoardWindow.GetPreviewText(content), Is.EqualTo(expected));
    }
    [Test]
    public void PreviewTruncatesWithoutSplittingSurrogatePairs()
    {
        var exact = new string('a', 240);
        var beforePair = new string('a', 239);
        Assert.That(NoticeBoardWindow.GetPreviewText(exact), Is.EqualTo(exact));
        Assert.That(NoticeBoardWindow.GetPreviewText(exact + "x"), Is.EqualTo(exact + "…"));
        Assert.That(NoticeBoardWindow.GetPreviewText(beforePair + "🙂"), Is.EqualTo(beforePair + "…"));
    }
}
