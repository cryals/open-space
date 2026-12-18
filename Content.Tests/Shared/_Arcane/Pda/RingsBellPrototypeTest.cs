using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using YamlDotNet.RepresentationModel;

namespace Content.Tests.Shared._Arcane.Pda;

[TestFixture]
public sealed class RingsBellPrototypeTest
{
    [Test]
    public void OnlyTheCompletedDeskBellHasRingsCapability()
    {
        var prototypes = ReadEntities("BaseItem").Concat(ReadEntities("DeskBell"))
            .ToDictionary(entity => ((YamlScalarNode) entity.Children[new YamlScalarNode("id")]).Value!);

        bool HasRingsBell(string id)
        {
            var entity = prototypes[id];
            if (entity.Children.TryGetValue(new YamlScalarNode("components"), out var components) &&
                ((YamlSequenceNode) components).Children.Cast<YamlMappingNode>()
                    .Any(component => ((YamlScalarNode) component.Children[new YamlScalarNode("type")]).Value == "RingsBell"))
                return true;

            if (!entity.Children.TryGetValue(new YamlScalarNode("parent"), out var parent))
                return false;

            return parent is YamlSequenceNode parents
                ? parents.Children.Cast<YamlScalarNode>().Any(node => HasRingsBell(node.Value!))
                : HasRingsBell(((YamlScalarNode) parent).Value!);
        }

        Assert.Multiple(() =>
        {
            Assert.That(HasRingsBell("BaseDeskBell"), Is.False, "Shared bell base");
            Assert.That(HasRingsBell("EmptyDeskBell"), Is.False, "Unfinished bell");
            Assert.That(HasRingsBell("DeskHorn"), Is.False, "Desk horn");
            Assert.That(HasRingsBell("DeskBuzzer"), Is.False, "Desk buzzer");
            Assert.That(HasRingsBell("DeskBell"), Is.True, "Completed bell");
        });
    }

    private static IEnumerable<YamlMappingNode> ReadEntities(string asset)
    {
        using var resource = typeof(RingsBellPrototypeTest).Assembly.GetManifestResourceStream($"RingsPrototypes.{asset}.yml")
            ?? throw new InvalidOperationException($"Missing embedded Rings prototype resource: {asset}");
        using var reader = new StreamReader(resource);
        var yaml = new YamlStream();
        yaml.Load(reader);
        return ((YamlSequenceNode) yaml.Documents.Single().RootNode).Children.Cast<YamlMappingNode>();
    }
}
