using Content.OpenSpace.Shared.CrewPoll;
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using JetBrains.Annotations;

namespace Content.OpenSpace.Client.CrewPoll;

[UsedImplicitly]
public sealed partial class CrewPollUi : UIFragment
{
    private BoundUserInterface? _ui;
    private CrewPollUiFragment? _fragment;

    /// <inheritdoc />
    public override Control GetUIFragmentRoot() => _fragment!;

    /// <inheritdoc />
    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (_fragment is { Disposed: false } && ReferenceEquals(_ui, userInterface))
            return;

        _ui = userInterface;
        _fragment = new CrewPollUiFragment();
        _fragment.OnSubmit += message => userInterface.SendMessage(new CartridgeUiMessage(message));
    }

    /// <inheritdoc />
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is CrewPollUiState poll && _fragment is { Disposed: false })
            _fragment.UpdateState(poll);
    }
}
