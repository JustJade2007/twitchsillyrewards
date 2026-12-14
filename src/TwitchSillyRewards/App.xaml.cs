using System.Windows;
using TwitchSillyRewards.Effects;
using TwitchSillyRewards.Native;
using TwitchSillyRewards.Services;
using TwitchSillyRewards.Services.Twitch;
using TwitchSillyRewards.Views;

namespace TwitchSillyRewards;

public partial class App : System.Windows.Application
{
    private GlobalInputHookManager? _hookManager;
    private EffectQueueService? _queueService;
    private OverlayHttpServer? _overlayServer;
    private TwitchEventSubService? _eventSub;
    private HudOverlayWindow? _hudWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var configService = new ConfigService();
        var tokenStore = new TokenStore();
        var censor = new SlurCensorService(configService.Current.CustomBlockedWords);
        var authService = new TwitchAuthService(configService, tokenStore);
        var apiService = new TwitchApiService(configService, authService);

        _hookManager = new GlobalInputHookManager();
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

        DispatcherUnhandledException += (_, args) =>
        {
            EmergencyRestore();
            MessageBox.Show($"Unexpected error (all effects safely restored):\n{args.Exception.Message}",
                "Twitch Silly Rewards", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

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

        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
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

        base.OnExit(e);
    }

    private void EmergencyRestore()
    {
        _hookManager?.ResetAllModifiers();
        ColorFilterEffect.ResetColorFilter();
        RotateScreenEffect.RestoreDisplayOrientation();
    }
}
