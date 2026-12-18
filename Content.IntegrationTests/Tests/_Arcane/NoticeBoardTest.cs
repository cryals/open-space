using System.Linq;
using System.Numerics;
using Content.Arcane.Client.NoticeBoard;
using Content.Arcane.Client.Paper;
using Content.Arcane.Server.Paper;
using Content.Arcane.Shared.NoticeBoard;
using Content.Arcane.Shared.Paper;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Examine;
using Content.Shared.Destructible;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Trauma.Shared.Paper;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class NoticeBoardTest : InteractionTest
{
    private const StorageComponent.StorageUiKey BoardKey = StorageComponent.StorageUiKey.Key;

    [Test]
    public async Task NoticeCanBeReadAndTakenOnARealWall()
    {
        await Spawn("WallSolid");
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Interact();
        await Activate();
        await Pair.RunUntilSynced();

        Assert.That(TryGetBui(BoardKey, out _, board), Is.True);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board))
            .Container.Contains(SEntMan.GetEntity(notice)), Is.True));

        // A sight-only obstacle must still block examine, even when the board is within reach.
        await Server.WaitPost(() =>
        {
            var obstruction = SEntMan.SpawnAttachedTo(null, SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(0.5f, 0)));
            var occluder = SEntMan.EnsureComponent<OccluderComponent>(obstruction);
            SEntMan.System<OccluderSystem>().SetPolygon(obstruction,
                [new(-0.15f, 0.15f), new(0.15f, 0.15f), new(0.15f, -0.15f), new(-0.15f, -0.15f)], occluder);
        });
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var original = SEntMan.GetEntity(notice);
            var paperCoordinates = SEntMan.GetComponent<TransformComponent>(original).Coordinates;
            var examine = SEntMan.System<ExamineSystem>();
            Assert.That(examine.InRangeUnOccluded(SPlayer, paperCoordinates), Is.False, "The fixture must visually block the paper.");
            Assert.That(examine.InRangeUnOccluded(SPlayer, original), Is.False, "Examine must not borrow the board's UI reach.");
        });
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);
        await CloseBui(BoardKey, board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);

        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        await Server.WaitAssertion(() =>
        {
            var original = SEntMan.GetEntity(notice);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(original), Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task BoardStateExpiresOnlyWhenLastReaderCloses(bool clientClosesFirst)
    {
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Interact();
        await Activate();
        await AssertBoardState(notice);

        var other = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
            Assert.That(SUiSys.TryOpenUi(ToServer(board), BoardKey, ToServer(other)), Is.True));

        await CloseReader(clientClosesFirst);
        await AssertBoardState(notice, clientClosed: clientClosesFirst);
        await Server.WaitAssertion(() =>
        {
            var uid = ToServer(board);
            Assert.That(SUiSys.IsUiOpen(uid, BoardKey, ToServer(other)), Is.EqualTo(clientClosesFirst));
            Assert.That(SUiSys.IsUiOpen(uid, BoardKey, SPlayer), Is.EqualTo(!clientClosesFirst));
        });

        await CloseReader(!clientClosesFirst);
        await AssertBoardState(null);
        await Delete(other);

        await Delete(notice);
        var replacement = await PlaceInHands("PaperOffice");
        await Interact();
        await AssertBoardState(null);

        await Activate();
        await AssertBoardState(replacement);
        Assert.That(TryGetBui(BoardKey, out _, board), Is.True);
        await CloseBui(BoardKey, board);

        async Task CloseReader(bool client)
        {
            if (client)
                await CloseBui(BoardKey, board);
            else
                await Server.WaitPost(() => SUiSys.CloseUi(ToServer(board), BoardKey, ToServer(other)));
        }

        async Task AssertBoardState(NetEntity? expected, bool clientClosed = false)
        {
            await Pair.RunUntilSynced();
            // The state is shared, but the client only receives its own actor membership.
            await Server.WaitAssertion(() => Check(SUiSys, ToServer(board), expected.HasValue));
            await Client.WaitAssertion(() => Check(CUiSys, ToClient(board), expected.HasValue && !clientClosed));

            void Check(SharedUserInterfaceSystem ui, EntityUid uid, bool open)
            {
                Assert.That(ui.IsUiOpen(uid, BoardKey), Is.EqualTo(open));
                Assert.That(ui.TryGetUiState<NoticeBoardState>(uid, BoardKey, out var state), Is.EqualTo(expected.HasValue));
                if (expected is { } item)
                    Assert.That(state!.Entries.Single().Item, Is.EqualTo(item));
            }
        }
    }

    [Test]
    public async Task PinnedOriginalOpensInNativePaperWindowAndCanBeTaken()
    {
        const string text = "[bold]Shift notice[/bold]\nSigned by Urist.";
        var board = await SpawnTarget("NoticeBoard");
        await Activate();
        await Pair.RunUntilSynced();
        await AssertBoardEntries();

        var notice = await PlaceInHands("PaperOffice");
        var outside = await Spawn("PaperOffice");
        var stamp = new StampDisplayInfo { StampedName = "Shift supervisor", StampedColor = Color.Red };
        await Server.WaitPost(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            var paper = SEntMan.GetComponent<PaperComponent>(uid);
            var system = SEntMan.System<PaperSystem>();
            system.SetContent(uid, text);
            system.TryStamp((uid, paper), stamp, "paper_stamp-generic");
        });
        await Interact();
        await Pair.RunUntilSynced();

        Assert.That(TryGetBui(BoardKey, out var boardBui, board), Is.True);
        Assert.That(boardBui, Is.TypeOf<NoticeBoardBoundUserInterface>());
        await AssertBoardEntries(notice);
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
            Assert.That(state!.Entries.Single().PrototypeId, Is.EqualTo("PaperOffice"));
            Assert.That(state.Entries.Single().LiteralName, Is.Null);
        });

        const string customName = "Shift schedule";
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(SEntMan.GetEntity(notice), customName));
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
            Assert.That(state!.Entries.Single().LiteralName, Is.EqualTo(customName));
        });

        await SendBui(BoardKey, new NoticeBoardReadMessage(outside), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, outside, shouldSucceed: false), Is.False);
        await SendBui(BoardKey, new NoticeBoardTakeMessage(outside), board);
        await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null));

        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out var paperBui, notice), Is.True);
        Assert.That(paperBui, Is.TypeOf<ArcanePaperBoundUserInterface>());
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(uid), Is.True);
            Assert.That(SUiSys.TryGetUiState<PaperBoundUserInterfaceState>(uid, PaperUiKey.Key, out var paper), Is.True);
            Assert.That(paper!.Mode, Is.EqualTo(PaperAction.Read));
            Assert.That(paper.Text, Is.EqualTo(text));
            Assert.That(paper.StampedBy, Is.EqualTo(new[] { stamp }));
        });

        // A freestanding board must close the original even though the paper would still pass a range check.
        await CloseBui(BoardKey, board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);

        // A failed attempt with no empty hand must leave the original on the board.
        await PlaceInHands("PaperOffice");
        await Server.WaitAssertion(() => Assert.That(HandSys.TryGetEmptyHand(SPlayer, out _), Is.False));
        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        await AssertBoardEntries(notice);
        await DeleteHeldEntity();

        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False, "A removed notice is not reachable through its old board.");
        await Server.WaitAssertion(() =>
        {
            var original = SEntMan.GetEntity(notice);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(original), Is.False);
            var paper = SEntMan.GetComponent<PaperComponent>(original);
            Assert.That(paper.Content, Is.EqualTo(text));
            Assert.That(paper.StampedBy, Is.EqualTo(new[] { stamp }));
            Assert.That(paper.StampState, Is.EqualTo("paper_stamp-generic"));
        });
        await AssertBoardEntries();
        await CloseBui(BoardKey, board);

        async Task AssertBoardEntries(params NetEntity[] expected)
        {
            await Client.WaitAssertion(() =>
            {
                var ui = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
                Assert.That(state!.Entries.Select(entry => entry.Item), Is.EqualTo(expected));
            });
        }
    }

    [Test]
    public async Task DestroyingBoardReleasesStampedOriginal()
    {
        const string text = "Shift schedule";
        const string stampState = "paper_stamp-generic";
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        var original = ToServer(notice);
        var target = ToServer(board);
        var stamp = new StampDisplayInfo { StampedName = "Supervisor", StampedColor = Color.Red };
        await Server.WaitAssertion(() =>
        {
            var paper = SEntMan.GetComponent<PaperComponent>(original);
            var system = SEntMan.System<PaperSystem>();
            system.SetContent(original, text);
            Assert.That(system.TryStamp((original, paper), stamp, stampState), Is.True);
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedNoticeBoardInteractionSystem>().IsPinned(original), Is.True);
            Assert.That(SEntMan.System<SharedDestructibleSystem>().DestroyEntity(target), Is.True);
        });

        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(target), Is.False);
            Assert.That(ToServer(notice), Is.EqualTo(original));
            Assert.That(SEntMan.System<SharedNoticeBoardInteractionSystem>().IsPinned(original), Is.False);
            var paper = SEntMan.GetComponent<PaperComponent>(original);
            Assert.That(paper.Content, Is.EqualTo(text));
            Assert.That(paper.StampedBy, Is.EqualTo(new[] { stamp }));
            Assert.That(paper.StampState, Is.EqualTo(stampState));
        });
    }

    [Test]
    public async Task PinnedOriginalIsReadOnlyUntilTakenDown()
    {
        const string text = "Warehouse schedule: [form]";
        await Spawn("WallSolid");
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Server.WaitPost(() => SEntMan.System<PaperSystem>().SetContent(SEntMan.GetEntity(notice), text));
        await Interact();
        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);

        var pen = await PlaceInHands("Pen");
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            var paper = SEntMan.GetComponent<PaperComponent>(uid);
            Assert.That(SEntMan.System<PaperFieldSystem>().TryFill((uid, paper), SPlayer,
                PaperFieldKind.Form, 0, "Monday", text), Is.False);
            Assert.That(SEntMan.System<SignatureSystem>().TrySignPaper((uid, paper), SPlayer,
                SEntMan.GetEntity(pen)), Is.False);
            var stamp = new StampDisplayInfo { StampedName = "Supervisor", StampedColor = Color.Red };
            Assert.That(SEntMan.System<PaperSystem>().TryStamp((uid, paper), stamp, "paper_stamp-generic", SPlayer), Is.False);
            Assert.That(paper.Content, Is.EqualTo(text));
            Assert.That(paper.StampedBy, Is.Empty);
        });

        await DeleteHeldEntity();
        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await Drop();
        await PlaceInHands("Pen");
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            var paper = SEntMan.GetComponent<PaperComponent>(uid);
            Assert.That(SEntMan.System<PaperFieldSystem>().TryFill((uid, paper), SPlayer,
                PaperFieldKind.Form, 0, "Monday", text), Is.True);
            Assert.That(paper.Content, Is.EqualTo("Warehouse schedule: Monday"));
        });
    }

    [Test]
    public async Task ReadingRestrictionUpdatesOpenBoardWithoutChangingPinnedPaper()
    {
        const string text = "Shift meeting in the main hall.";
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Server.WaitPost(() => SEntMan.System<PaperSystem>().SetContent(ToServer(notice), text));
        await Interact();
        await Activate();
        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(BoardKey, out var boardBui, board), Is.True);
        await AssertPreview(true);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);

        await Server.WaitPost(() => SEntMan.EnsureComponent<BlockReadingComponent>(SPlayer));
        await Pair.RunUntilSynced();
        await AssertPreview(false);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(ToServer(notice), PaperUiKey.Key, SPlayer), Is.False));
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);

        await Server.WaitPost(() => SEntMan.RemoveComponent<BlockReadingComponent>(SPlayer));
        await Pair.RunUntilSynced();
        await AssertPreview(true);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);
        await CloseBui(BoardKey, board);

        async Task AssertPreview(bool allowed)
        {
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.GetComponent<PaperComponent>(ToServer(notice)).Content, Is.EqualTo(text)));
            await Client.WaitAssertion(() =>
            {
                Assert.That(TryGetBui(BoardKey, out var current, board), Is.True);
                Assert.That(current, Is.SameAs(boardBui));
                Assert.That(CEntMan.GetComponent<PaperComponent>(ToClient(notice)).Content, Is.EqualTo(text));
                Assert.That(CEntMan.System<SharedNoticeBoardInteractionSystem>().CanShowPreview(CPlayer, ToClient(notice)),
                    Is.EqualTo(allowed));
            });
        }
    }

    [Test]
    public async Task PreviewFollowsViewerSightWithoutChangingPinnedPaper()
    {
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Interact();
        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);
        await AssertPreviewAllowed(true);

        await Server.WaitPost(() =>
        {
            var eyes = SEntMan.EnsureComponent<BlindableComponent>(SPlayer);
            SEntMan.System<BlindableSystem>().AdjustEyeDamage((SPlayer, eyes), eyes.MaxDamage);
        });
        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(BoardKey, out _, board), Is.True);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await AssertPreviewAllowed(false);

        await Server.WaitPost(() =>
        {
            var eyes = SEntMan.GetComponent<BlindableComponent>(SPlayer);
            SEntMan.System<BlindableSystem>().AdjustEyeDamage((SPlayer, eyes), -eyes.MaxDamage);
        });
        await Pair.RunUntilSynced();
        await AssertPreviewAllowed(true);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);

        Task AssertPreviewAllowed(bool expected) => Client.WaitAssertion(() =>
        {
            var interaction = CEntMan.System<SharedNoticeBoardInteractionSystem>();
            Assert.That(interaction.CanShowPreview(CPlayer, CEntMan.GetEntity(notice)), Is.EqualTo(expected));
        });
    }
}
