using System.Reflection;
using Content.Trauma.Common.CollectiveMind;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Tests.Shared._Arcane;

[TestFixture]
public sealed class CollectiveMindWorldIsolationTest : ContentUnitTest
{
    private const string Channel = "WorldIsolationTest";

    protected override Assembly[] GetContentAssemblies()
        => [.. base.GetContentAssemblies(), typeof(CollectiveMindPrototype).Assembly];

    [Test]
    public void AssignsIndependentNumbersInSeparateSystems()
    {
        IoCManager.Resolve<ISerializationManager>().Initialize();
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        prototypes.Initialize();
        prototypes.LoadString($"""
            - type: collectiveMind
              id: {Channel}
            """);
        prototypes.ResolveResults();

        var factory = IoCManager.Resolve<IDynamicTypeFactory>();
        var first = factory.CreateInstance<CollectiveMindUpdateSystem>();
        var second = factory.CreateInstance<CollectiveMindUpdateSystem>();

        Assert.That(JoinChannel(first), Is.EqualTo(1));
        Assert.That(JoinChannel(first), Is.EqualTo(2));
        Assert.That(JoinChannel(second), Is.EqualTo(1));
        Assert.That(JoinChannel(first), Is.EqualTo(3));
    }

    private static int JoinChannel(CollectiveMindUpdateSystem system)
    {
        var collective = new CollectiveMindComponent();
        collective.Channels.Add(Channel);
        system.UpdateCollectiveMind(EntityUid.Invalid, collective);
        return collective.Minds[Channel];
    }
}
