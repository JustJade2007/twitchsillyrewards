namespace TwitchSillyRewards.Native;

public interface IInputHookManager : IDisposable
{
    event Action? EmergencyStopTriggered;

    void EnsureHooksInstalled();
    void SetMouseInversion(bool invertX, bool invertY);
    void SetMouseMultiplier(double multiplier);
    void AddBlockedKey(int vk);
    void RemoveBlockedKey(int vk);
    void SetSwappedKeys(int vkA, int vkB);
    void RemoveSwappedKeys(int vkA, int vkB);
    void ResetAllModifiers();
}
