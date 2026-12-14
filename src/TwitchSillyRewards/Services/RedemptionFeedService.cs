using System.Globalization;
using System.Text.Json;
using TwitchSillyRewards.Models;

namespace TwitchSillyRewards.Services;

public sealed class RedemptionFeedItem
{
    public string Id { get; init; } = string.Empty;
    public string RewardId { get; init; } = string.Empty;
    public string RewardTitle { get; init; } = string.Empty;
    public int Cost { get; init; }
    public string ViewerName { get; init; } = string.Empty;
    public string ViewerLogin { get; init; } = string.Empty;
    public string UserInput { get; init; } = string.Empty;
    public string RedeemedAt { get; init; } = string.Empty;
}

/// <summary>
/// Thread-safe bounded ring buffer capturing all incoming Channel Point redemptions
/// regardless of whether they match a built-in effect or whether effects are enabled.
/// </summary>
public sealed class RedemptionFeedService
{
    public const int DefaultCapacity = 150;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly int _capacity;
    private readonly object _sync = new();
    private readonly Queue<RedemptionFeedItem> _items = new();

    public RedemptionFeedService(int capacity = DefaultCapacity)
    {
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
        }

        _capacity = capacity;
    }

    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _items.Count;
            }
        }
    }

    public void Record(RedemptionEventArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var item = new RedemptionFeedItem
        {
            Id = string.IsNullOrWhiteSpace(args.RedemptionId) ? Guid.NewGuid().ToString("N") : args.RedemptionId,
            RewardId = args.RewardId ?? string.Empty,
            RewardTitle = args.RewardTitle ?? string.Empty,
            Cost = args.RewardCost,
            ViewerName = args.ViewerName ?? string.Empty,
            ViewerLogin = args.ViewerLogin ?? string.Empty,
            UserInput = args.RawUserInput ?? string.Empty,
            RedeemedAt = args.RedeemedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
        };

        lock (_sync)
        {
            while (_items.Count >= _capacity)
            {
                _items.Dequeue();
            }

            _items.Enqueue(item);
        }
    }

    public IReadOnlyList<RedemptionFeedItem> GetSnapshot()
    {
        lock (_sync)
        {
            return _items.ToArray();
        }
    }

    public string BuildApiResponseJson(string appVersion, string broadcasterLogin, bool eventSubConnected)
    {
        var payload = new
        {
            appVersion = appVersion ?? string.Empty,
            broadcasterLogin = broadcasterLogin ?? string.Empty,
            eventSubConnected,
            redemptions = GetSnapshot()
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }
}
