using Content.Arcane.Shared.Rings;
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using JetBrains.Annotations;

namespace Content.Arcane.Client.Rings;

/// <summary>
/// Adapts the Rings screen to the active PDA shell. Only server-supplied rows can be edited.
/// </summary>
[UsedImplicitly]
public sealed partial class RingsUi : UIFragment
{
    private BoundUserInterface? _shell;
    private RingsScreen? _screen;

    /// <inheritdoc />
    public override Control GetUIFragmentRoot() => _screen!;

    /// <inheritdoc />
    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (_screen is { Disposed: false } && ReferenceEquals(_shell, userInterface))
            return;

        _shell = userInterface;
        _screen = new RingsScreen(command => userInterface.SendMessage(new CartridgeUiMessage(command)));
    }

    /// <inheritdoc />
    public override void UpdateState(BoundUserInterfaceState state) { }

    /// <inheritdoc />
    public override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is RingsSnapshotMessage rings)
            _screen?.Display(rings);
    }
}
