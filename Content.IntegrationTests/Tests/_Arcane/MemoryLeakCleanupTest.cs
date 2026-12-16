#nullable enable
using System.Runtime.CompilerServices;
using Content.Client.Administration.UI.Bwoink;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Cargo.UI;
using Content.Client.Cooldown;
using Content.Client.UserInterface.Controls;
using Content.Client.Viewport;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._Arcane;

/// <summary>
/// Verifies that UI controls release configuration, manager, and shader resources on tree exit so they can be collected.
/// </summary>
[NonParallelizable]
public sealed class MemoryLeakCleanupTest : GameTest
{
    [Test]
    public async Task ViewportAndMenusAreCollectibleAfterExitingUiTree()
    {
        WeakReference? scalingViewportRef = null;
        WeakReference? mainViewportRef = null;
        WeakReference? fundingMenuRef = null;
        WeakReference? bwoinkControlRef = null;
        WeakReference? playerListControlRef = null;
        WeakReference? cooldownGraphicRef = null;

        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            (scalingViewportRef, mainViewportRef, fundingMenuRef, bwoinkControlRef, playerListControlRef, cooldownGraphicRef) =
                MountAndUnmountControls(ui);
        });

        // Drain UI layout/style queues so detached controls are no longer referenced by UserInterfaceManager.
        await Pair.RunTicksSync(2);

        // Trigger subscribed client CVars after unmount to verify detached controls neither execute nor stay rooted.
        await Client.WaitAssertion(() =>
        {
            var cfg = Client.ResolveDependency<IConfigurationManager>();

            var sharpness = cfg.GetCVar(CCVars.ViewportSharpnessStrength);
            cfg.SetCVar(CCVars.ViewportSharpnessStrength, sharpness == 0 ? 1 : 0);
            cfg.SetCVar(CCVars.ViewportSharpnessStrength, sharpness);

            var filterMode = cfg.GetCVar(CCVars.ViewportScalingFilterMode);
            cfg.SetCVar(CCVars.ViewportScalingFilterMode, filterMode == "nearest" ? "bilinear" : "nearest");
            cfg.SetCVar(CCVars.ViewportScalingFilterMode, filterMode);
        });

        await Server.WaitAssertion(() =>
        {
            var cfg = Server.ResolveDependency<IConfigurationManager>();
            var threshold = cfg.GetCVar(CCVars.NewPlayerThreshold);
            cfg.SetCVar(CCVars.NewPlayerThreshold, threshold + 1);
            cfg.SetCVar(CCVars.NewPlayerThreshold, threshold);
        });

        await Pair.RunTicksSync(2);

        // Finalization can release another object; collect it after the finalizers have run.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.Multiple(() =>
        {
            Assert.That(scalingViewportRef!.IsAlive, Is.False, "ScalingViewport remained rooted after exiting the UI tree.");
            Assert.That(mainViewportRef!.IsAlive, Is.False, "MainViewport remained rooted after exiting the UI tree.");
            Assert.That(fundingMenuRef!.IsAlive, Is.False, "FundingAllocationMenu remained rooted after exiting the UI tree.");
            Assert.That(bwoinkControlRef!.IsAlive, Is.False, "BwoinkControl remained rooted after exiting the UI tree.");
            Assert.That(playerListControlRef!.IsAlive, Is.False, "PlayerListControl remained rooted after exiting the UI tree.");
            Assert.That(cooldownGraphicRef!.IsAlive, Is.False, "CooldownGraphic remained rooted after exiting the UI tree.");
        });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference, WeakReference, WeakReference, WeakReference, WeakReference, WeakReference) MountAndUnmountControls(
        IUserInterfaceManager ui)
    {
        var scaling = new ScalingViewport();
        var main = new MainViewport();
        var funding = new FundingAllocationMenu();
        var bwoink = new BwoinkControl();
        var playerList = new PlayerListControl();
        var cooldown = new CooldownGraphic();

        ui.RootControl.AddChild(scaling);
        ui.RootControl.AddChild(main);
        ui.RootControl.AddChild(funding);
        ui.RootControl.AddChild(bwoink);
        ui.RootControl.AddChild(playerList);
        ui.RootControl.AddChild(cooldown);

        ui.RootControl.RemoveChild(scaling);
        ui.RootControl.RemoveChild(main);
        ui.RootControl.RemoveChild(funding);
        ui.RootControl.RemoveChild(bwoink);
        ui.RootControl.RemoveChild(playerList);
        ui.RootControl.RemoveChild(cooldown);

        return (
            new WeakReference(scaling),
            new WeakReference(main),
            new WeakReference(funding),
            new WeakReference(bwoink),
            new WeakReference(playerList),
            new WeakReference(cooldown)
        );
    }
}
