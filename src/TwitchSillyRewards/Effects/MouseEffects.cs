using TwitchSillyRewards.Models;
using TwitchSillyRewards.Native;

namespace TwitchSillyRewards.Effects;

public sealed class InvertMouseEffect : IEffectExecutor
{
    public string EffectId => EffectIds.InvertMouse;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        context.HookManager.EnsureHooksInstalled();
        var axis = context.Item.Parsed.AxisMode;
        bool invX = axis is MouseAxisMode.X or MouseAxisMode.Both;
        bool invY = axis is MouseAxisMode.Y or MouseAxisMode.Both;

        context.HookManager.SetMouseInversion(invX, invY);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(context.Item.DurationSeconds), context.CancellationToken);
        }
        finally
        {
            context.HookManager.SetMouseInversion(false, false);
        }
    }
}

public sealed class MouseSensitivityChaosEffect : IEffectExecutor
{
    public string EffectId => EffectIds.MouseSensitivityChaos;

    public async Task ExecuteAsync(EffectExecutionContext context)
    {
        context.HookManager.EnsureHooksInstalled();
#if WINDOWS
        int originalSpeed = 10;
        NativeInterop.SystemParametersInfo(NativeInterop.SPI_GETMOUSESPEED, 0, ref originalSpeed, 0);
#endif

        var effect = context.Item.Effect;
        var minMult = Math.Max(0.1, effect.MinMultiplier);
        var maxMult = Math.Max(minMult + 0.1, effect.MaxMultiplier);
        var intervalMs = Math.Clamp(effect.IntervalMs, 250, 10000);
        var end = DateTimeOffset.UtcNow.AddSeconds(context.Item.DurationSeconds);

        try
        {
            while (DateTimeOffset.UtcNow < end && !context.CancellationToken.IsCancellationRequested)
            {
                double mult = minMult + Random.Shared.NextDouble() * (maxMult - minMult);
                context.HookManager.SetMouseMultiplier(mult);
#if WINDOWS
                int speed = Math.Clamp((int)Math.Round(originalSpeed * mult), 1, 20);
                NativeInterop.SystemParametersInfo(NativeInterop.SPI_SETMOUSESPEED, 0, (nint)speed, NativeInterop.SPIF_SENDCHANGE);
#endif

                var remaining = (end - DateTimeOffset.UtcNow).TotalMilliseconds;
                if (remaining <= 0) break;
                await Task.Delay((int)Math.Min(intervalMs, remaining), context.CancellationToken);
            }
        }
        finally
        {
            context.HookManager.SetMouseMultiplier(1.0);
#if WINDOWS
            NativeInterop.SystemParametersInfo(NativeInterop.SPI_SETMOUSESPEED, 0, (nint)originalSpeed, NativeInterop.SPIF_SENDCHANGE);
#endif
        }
    }
}
