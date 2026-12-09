// <copyright file="AppSessionTests.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using CipherBank_app.Custody;
using CipherBank_app.Models;
using CipherBank_app.Persist;
using CipherBank_app.Session;
using CipherBank_app.Tests.Persist;
using CipherBank_app.V1;
using CipherBank_app.Wallets;
using FluentAssertions;
using Moq;
using Xunit;

namespace CipherBank_app.Tests.Session;

/// <summary>
/// AppSession unit coverage for finish-setup, idle lock, unlock bootstrap, and failed-session rollback.
/// Serialized via <see cref="AppSessionTestSerialGate"/>.
/// </summary>
[Collection(nameof(AppSessionTests))]
public class AppSessionTests
{
    [Fact]
    public async Task FinishSetup_UnlocksSeedsWalletsAndSession()
    {
        MemStore store = new();
        PinService pin = new(store);
        CustodyService custody = new(store, pin);
        FakeWallets wallets = new();
        InMemoryProductSessionStore productSessions = new();
        AppSession session = CreateSession(custody, wallets, productSessions: productSessions);

        string mnemonic = MnemonicHelper.Generate();
        await session.FinishCustodySetupAsync(mnemonic, "123456");

        session.IsUnlocked.Should().BeTrue();
        session.HasWallet.Should().BeTrue();
        session.AccessToken.Should().NotBeNullOrEmpty();
        (await productSessions.GetAsync()).Should().NotBeNull();
        wallets.Rows.Should().Contain(r => r.Symbol == "BTC");
        wallets.Rows.Should().Contain(r => r.Symbol == "ETH");
    }

    [Fact]
    public async Task IdleLock_LocksAfterTimeout()
    {
        MemStore store = new();
        PinService pin = new(store);
        CustodyService custody = new(store, pin);
        AppSession session = CreateSession(custody, new FakeWallets());
        await session.FinishCustodySetupAsync(MnemonicHelper.Generate(), "123456");
        session.IdleMs = 1;
        await Task.Delay(20);
        session.CheckIdleAndMaybeLock().Should().BeTrue();
        session.IsUnlocked.Should().BeFalse();
    }

    [Fact]
    public async Task Unlock_PullsBootstrapRecipients_WithoutTouchingCustodySeal()
    {
        MemStore store = new();
        PinService pin = new(store);
        CustodyService custody = new(store, pin);
        MemRecipients recipients = new();
        FakePrefs prefs = new();
        AppSession session = CreateSession(custody, new FakeWallets(), prefs, recipients);
        await session.FinishCustodySetupAsync(MnemonicHelper.Generate(), "123456");
        session.Lock();

        (await session.UnlockAsync("123456")).Should().BeTrue();
        recipients.Rows.Should().Contain(r => r.Name == "Maya Chen");
        recipients.Rows.Should().Contain(r => r.RoutingMask == AchRecipientValidation.MaskRouting("021000021")
            || r.Routing == "021000021");
        custody.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Unlock_WhenCreateSessionFails_RelocksCustody()
    {
        MemStore store = new();
        PinService pin = new(store);
        CustodyService custody = new(store, pin);
        InMemoryProductSessionStore productSessions = new();
        AppSession okSession = CreateSession(custody, new FakeWallets(), productSessions: productSessions);
        await okSession.FinishCustodySetupAsync(MnemonicHelper.Generate(), "123456");
        okSession.Lock();

        AppSession failing = CreateSession(
            custody,
            new FakeWallets(),
            api: CreateFailingApi(new InvalidOperationException("offline")),
            productSessions: productSessions);
        (await failing.UnlockAsync("123456")).Should().BeFalse();
        custody.IsUnlocked.Should().BeFalse();
        failing.AccessToken.Should().BeNull();
        (await productSessions.GetAsync()).Should().BeNull();
    }

    [Fact]
    public async Task Unlock_WhenCreateSessionThrowsHttpRequestException_RelocksCustody()
    {
        MemStore store = new();
        PinService pin = new(store);
        CustodyService custody = new(store, pin);
        InMemoryProductSessionStore productSessions = new();
        AppSession okSession = CreateSession(custody, new FakeWallets(), productSessions: productSessions);
        await okSession.FinishCustodySetupAsync(MnemonicHelper.Generate(), "123456");
        okSession.Lock();

        AppSession failing = CreateSession(
            custody,
            new FakeWallets(),
            api: CreateFailingApi(new HttpRequestException("offline")),
            productSessions: productSessions);
        (await failing.UnlockAsync("123456")).Should().BeFalse();
        custody.IsUnlocked.Should().BeFalse();
        failing.AccessToken.Should().BeNull();
        (await productSessions.GetAsync()).Should().BeNull();
    }

    private static AppSession CreateSession(
        ICustodyService custody,
        FakeWallets wallets,
        FakePrefs? prefs = null,
        MemRecipients? recipients = null,
        IProductClient? api = null,
        InMemoryProductSessionStore? productSessions = null)
    {
        prefs ??= new FakePrefs();
        recipients ??= new MemRecipients();
        api ??= new InMemoryProductClient();
        productSessions ??= new InMemoryProductSessionStore();
        InMemoryStreamService stream = new();
        StreamHub hub = new(stream);
        PrefsSyncService prefsSync = new(prefs, api);
        AccountBootstrapService bootstrap = new(api, prefs, new MemBootstrapStateStore(prefs, recipients));
        ProductSessionCoordinator productSession = new(
            api,
            stream,
            hub,
            prefs,
            prefsSync,
            bootstrap,
            productSessions);
        return new(
            custody,
            productSession,
            new LocalWalletSeeder(wallets),
            prefs,
            TimeProvider.System);
    }

    private static IProductClient CreateFailingApi(Exception exception)
    {
        Mock<IProductClient> api = new(MockBehavior.Strict);
        api.Setup(value => value.CreateSessionAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.FromException<SessionDto>(exception));
        return api.Object;
    }

    private sealed class MemStore : ISecureStore
    {
        private readonly Dictionary<string, string> _data = [];

        public Task SetAsync(string key, string value)
        {
            _data[key] = value;
            return Task.CompletedTask;
        }

        public Task<string?> GetAsync(string key)
            => Task.FromResult(_data.TryGetValue(key, out string? v) ? v : null);

        public Task RemoveAsync(string key)
        {
            _data.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeWallets : IWalletRepository
    {
        public List<LocalWalletDescriptor> Rows { get; } = [];

        public Task<IReadOnlyList<LocalWalletDescriptor>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LocalWalletDescriptor>>(Rows);

        public Task UpsertAsync(LocalWalletDescriptor row, CancellationToken ct = default)
        {
            Rows.RemoveAll(r => r.Id == row.Id);
            Rows.Add(row);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string id, CancellationToken ct = default)
        {
            Rows.RemoveAll(r => r.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class FakePrefs : IPrefsStore
    {
        public UserPrefs Current { get; set; } = new(TestPreferenceDefaults.Value) { LockIdleSeconds = 1 };

        public Task<UserPrefs> LoadAsync(CancellationToken ct = default) => Task.FromResult(Current);

        public Task SaveAsync(UserPrefs prefs, CancellationToken ct = default)
        {
            Current = prefs;
            return Task.CompletedTask;
        }
    }

    private sealed class MemRecipients : IRecipientRepository
    {
        public List<AchRecipientRow> Rows { get; } = [];

        public Task<IReadOnlyList<AchRecipientRow>> ListAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<AchRecipientRow>>(Rows);

        public Task UpsertAsync(AchRecipientRow row, CancellationToken ct = default)
        {
            Rows.RemoveAll(r => r.Id == row.Id);
            Rows.Add(row);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string id, CancellationToken ct = default)
        {
            Rows.RemoveAll(r => r.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemBootstrapStateStore(FakePrefs prefs, MemRecipients recipients) : IAccountBootstrapStateStore
    {
        public Task CommitAsync(UserPrefs mergedPrefs, IReadOnlyList<AchRecipientRow> rows, CancellationToken ct)
        {
            prefs.Current = mergedPrefs;
            foreach (AchRecipientRow row in rows)
            {
                recipients.Rows.RemoveAll(existing => existing.Id == row.Id);
                recipients.Rows.Add(row);
            }

            return Task.CompletedTask;
        }
    }
}
