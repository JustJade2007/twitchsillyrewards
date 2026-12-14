namespace TwitchSillyRewards.Effects;

public sealed class EffectRegistry
{
    private readonly Dictionary<string, IEffectExecutor> _executors;

    public EffectRegistry()
    {
        IEffectExecutor[] list =
        [
            new InvertMouseEffect(),
            new MouseSensitivityChaosEffect(),
            new DisableKeyEffect(),
            new SwapKeysEffect(),
            new RandomInputsEffect(),
            new WindowDisruptEffect(),
            new AudioEffect(),
            new ColorFilterEffect(),
            new RotateScreenEffect(),
            new ScreenOverlayEffect(),
            new BlurScreenEffect(),
            new FakePopupOrGooseEffect(),
            new CapsLockOrControllerEffect(),
            new EndStreamOrShutdownEffect(),
            new TimeoutViewerEffect(),
            new ChatModeChangeEffect(),
            new PlayAdsEffect(),
            new CloseGameEffect()
        ];

        _executors = list.ToDictionary(e => e.EffectId, e => e, StringComparer.OrdinalIgnoreCase);
    }

    public IEffectExecutor? Get(string effectId) =>
        _executors.TryGetValue(effectId, out var exec) ? exec : null;
}
