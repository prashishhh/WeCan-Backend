namespace WeCan.Api.Features.Live;

/// <summary>One open live connection.</summary>
/// <param name="Id">The connection.</param>
/// <param name="UserId">The account it belongs to.</param>
/// <param name="SessionId">The device session of its token.</param>
/// <param name="Abort">Closes it.</param>
internal sealed record LiveConnection(string Id, Guid UserId, Guid SessionId, Action Abort);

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
