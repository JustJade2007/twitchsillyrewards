using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;

namespace TwitchSillyRewards.Effects;

public sealed class DisableKeyEffect : IEffectExecutor
{
    public string EffectId => EffectIds.DisableKey;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        context.HookManager.EnsureHooksInstalled();
        var keys = context.Item.Parsed.TargetVirtualKeys;
        if (keys.Count == 0)
        {
            return;
        }

        foreach (var vk in keys)
        {
            context.HookManager.AddBlockedKey(vk);
        }

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            foreach (var vk in keys)
            {
                context.HookManager.RemoveBlockedKey(vk);
            }
        }
    }
}

public sealed class SwapKeysEffect : IEffectExecutor
{
    public string EffectId => EffectIds.SwapKeys;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        context.HookManager.EnsureHooksInstalled();
        int vkA = context.Item.Parsed.SwapKeyA;
        int vkB = context.Item.Parsed.SwapKeyB;
        if (vkA == 0 || vkB == 0 || vkA == vkB)
        {
            return;
        }

        context.HookManager.SetSwappedKeys(vkA, vkB);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            context.HookManager.RemoveSwappedKeys(vkA, vkB);
        }
    }
}

public sealed class RandomInputsEffect : IEffectExecutor
{
    public string EffectId => EffectIds.RandomInputs;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        var keys = context.Item.Parsed.TargetVirtualKeys;
        if (keys.Count == 0)
        {
            return;
        }

        int baseInterval = Math.Clamp(context.Item.Effect.IntervalMs, 300, 10000);
        var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);

        while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
        {
            int vk = keys[Random.Shared.Next(keys.Count)];
#if WINDOWS
            await NativeInterop.SendKeyPressAsync(vk, 80, context.CancellationToken);
#else
            var sym = LinuxKeyMap.ToX11Keysym(vk);
            if (sym != null && PlatformHelper.IsCommandAvailable("xdotool"))
            {
                await PlatformHelper.RunCommandAsync("xdotool", ["keydown", sym], context.CancellationToken);
                await Task.Delay(80, context.CancellationToken);
                await PlatformHelper.RunCommandAsync("xdotool", ["keyup", sym], context.CancellationToken);
            }
#endif

            int jitter = Random.Shared.Next(baseInterval / 2, baseInterval + baseInterval / 2);
            var remaining = (end - DateTimeOffset.UtcNow).TotalMilliseconds;
            if (remaining <= 0) break;
            await Task.Delay((int)Math.Min(jitter, remaining), context.CancellationToken);
        }
    }
}
