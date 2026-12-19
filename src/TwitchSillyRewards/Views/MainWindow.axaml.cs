using System.IO;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Platform;
using TwitchSillyRewards.Services;
using TwitchSillyRewards.Services.Twitch;

namespace TwitchSillyRewards.Views;

public partial class MainWindow : Window
{
    private readonly ConfigService _configService;
    private readonly SlurCensorService _censor;
    private readonly TwitchAuthService _authService;
    private readonly TwitchApiService _apiService;
    private readonly TwitchEventSubService _eventSub;
    private readonly EffectQueueService _queueService;
    private readonly OverlayHttpServer _overlayServer;
    private readonly HudOverlayWindow _hudWindow;
    private readonly UpdateService _updateService;

    private EffectConfig? _selectedEffect;
    private bool _isLoadingUi;

    public MainWindow(
        ConfigService configService,
        SlurCensorService censor,
        TwitchAuthService authService,
        TwitchApiService apiService,
        TwitchEventSubService eventSub,
        EffectQueueService queueService,
        OverlayHttpServer overlayServer,
        HudOverlayWindow hudWindow,
        UpdateService updateService)
    {
        InitializeComponent();

        _configService = configService;
        _censor = censor;
        _authService = authService;
        _apiService = apiService;
        _eventSub = eventSub;
        _queueService = queueService;
        _overlayServer = overlayServer;
        _hudWindow = hudWindow;
        _updateService = updateService;

        ActiveEffectsList.ItemsSource = _queueService.ActiveItems;
        PendingEffectsList.ItemsSource = _queueService.PendingItems;
        ActivityLogList.ItemsSource = _queueService.ActivityLog;

        CfgAudioModeBox.ItemsSource = Enum.GetValues<AudioEffectMode>();
        HudCornerBox.ItemsSource = Enum.GetValues<HudCorner>();
        QueueModeBox.ItemsSource = Enum.GetValues<QueueMode>();

        _eventSub.ConnectionChanged += (connected, text) => UiThread.InvokeAsync(() =>
        {
            ConnectionStatusText.Text = string.IsNullOrWhiteSpace(_configService.Current.BroadcasterLogin)
                ? text
                : $"{_configService.Current.BroadcasterLogin} • {text}";
            StatusDot.Fill = FindBrush(connected ? "AccentGreenBrush" : "AccentAmberBrush");
        });

        _queueService.StateChanged += () => UiThread.InvokeAsync(UpdateDashboardStats);

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Back &&
                e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
                e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                _queueService.EmergencyStopAll();
                e.Handled = true;
            }
        };

        LoadUiFromConfig();
        _ = TryAutoReconnectAsync();
    }

    private IBrush? FindBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var res) && res is IBrush brush ? brush : null;

    private void LoadUiFromConfig()
    {
        _isLoadingUi = true;
        try
        {
            var cfg = _configService.Current;
            MasterEnableCheck.IsChecked = cfg.MasterEnabled;
            EffectsItemsControl.ItemsSource = cfg.Effects.Values.ToList();
            SoundsListBox.ItemsSource = null;
            SoundsListBox.ItemsSource = cfg.Sounds;

            NativeHudEnabledCheck.IsChecked = cfg.NativeHudEnabled;
            ChimeEnabledCheck.IsChecked = cfg.PlayNotificationChime;
            HudCornerBox.SelectedItem = cfg.NativeHudCorner;
            ObsUrlBox.Text = $"http://localhost:{cfg.OverlayPort}/overlay";

            ClientIdBox.Text = cfg.ClientId;
            ClientSecretBox.Text = cfg.ClientSecret;
            PauseOnCloseCheck.IsChecked = cfg.PauseRewardsOnClose;
            SweepOfflineCheck.IsChecked = cfg.SweepOfflineRedemptionsOnStart;
            ChatAnnounceCheck.IsChecked = cfg.ChatAnnouncementsEnabled;
            QueueModeBox.SelectedItem = cfg.QueueMode;
            ProtectedKeysBox.Text = string.Join(", ", cfg.ProtectedKeys);
            CustomBlockedWordsBox.Text = string.Join(", ", cfg.CustomBlockedWords);
            UpdateStatusText.Text = $"Current version: v{_updateService.CurrentVersion}";

            if (_selectedEffect == null && cfg.Effects.Count > 0)
            {
                SelectEffect(cfg.Effects.Values.First());
            }

            UpdateDashboardStats();
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void UpdateDashboardStats()
    {
        StatActiveCount.Text = _queueService.ActiveItems.Count.ToString();
        StatQueuedCount.Text = _queueService.PendingItems.Count.ToString();
        int linked = _configService.Current.Effects.Values.Count(e => !string.IsNullOrWhiteSpace(e.LinkedRewardId));
        StatLinkedCount.Text = $"{linked} / {_configService.Current.Effects.Count}";
    }

    private async Task TryAutoReconnectAsync()
    {
        if (await _authService.EnsureValidTokenAsync())
        {
            var user = await _apiService.GetCurrentUserAsync();
            if (user != null)
            {
                _configService.Current.BroadcasterId = user.Value.Id;
                _configService.Current.BroadcasterLogin = user.Value.Login;
                _configService.Save();
            }

            await _apiService.SyncAndAutoLinkRewardsAsync();
            await _queueService.SetAllManagedRewardsPausedAsync(false);
            await _queueService.SweepOfflineRedemptionsAsync();
            _eventSub.Start();
            LoadUiFromConfig();
        }
    }

    private void NavBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        DashboardView.IsVisible = tag == "Dashboard";
        EffectsView.IsVisible = tag == "Effects";
        SoundsView.IsVisible = tag == "Sounds";
        LogView.IsVisible = tag == "Log";
        SettingsView.IsVisible = tag == "Settings";

        SetNavButtonActive(NavDashboardBtn, tag == "Dashboard");
        SetNavButtonActive(NavEffectsBtn, tag == "Effects");
        SetNavButtonActive(NavSoundsBtn, tag == "Sounds");
        SetNavButtonActive(NavLogBtn, tag == "Log");
        SetNavButtonActive(NavSettingsBtn, tag == "Settings");
    }

    private static void SetNavButtonActive(Button btn, bool active)
    {
        btn.Classes.Set("primary", active);
        btn.Classes.Set("secondary", !active);
    }

    private void MasterEnableCheck_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        _configService.Current.MasterEnabled = MasterEnableCheck.IsChecked == true;
        _configService.Save();
    }

    private void PauseQueueBtn_Click(object? sender, RoutedEventArgs e)
    {
        _queueService.IsQueuePaused = !_queueService.IsQueuePaused;
        PauseQueueBtn.Content = _queueService.IsQueuePaused ? "Resume Queue" : "Pause Queue";
    }

    private void EmergencyStopBtn_Click(object? sender, RoutedEventArgs e) => _queueService.EmergencyStopAll();

    private void CancelQueueItem_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id })
        {
            _queueService.CancelQueuedOrActive(id);
        }
    }

    private async void EffectToggle_Changed(object? sender, RoutedEventArgs e)
    {
        if (_isLoadingUi) return;
        if (!OperatingSystem.IsWindows() &&
            _configService.Current.Effects.TryGetValue(EffectIds.BlurScreen, out var blur) &&
            blur.Enabled)
        {
            blur.Enabled = false;
            LoadUiFromConfig();
            await DialogHelper.ShowMessageAsync(this, "Windows Only", "Blur Screen is disabled on Linux.");
        }
        _configService.Save();
    }

    private void SelectEffectBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && _configService.Current.Effects.TryGetValue(id, out var effect))
        {
            SelectEffect(effect);
        }
    }

    private void SelectEffect(EffectConfig effect)
    {
        _selectedEffect = effect;
        CfgEffectTitle.Text = effect.DisplayName;
        CfgDisplayNameBox.Text = effect.DisplayName;
        CfgDurationBox.Text = effect.DurationSeconds.ToString();
        CfgCostBox.Text = effect.DefaultCost.ToString();
        CfgCooldownBox.Text = effect.CooldownSeconds.ToString();
        CfgAllowViewerChoice.IsChecked = effect.AllowViewerChoice;
        CfgRequireInput.IsChecked = effect.RequireViewerInput;
        CfgAudioModeBox.SelectedItem = effect.AudioMode;
        CfgAudioModeBox.IsEnabled = effect.Id == EffectIds.AudioChaos;
        CfgVolumeSlider.Value = Math.Clamp(effect.VolumePercent, 0, 100);
        CfgVolumeSlider.IsEnabled = effect.Id is EffectIds.ScreenOverlay or EffectIds.AudioChaos;
        CfgVolumeValueText.Text = $"{(int)CfgVolumeSlider.Value}%";
        CfgTargetGameBox.Text = effect.TargetGameProcessName;
        CfgTargetGameBox.IsEnabled = effect.Id == EffectIds.CloseGame;
        UpdatePromptPreview();
    }

    private void CfgVolumeSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (CfgVolumeValueText != null)
        {
            CfgVolumeValueText.Text = $"{(int)e.NewValue}%";
        }
    }

    private void UpdatePromptPreview()
    {
        if (_selectedEffect == null) return;
        var prompt = PromptBuilderService.BuildRewardPrompt(_selectedEffect, _configService.Current.Sounds);
        CfgPromptPreviewBox.Text = prompt;
        CfgPromptLengthText.Text = $"{prompt.Length} / {PromptBuilderService.TwitchMaxPromptLength}";
    }

    private async void SaveEffectConfigBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (_selectedEffect == null) return;

        _selectedEffect.DisplayName = (CfgDisplayNameBox.Text ?? string.Empty).Trim();
        if (int.TryParse(CfgDurationBox.Text, out int dur)) _selectedEffect.DurationSeconds = Math.Clamp(dur, 1, 600);
        if (int.TryParse(CfgCostBox.Text, out int cost)) _selectedEffect.DefaultCost = Math.Max(1, cost);
        if (int.TryParse(CfgCooldownBox.Text, out int cd)) _selectedEffect.CooldownSeconds = Math.Max(0, cd);
        _selectedEffect.AllowViewerChoice = CfgAllowViewerChoice.IsChecked == true;
        _selectedEffect.RequireViewerInput = CfgRequireInput.IsChecked == true;
        if (CfgAudioModeBox.SelectedItem is AudioEffectMode am) _selectedEffect.AudioMode = am;
        _selectedEffect.VolumePercent = (int)CfgVolumeSlider.Value;
        _selectedEffect.TargetGameProcessName = (CfgTargetGameBox.Text ?? string.Empty).Trim();

        _configService.Save();
        UpdatePromptPreview();

        var prompt = PromptBuilderService.BuildRewardPrompt(_selectedEffect, _configService.Current.Sounds);
        await _apiService.UpdateRewardPromptAndSettingsAsync(_selectedEffect, prompt);
        LoadUiFromConfig();
    }

    private async void TestEffectBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && _configService.Current.Effects.TryGetValue(id, out var effect))
        {
            if (!OperatingSystem.IsWindows() && id == EffectIds.BlurScreen)
            {
                await DialogHelper.ShowMessageAsync(this, "Windows Only", "Blur Screen is disabled on Linux.");
                return;
            }
            string? input = _selectedEffect?.Id == id ? CfgTestInputBox.Text : null;
            await _queueService.TriggerTestEffectAsync(effect, input);
        }
    }

    private async void SyncRewardsBtn_Click(object? sender, RoutedEventArgs e)
    {
        var (_, linked) = await _apiService.SyncAndAutoLinkRewardsAsync();
        LoadUiFromConfig();
        await DialogHelper.ShowMessageAsync(this, "Sync Complete", $"Synced Twitch rewards. {linked} effect(s) linked.");
    }

    private async void CreateSingleRewardBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && _configService.Current.Effects.TryGetValue(id, out var effect))
        {
            var prompt = PromptBuilderService.BuildRewardPrompt(effect, _configService.Current.Sounds);
            var created = await _apiService.CreateCustomRewardAsync(effect, prompt);
            LoadUiFromConfig();
            if (created == null)
            {
                await DialogHelper.ShowMessageAsync(this, "Twitch API", "Could not create reward. Make sure Twitch is connected and your account is Affiliate/Partner.");
            }
        }
    }

    private async void CreateAllMissingBtn_Click(object? sender, RoutedEventArgs e)
    {
        int createdCount = 0;
        foreach (var effect in _configService.Current.Effects.Values.Where(x => string.IsNullOrWhiteSpace(x.LinkedRewardId)))
        {
            if (!OperatingSystem.IsWindows() && effect.Id == EffectIds.BlurScreen)
            {
                continue;
            }
            var prompt = PromptBuilderService.BuildRewardPrompt(effect, _configService.Current.Sounds);
            if (await _apiService.CreateCustomRewardAsync(effect, prompt) != null)
            {
                createdCount++;
            }
        }
        LoadUiFromConfig();
        await DialogHelper.ShowMessageAsync(this, "Create Rewards", $"Created {createdCount} missing reward(s) on Twitch.");
    }

    private async void RemoveSingleRewardBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id } || !_configService.Current.Effects.TryGetValue(id, out var effect))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(effect.LinkedRewardId))
        {
            await DialogHelper.ShowMessageAsync(this, "Remove Reward", "This effect is not currently linked to a Twitch reward.");
            return;
        }

        var confirmed = await DialogHelper.ShowConfirmAsync(
            this,
            "Remove Twitch Reward",
            $"Delete \"{effect.LinkedRewardTitle ?? effect.DisplayName}\" from your Twitch Channel Points?");
        if (!confirmed) return;

        var (ok, status, detail) = await _apiService.DeleteCustomRewardAsync(effect);
        LoadUiFromConfig();
        if (!ok)
        {
            var msg = status == 403
                ? "Twitch only allows deleting rewards that were created by this app. Rewards created manually in the Twitch Dashboard must be deleted there."
                : $"Failed to remove reward (HTTP {status}): {detail}";
            await DialogHelper.ShowMessageAsync(this, "Remove Reward", msg);
        }
    }

    private async void RemoveAllRewardsBtn_Click(object? sender, RoutedEventArgs e)
    {
        var linked = _configService.Current.Effects.Values
            .Where(x => !string.IsNullOrWhiteSpace(x.LinkedRewardId))
            .ToList();

        if (linked.Count == 0)
        {
            await DialogHelper.ShowMessageAsync(this, "Remove All Rewards", "No linked Twitch rewards to remove.");
            return;
        }

        var confirmed = await DialogHelper.ShowConfirmAsync(
            this,
            "Remove All Twitch Rewards",
            $"Delete all {linked.Count} linked app-managed reward(s) from your Twitch Channel Points?");
        if (!confirmed) return;

        int removed = 0;
        int skippedDashboard = 0;
        foreach (var effect in linked)
        {
            var (ok, status, _) = await _apiService.DeleteCustomRewardAsync(effect);
            if (ok) removed++;
            else if (status == 403) skippedDashboard++;
        }

        LoadUiFromConfig();
        var summary = $"Removed {removed} reward(s) from Twitch.";
        if (skippedDashboard > 0)
        {
            summary += $"\n{skippedDashboard} Dashboard-created reward(s) could not be deleted by the app (delete them in the Twitch Dashboard).";
        }
        await DialogHelper.ShowMessageAsync(this, "Remove All Rewards", summary);
    }

    private async void AddSoundBtn_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select Sound Alert File",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Audio Files") { Patterns = ["*.wav", "*.mp3"] },
                FilePickerFileTypes.All
            ]
        });

        var file = files.FirstOrDefault();
        var sourcePath = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            return;
        }

        var defaultName = Path.GetFileNameWithoutExtension(sourcePath).ToLowerInvariant().Replace(' ', '-');
        var soundsDir = Path.Combine(AppContext.BaseDirectory, "sounds");
        Directory.CreateDirectory(soundsDir);
        var destPath = Path.Combine(soundsDir, Path.GetFileName(sourcePath));
        File.Copy(sourcePath, destPath, overwrite: true);

        _configService.Current.Sounds.RemoveAll(s => s.Name.Equals(defaultName, StringComparison.OrdinalIgnoreCase));
        _configService.Current.Sounds.Add(new SoundClipConfig
        {
            Name = defaultName,
            FilePath = destPath,
            VolumePercent = 100
        });
        _configService.Save();
        LoadUiFromConfig();
    }

    private async void TestSoundBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name } &&
            _configService.Current.Effects.TryGetValue(EffectIds.AudioChaos, out var audioEffect))
        {
            await _queueService.TriggerTestEffectAsync(audioEffect, name);
        }
    }

    private void RemoveSoundBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
        {
            _configService.Current.Sounds.RemoveAll(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            _configService.Save();
            LoadUiFromConfig();
        }
    }

    private async void SyncSoundListBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (_configService.Current.Effects.TryGetValue(EffectIds.AudioChaos, out var audioEffect))
        {
            var prompt = PromptBuilderService.BuildRewardPrompt(audioEffect, _configService.Current.Sounds);
            bool ok = await _apiService.UpdateRewardPromptAndSettingsAsync(audioEffect, prompt);
            UpdatePromptPreview();
            await DialogHelper.ShowMessageAsync(
                this,
                "Sound Sync",
                ok ? "Audio reward description updated on Twitch!" : "Saved locally (link/manage Audio reward on Twitch to sync remotely).");
        }
    }

    private async void CopyObsUrlBtn_Click(object? sender, RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null && !string.IsNullOrEmpty(ObsUrlBox.Text))
        {
            await clipboard.SetTextAsync(ObsUrlBox.Text);
            await DialogHelper.ShowMessageAsync(this, "Copied", "OBS Browser Source URL copied to clipboard.");
        }
    }

    private void SaveOverlaySettingsBtn_Click(object? sender, RoutedEventArgs e)
    {
        var cfg = _configService.Current;
        cfg.NativeHudEnabled = NativeHudEnabledCheck.IsChecked == true;
        cfg.PlayNotificationChime = ChimeEnabledCheck.IsChecked == true;
        if (HudCornerBox.SelectedItem is HudCorner corner) cfg.NativeHudCorner = corner;
        _configService.Save();
        _hudWindow.RefreshHud();
    }

    private void ClearLogBtn_Click(object? sender, RoutedEventArgs e) => _queueService.ActivityLog.Clear();

    private void OpenTwitchDevConsole_Click(object? sender, RoutedEventArgs e)
    {
        PlatformHelper.OpenUrl("https://dev.twitch.tv/console/apps");
    }

    private async void CopyRedirectUrlBtn_Click(object? sender, RoutedEventArgs e)
    {
        var url = $"http://localhost:{_configService.Current.RedirectPort}/callback";
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
        {
            await clipboard.SetTextAsync(url);
            await DialogHelper.ShowMessageAsync(this, "Copied", $"Copied: {url}");
        }
    }

    private async void ConnectTwitchBtn_Click(object? sender, RoutedEventArgs e)
    {
        _configService.Current.ClientId = (ClientIdBox.Text ?? string.Empty).Trim();
        _configService.Current.ClientSecret = (ClientSecretBox.Text ?? string.Empty).Trim();
        _configService.Save();

        try
        {
            bool ok = await _authService.ConnectInteractiveAsync(_overlayServer.IsRunning);
            if (!ok)
            {
                await DialogHelper.ShowMessageAsync(this, "Twitch Auth", "Twitch authorization was cancelled or failed.");
                return;
            }

            await TryAutoReconnectAsync();
            await DialogHelper.ShowMessageAsync(this, "Twitch Auth", "Connected to Twitch!");
        }
        catch (Exception ex)
        {
            await DialogHelper.ShowMessageAsync(this, "Twitch Auth Error", ex.Message);
        }
    }

    private void DisconnectTwitchBtn_Click(object? sender, RoutedEventArgs e)
    {
        _eventSub.Stop();
        _authService.Disconnect();
        ConnectionStatusText.Text = "Disconnected";
        StatusDot.Fill = FindBrush("AccentAmberBrush");
    }

    private async void SaveGeneralSettingsBtn_Click(object? sender, RoutedEventArgs e)
    {
        var cfg = _configService.Current;
        cfg.ClientId = (ClientIdBox.Text ?? string.Empty).Trim();
        cfg.ClientSecret = (ClientSecretBox.Text ?? string.Empty).Trim();
        cfg.PauseRewardsOnClose = PauseOnCloseCheck.IsChecked == true;
        cfg.SweepOfflineRedemptionsOnStart = SweepOfflineCheck.IsChecked == true;
        cfg.ChatAnnouncementsEnabled = ChatAnnounceCheck.IsChecked == true;
        if (QueueModeBox.SelectedItem is QueueMode qm) cfg.QueueMode = qm;

        cfg.ProtectedKeys = (ProtectedKeysBox.Text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        cfg.CustomBlockedWords = (CustomBlockedWordsBox.Text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        _censor.UpdateCustomWords(cfg.CustomBlockedWords);

        _configService.Save();
        await DialogHelper.ShowMessageAsync(this, "Settings", "Settings saved.");
    }

    private async void CheckUpdatesBtn_Click(object? sender, RoutedEventArgs e)
    {
        UpdateStatusText.Text = "Checking for updates...";
        var res = await _updateService.CheckForUpdatesAsync();
        UpdateStatusText.Text = res.Message;
    }

    private void ApplyUpdateBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (!_updateService.LaunchJadeUpdaterCommand("--update"))
        {
            PlatformHelper.OpenUrl("https://github.com/JustJade2007/twitchsillyrewards/releases/latest");
        }
    }

    private void ViewChangelogBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (!_updateService.LaunchJadeUpdaterCommand("--changelog"))
        {
            PlatformHelper.OpenUrl("https://github.com/JustJade2007/twitchsillyrewards/blob/release/CHANGELOG.md");
        }
    }

    private void ReportIssueBtn_Click(object? sender, RoutedEventArgs e)
    {
        if (!_updateService.LaunchJadeUpdaterCommand("--report-issue"))
        {
            PlatformHelper.OpenUrl("https://github.com/JustJade2007/twitchsillyrewards/issues/new");
        }
    }
}
