namespace WeCan.Api.Features.Live;

/// <summary>One open live connection, with the messages that wait for it.</summary>
/// <remarks>
/// Each connection has its own short line of messages, so a slow phone holds up nobody else, and every phone still
/// hears its messages in order. At most one delivery empties the line at a time.
/// </remarks>
/// <param name="id">The connection.</param>
/// <param name="userId">The account it belongs to.</param>
/// <param name="sessionId">The device session of its token.</param>
/// <param name="abort">Closes it.</param>
internal sealed class LiveConnection(string id, Guid userId, Guid sessionId, Action abort)
{
    /// <summary>The most messages that wait for one phone. One that falls further behind reads everything again.</summary>
    public const int MostWaiting = 100;

    private readonly Lock gate = new();
    private List<LiveMessage> waiting = [];
    private bool isDelivering;

    /// <summary>The connection.</summary>
    public string Id { get; } = id;

    /// <summary>The account it belongs to.</summary>
    public Guid UserId { get; } = userId;

    /// <summary>The device session of its token.</summary>
    public Guid SessionId { get; } = sessionId;

    /// <summary>Closes it.</summary>
    public void Abort() => abort();

    /// <summary>
    /// Puts a message at the end of the line. A message that waits there already is not added twice, because the app
    /// reads the change only after it hears of it.
    /// </summary>
    /// <returns>Whether the caller has to start a delivery, because none is running.</returns>
    public bool Add(LiveMessage message)
    {
        lock (gate)
        {
            if (waiting.Contains(message))
            {
                return false;
            }

            if (waiting.Count >= MostWaiting)
            {
                // One request to read everything stands for all that was missed.
                waiting.Clear();
                message = LiveMessage.Refresh;
            }

            waiting.Add(message);
            return !isDelivering && (isDelivering = true);
        }
    }

    /// <summary>Takes everything that waits. An empty answer ends the delivery, and the next message starts a new one.</summary>
    public IReadOnlyList<LiveMessage> Take()
    {
        lock (gate)
        {
            var taken = waiting;
            waiting = [];
            isDelivering = taken.Count > 0;
            return taken;
        }
    }
}

/// <summary>One message to a phone.</summary>
/// <param name="Name">What the app listens for: changed or refresh.</param>
/// <param name="Change">What changed, or null when the app reads everything again.</param>
internal sealed record LiveMessage(string Name, LiveChange? Change)
{
    /// <summary>Signals may have been missed.</summary>
    public static LiveMessage Refresh { get; } = new(LiveHub.Refresh, Change: null);
}

/// <summary>What the app is told.</summary>
/// <param name="Kind">What changed: conversation, notifications or now. The app ignores a kind it does not know.</param>
/// <param name="Id">The record to read again, or null when the kind says it all.</param>
internal sealed record LiveChange(string Kind, Guid? Id);

/// <summary>The live connections of this server. Other servers keep their own.</summary>
internal sealed class LiveConnections
{
    /// <summary>
    /// The most connections of one account on one server: two for each of its five devices, because a phone that changes
    /// networks connects again before the old connection is noticed as lost.
    /// </summary>
    public const int PerAccount = 10;

    private readonly Lock gate = new();
    private readonly Dictionary<Guid, List<LiveConnection>> byUser = [];
    private readonly Dictionary<string, LiveConnection> byId = [];

    /// <summary>Adds a connection. The account's oldest one is closed when it has too many.</summary>
    public void Add(LiveConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        LiveConnection? oldest = null;
        lock (gate)
        {
            if (!byUser.TryGetValue(connection.UserId, out var own))
            {
                byUser[connection.UserId] = own = [];
            }

            if (own.Count >= PerAccount)
            {
                oldest = own[0];
                own.RemoveAt(0);
                byId.Remove(oldest.Id);
            }

            own.Add(connection);
            byId[connection.Id] = connection;
        }

        oldest?.Abort();
    }

    /// <summary>Forgets a connection that ended.</summary>
    public void Remove(string id)
    {
        lock (gate)
        {
            if (byId.Remove(id, out var connection) && byUser.TryGetValue(connection.UserId, out var own))
            {
                own.Remove(connection);
                if (own.Count == 0)
                {
                    byUser.Remove(connection.UserId);
                }
            }
        }
    }

    /// <summary>Every connection on this server.</summary>
    public IReadOnlyList<LiveConnection> All()
    {
        lock (gate)
        {
            return [.. byId.Values];
        }
    }

    /// <summary>The connections of some people on this server.</summary>
    public IReadOnlyList<LiveConnection> Of(IEnumerable<Guid> people)
    {
        ArgumentNullException.ThrowIfNull(people);
        lock (gate)
        {
            return [.. people.SelectMany(person => byUser.TryGetValue(person, out var own) ? own : [])];
        }
    }
}
