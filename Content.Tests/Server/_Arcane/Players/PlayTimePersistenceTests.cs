#nullable enable
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.CCVar;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;

namespace Content.Tests.Server._Arcane.Players;

[TestFixture, NonParallelizable]
public sealed class PlayTimePersistenceTests
{
    private readonly List<string> _files = new();
    private static readonly NetUserId User = new(new Guid("11111111-1111-4111-8111-111111111111"));
    private const string Tracker = "FixtureUnknownTracker";

    [OneTimeSetUp]
    public void SetUpProvider()
    {
#if USE_SYSTEM_SQLITE
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
#else
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_e_sqlite3());
#endif
    }

    [TearDown]
    public void CleanUp()
    {
        foreach (var file in _files)
            File.Delete(file);
        _files.Clear();
    }

    private string NewFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"arcane-playtime-{Guid.NewGuid()}.db");
        _files.Add(path);
        return path;
    }

    private static DbContextOptions<SqliteServerDbContext> Options(string path, DbTransactionInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False");
        if (interceptor != null)
            builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private static ServerDbSqlite CreateDb(string path, DbTransactionInterceptor? interceptor = null)
    {
        var cfg = new Mock<IConfigurationManager>();
        cfg.Setup(config => config.GetCVar(CCVars.DatabaseSqliteConcurrency)).Returns(1);
        var options = Options(path, interceptor);
        return new ServerDbSqlite(() => options, false, cfg.Object, true,
            new Mock<ISawmill>().Object, new Mock<ISerializationManager>().Object, false);
    }

    private static PlayTimeWrite Contribution(Guid id, long sequence, double seconds, string tracker = Tracker)
    {
        return new PlayTimeWrite(User, tracker, id, PlayTimeWriteKind.Contribution, sequence, TimeSpan.FromSeconds(seconds));
    }

    private static PlayTimeWrite Administration(PlayTimeWriteKind kind, double seconds)
    {
        return new PlayTimeWrite(User, Tracker, Guid.NewGuid(), kind, 0, TimeSpan.FromSeconds(seconds));
    }

    private static async Task AssertTotal(ServerDbBase db, double seconds)
    {
        var times = await db.GetPlayTimes(User.UserId, CancellationToken.None);
        Assert.That(times.Single(time => time.Tracker == Tracker).TimeSpent, Is.EqualTo(TimeSpan.FromSeconds(seconds)));
    }

    [Test]
    public async Task TwoWritersAddIndependentContributionsAndDeduplicateRetries()
    {
        var path = NewFile();
        var first = CreateDb(path);
        var second = CreateDb(path);
        await first.ApplyPlayTimeWrites([Administration(PlayTimeWriteKind.Set, 100)]);
        var oldContribution = Contribution(Guid.NewGuid(), 1, 10);
        var newContribution = Contribution(Guid.NewGuid(), 1, 20);
        await Task.WhenAll(
            Task.Run(() => first.ApplyPlayTimeWrites([oldContribution])),
            Task.Run(() => second.ApplyPlayTimeWrites([newContribution])));
        await AssertTotal(first, 130);
        await first.ApplyPlayTimeWrites([oldContribution]);
        await second.ApplyPlayTimeWrites([newContribution]);
        await AssertTotal(CreateDb(path), 130);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedCommitOrLostAcknowledgementCanRetryTheSamePayload(bool afterCommit)
    {
        var path = NewFile();
        var fault = new CommitFault(afterCommit);
        var db = CreateDb(path, fault);
        await db.ApplyPlayTimeWrites([Administration(PlayTimeWriteKind.Set, 100)]);
        var contribution = Contribution(Guid.NewGuid(), 1, 10);
        fault.Armed = true;
        Assert.ThrowsAsync<IOException>(async () => await db.ApplyPlayTimeWrites([contribution]));
        Assert.That(fault.WasInjected, Is.True);
        await AssertTotal(CreateDb(path), afterCommit ? 110 : 100);
        await db.ApplyPlayTimeWrites([contribution]);
        await AssertTotal(db, 110);
        await using var context = new SqliteServerDbContext(Options(path));
        var receipt = await context.PlayTimeReceipts.SingleAsync(value => value.OperationId == contribution.OperationId);
        Assert.Multiple(() =>
        {
            Assert.That(receipt.Sequence, Is.EqualTo(contribution.Sequence));
            Assert.That(receipt.ValueTicks, Is.EqualTo(contribution.Value.Ticks));
        });
    }

    private sealed class CommitFault(bool afterCommit) : DbTransactionInterceptor
    {
        public bool Armed;
        public bool WasInjected;
        private DbConnection? _connection;

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Armed)
            {
                _connection = transaction.Connection;
                if (!afterCommit)
                {
                    Armed = false;
                    WasInjected = true;
                    throw new IOException("Playtime transaction interrupted before commit.");
                }
            }
            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }

        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            if (Armed && afterCommit)
            {
                Armed = false;
                WasInjected = true;
                _connection?.Close();
                throw new IOException("Playtime connection closed after commit, before acknowledgement.");
            }
            return base.TransactionCommittedAsync(transaction, eventData, cancellationToken);
        }
    }
}
