using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using TwitchSillyRewards.Effects;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services;
using TwitchSillyRewards.Services.Twitch;
using TwitchSillyRewards.Views;

namespace TwitchSillyRewards;

public partial class App : Application
{
    private IInputHookManager? _hookManager;
    private EffectQueueService? _queueService;
    private OverlayHttpServer? _overlayServer;
    private TwitchEventSubService? _eventSub;
    private HudOverlayWindow? _hudWindow;
    private bool _cleanedUp;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var configService = new ConfigService();
            var tokenStore = new TokenStore();
            var censor = new SlurCensorService(configService.Current.CustomBlockedWords);
            var authService = new TwitchAuthService(configService, tokenStore);
            var apiService = new TwitchApiService(configService, authService);

#if WINDOWS
            _hookManager = new GlobalInputHookManager();
#else
            _hookManager = new LinuxInputHookManager();
#endif
            _hookManager.EnsureHooksInstalled();

            var updateService = new UpdateService();
            var redemptionFeed = new RedemptionFeedService();

            _queueService = new EffectQueueService(configService, apiService, censor, _hookManager);
            _eventSub = new TwitchEventSubService(apiService, authService);
            _eventSub.RedemptionReceived += redemptionFeed.Record;
            _eventSub.RedemptionReceived += args => _ = _queueService.HandleRedemptionAsync(args);

            _overlayServer = new OverlayHttpServer(
                configService,
                _queueService,
                authService,
                redemptionFeed,
                () => _eventSub.IsConnected,
                updateService.CurrentVersion);
            try
            {
                _overlayServer.Start();
            }
            catch
            {
                // Port may be in use; user can change OverlayPort in Settings
            }

            _hudWindow = new HudOverlayWindow(configService, _queueService);

            AppDomain.CurrentDomain.UnhandledException += (_, _) => EmergencyRestore();

            var mainWindow = new MainWindow(
                configService,
                censor,
                authService,
                apiService,
                _eventSub,
                _queueService,
                _overlayServer,
                _hudWindow,
                updateService);

            desktop.MainWindow = mainWindow;
            desktop.ShutdownRequested += async (_, _) => await CleanupAsync();
            desktop.Exit += (_, _) => EmergencyRestore();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async Task CleanupAsync()
    {
        if (_cleanedUp)
        {
            return;
        }
        _cleanedUp = true;

        EmergencyRestore();

        if (_queueService != null)
        {
            var cfg = new ConfigService().Current;
            if (cfg.PauseRewardsOnClose)
            {
                try
                {
                    await _queueService.SetAllManagedRewardsPausedAsync(true);
                }
                catch { }
            }
            _queueService.Dispose();
        }

        _eventSub?.Dispose();
        _overlayServer?.Dispose();
        _hookManager?.Dispose();
        _hudWindow?.Close();
    }

    private void EmergencyRestore()
    {
        _hookManager?.ResetAllModifiers();
        ColorFilterEffect.ResetColorFilter();
        RotateScreenEffect.RestoreDisplayOrientation();
    }
}
