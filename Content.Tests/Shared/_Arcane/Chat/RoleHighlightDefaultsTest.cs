using Content.Arcane.Common.Chat;
using NUnit.Framework;

namespace Content.Tests.Shared._Arcane.Chat;

[TestFixture]
public sealed class RoleHighlightDefaultsTest
{
    [Test]
    public void DefaultsUseCommonKeyAndCommaNormalization()
    {
        Assert.That(RoleHighlightDefaults.GetKey("Head Of Personnel"), Is.EqualTo("highlights-head-of-personnel"));
        Assert.That(RoleHighlightDefaults.Normalize("Captain,  \"Cap\",Bridge,, "), Is.EqualTo("Captain\n\"Cap\"\nBridge"));
    }
}
