using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WeCan.Api.Features.Live;
using WeCan.Application.Features.Live;
using WeCan.Application.Features.Login.CheckSession;
using WeCan.Application.Features.Login.Sessions;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Passing signals on to many phones, some of them slow. No database and no network takes part.</summary>
public sealed class LiveDeliveryTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task SlowPhonesHoldUpNobodyAsync()
    {
        const int Phones = 1000;
        const int Signals = 30;
        await using var server = new Server();
        var people = Enumerable.Range(0, Phones).Select(i => server.Connect(isSlow: i % 20 == 0)).ToArray();
        await server.StartAsync();

        var time = Stopwatch.StartNew();
        for (var i = 0; i < Signals; i++)
        {
            server.Signal(i, [.. people.Select(person => person.UserId)]);
        }

        var quick = people.Where(person => !person.IsSlow).ToArray();
        await UntilAsync(() => quick.All(person => person.Heard.LastOrDefault() == Name(Signals - 1)));
        // One slow phone alone would have taken 5 seconds for each signal.
        Assert.True(time.Elapsed < TimeSpan.FromSeconds(5), $"It took {time.Elapsed}.");

        // In order, and every signal, because each names something else.
        Assert.All(quick, person => Assert.Equal(["refresh", .. Enumerable.Range(0, Signals).Select(Name)], person.Heard));
        // The slow ones are disconnected. They connect again and read everything.
        await UntilAsync(() => people.All(person => person.IsClosed == person.IsSlow));
        Assert.InRange(server.MostChecksAtOnce, 1, 8);
    }

    [Fact]
    public async Task APhoneThatIsSignedOutIsDisconnectedAndHearsNothingAsync()
    {
        await using var server = new Server();
        var phone = server.Connect();
        await server.StartAsync();
        await UntilAsync(() => phone.Heard.Count == 1);
        server.SignedOut[phone.UserId] = true;
        server.Signal(1, [phone.UserId]);
        await UntilAsync(() => phone.IsClosed);
        Assert.Equal(["refresh"], phone.Heard);
    }

    [Fact]
    public void WhatWaitsAlreadyIsNotAddedTwice()
    {
        var phone = new LiveConnection("1", Guid.NewGuid(), Guid.NewGuid(), () => { });
        var chat = Message(1);
        Assert.True(phone.Add(chat));
        Assert.False(phone.Add(Message(2)));
        Assert.False(phone.Add(chat));
        Assert.Equal([chat, Message(2)], phone.Take());

        // While that is on its way, the same chat changes again, and the app has to hear of it again.
        Assert.False(phone.Add(chat));
        Assert.Equal([chat], phone.Take());
        Assert.Empty(phone.Take());
        Assert.True(phone.Add(chat));
    }

    [Fact]
    public void WhoFallsFarBehindReadsEverythingAgain()
    {
        var phone = new LiveConnection("1", Guid.NewGuid(), Guid.NewGuid(), () => { });
        for (var i = 0; i <= LiveConnection.MostWaiting; i++)
        {
            phone.Add(Message(i));
        }

        phone.Add(Message(0));
        Assert.Equal([LiveMessage.Refresh, Message(0)], phone.Take());
    }

    [Fact]
    public void TypingNeverMakesAPhoneReadEverythingAgain()
    {
        var phone = new LiveConnection("1", Guid.NewGuid(), Guid.NewGuid(), () => { });
        for (var i = 0; i < LiveConnection.MostWaiting; i++)
        {
            phone.Add(Message(i));
        }

        phone.Add(new LiveMessage(LiveHub.Typing, new LiveTyping(Id(1), Id(2), "Asha")));
        Assert.Equal(Enumerable.Range(0, LiveConnection.MostWaiting).Select(Message), phone.Take());
    }

    [Fact]
    public void AllConnectionsOfAnAccountShareTheTurnToType()
    {
        var connections = new LiveConnections();
        var (asha, bikash, now) = (Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        foreach (var (id, person) in new[] { ("phone", asha), ("tablet", asha), ("other", bikash) })
        {
            connections.Add(new LiveConnection(id, person, Guid.NewGuid(), () => { }));
        }

        Assert.Equal("phone", connections.TakeTypingTurn("phone", now)?.Id);
        Assert.Null(connections.TakeTypingTurn("tablet", now + LiveConnections.TypingPause / 2));
        Assert.Equal("other", connections.TakeTypingTurn("other", now)?.Id);
        Assert.Equal("tablet", connections.TakeTypingTurn("tablet", now + LiveConnections.TypingPause)?.Id);
        Assert.Null(connections.TakeTypingTurn("unknown", now));
        connections.Remove("phone");
        Assert.Null(connections.TakeTypingTurn("phone", now.AddHours(1)));
    }

    private static LiveMessage Message(int number) => new(LiveHub.Changed, new LiveChange("conversation", Id(number)));

    private static Guid Id(int number) =>
        Guid.Parse(number.ToString("x32", CultureInfo.InvariantCulture));

    private static string Name(int number) => Id(number).ToString();

    private static async Task UntilAsync(Func<bool> condition)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!condition())
        {
            await Task.Delay(10, patience.Token);
        }
    }

    /// <summary>One connected phone, and what it heard.</summary>
    private sealed class Phone(bool isSlow) : ISingleClientProxy
    {
        private readonly ConcurrentQueue<string> heard = [];

        public Guid UserId { get; } = Guid.NewGuid();

        public bool IsSlow => isSlow;

        public bool IsClosed { get; set; }

        public ConcurrentQueue<string> Heard => heard;

        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
        {
            if (isSlow)
            {
                return Task.Delay(Timeout.Infinite, cancellationToken);
            }

            heard.Enqueue(args is [LiveChange change] ? change.Id.ToString()! : method);
            return Task.CompletedTask;
        }

        public Task<T> InvokeCoreAsync<T>(string method, object?[] args, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>The delivery service with signals, phones and sessions that the test controls.</summary>
    private sealed class Server : ILiveSignals, IHubContext<LiveHub>, IAsyncDisposable
    {
        private readonly LiveConnections connections = new();
        private readonly ConcurrentDictionary<string, Phone> phones = [];
        private readonly TaskCompletionSource<Action<LiveSignal>> listening = new();
        private readonly ServiceProvider services;
        private readonly LiveDeliveryService delivery;
        private int checks;

        public Server()
        {
            Clients = Answer.With<IHubClients>((_, arguments) => phones[(string)arguments[0]!]);
            services = new ServiceCollection().AddSingleton(TimeProvider.System).AddScoped<CheckSessionHandler>()
                .AddSingleton(Answer.With<IDeviceSessions>((_, arguments) => IsLiveAsync((Guid)arguments[1]!)))
                .BuildServiceProvider();
            delivery = new LiveDeliveryService(this, connections, this,
                services.GetRequiredService<IServiceScopeFactory>(), NullLogger<LiveDeliveryService>.Instance);
        }

        public ConcurrentDictionary<Guid, bool> SignedOut { get; } = [];

        public int MostChecksAtOnce { get; private set; }

        public IHubClients Clients { get; }

        public IGroupManager Groups => throw new NotSupportedException();

        public Phone Connect(bool isSlow = false)
        {
            var phone = new Phone(isSlow);
            var id = phone.UserId.ToString();
            phones[id] = phone;
            connections.Add(new LiveConnection(id, phone.UserId, Guid.NewGuid(), () => phone.IsClosed = true));
            return phone;
        }

        public async Task StartAsync()
        {
            await delivery.StartAsync(CancellationToken.None);
            await listening.Task.WaitAsync(Patience);
        }

        public void Signal(int number, Guid[] people) =>
            listening.Task.Result(new LiveSignal("conversation", Id(number), people));

        public Task ListenAsync(Action onListening, Action<LiveSignal> onSignal, CancellationToken cancellationToken)
        {
            onListening();
            listening.SetResult(onSignal);
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await delivery.StopAsync(CancellationToken.None);
            delivery.Dispose();
            await services.DisposeAsync();
        }

        private async Task<bool> IsLiveAsync(Guid userId)
        {
            var now = Interlocked.Increment(ref checks);
            lock (phones)
            {
                MostChecksAtOnce = Math.Max(MostChecksAtOnce, now);
            }

            await Task.Yield();
            Interlocked.Decrement(ref checks);
            return !SignedOut.ContainsKey(userId);
        }
    }

    /// <summary>Stands in for an interface of which a test needs one method.</summary>
    public class Answer : DispatchProxy
    {
        private Func<MethodInfo, object?[], object?> answer = (_, _) => throw new NotSupportedException();

        /// <summary>Creates an object that answers every call in the same way.</summary>
        public static T With<T>(Func<MethodInfo, object?[], object?> answer)
            where T : class
        {
            var proxy = Create<T, Answer>();
            ((Answer)(object)proxy).answer = answer;
            return proxy;
        }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => answer(targetMethod!, args!);
    }
}
