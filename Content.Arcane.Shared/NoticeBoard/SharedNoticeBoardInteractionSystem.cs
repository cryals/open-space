using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Trauma.Common.Paper;
using Content.Trauma.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Arcane.Shared.NoticeBoard;

public sealed partial class SharedNoticeBoardInteractionSystem : EntitySystem
{
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PaperComponent, BoundUiRangeTargetEvent>(OnPaperUiRangeTarget);
        SubscribeLocalEvent<PaperComponent, PaperMutationAttemptEvent>(OnPaperMutationAttempt);
        SubscribeLocalEvent<PaperComponent, SignAttemptEvent>(OnPaperSignAttempt);
    }

    /// <summary>
    /// Checks whether a sheet is currently attached to a notice board, not just displayed in one.
    /// </summary>
    public bool IsPinned(EntityUid paper)
        => _storage.TryGetContainingStorage(paper, out var storage) && HasComp<NoticeBoardComponent>(storage.Value.Owner);

    /// <summary>
    /// Applies the viewer's reading restrictions and the paper's vision requirement to its preview.
    /// </summary>
    public bool CanShowPreview(EntityUid? viewer, EntityUid paper)
        => viewer is { } actor && !HasComp<BlockReadingComponent>(actor) &&
            (!HasComp<ActivatableUIRequiresVisionComponent>(paper) ||
                !TryComp<BlindableComponent>(actor, out var eyes) || !eyes.IsBlind);

    private void OnPaperMutationAttempt(Entity<PaperComponent> paper, ref PaperMutationAttemptEvent args)
    {
        if (IsPinned(paper))
            args.Cancelled = true;
    }

    private void OnPaperSignAttempt(Entity<PaperComponent> paper, ref SignAttemptEvent args)
    {
        if (IsPinned(paper))
            args.Cancelled = true;
    }

    private void OnPaperUiRangeTarget(Entity<PaperComponent> paper, ref BoundUiRangeTargetEvent args)
    {
        if (args.RangeTarget != null || args.UiKey is not PaperUiKey.Key ||
            !_storage.TryGetContainingStorage(paper, out var storage) ||
            !HasComp<NoticeBoardComponent>(storage.Value.Owner) ||
            !_ui.IsUiOpen(storage.Value.Owner, StorageComponent.StorageUiKey.Key, args.Actor))
            return;

        // The paper has no wall-mount exemption of its own. Use the board's range and access rules for this UI only.
        args.RangeTarget = storage.Value.Owner;
    }
}
