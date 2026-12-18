using Content.Arcane.Shared.NoticeBoard;
using Content.Client.Storage;
using Content.Shared.Popups;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.NoticeBoard;

[UsedImplicitly]
public sealed class NoticeBoardBoundUserInterface(EntityUid owner, Enum uiKey) : StorageBoundUserInterface(owner, uiKey)
{
    private NoticeBoardWindow? _window;

    protected override void OpenStorageWindow()
    {
        _window = this.CreateWindow<NoticeBoardWindow>();
        _window.ReadRequested += item => SendMessage(new NoticeBoardReadMessage(item));
        _window.TakeRequested += item => SendMessage(new NoticeBoardTakeMessage(item));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NoticeBoardHandsFullMessage)
            EntMan.System<SharedPopupSystem>().PopupEntity(Loc.GetString("arcane-notice-board-hands-full"), Owner);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is NoticeBoardState board)
            _window?.SetEntries(board.Entries);
    }
}
