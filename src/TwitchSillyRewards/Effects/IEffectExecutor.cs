using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;

namespace TwitchSillyRewards.Effects;

public sealed class EffectExecutionContext
{
    public required QueuedEffectItem Item { get; init; }
    public required AppConfig Config { get; init; }
    public required GlobalInputHookManager HookManager { get; init; }
    public required Action<string> LogInfo { get; init; }
    public required CancellationToken CancellationToken { get; init; }
}

public interface IEffectExecutor
{
    string EffectId { get; }
    Task ExecuteAsync(EffectExecutionContext context);
}
