using TwitchSillyRewards.Models;
using TwitchSillyRewards.Services;
using TwitchSillyRewards.Services.Twitch;
using Xunit;

namespace TwitchSillyRewards.Tests;

public sealed class CoreTests
{
    [Fact]
    public void SlurCensor_ReplacesSlursAndCustomWordsWithHashes()
    {
        var censor = new SlurCensorService(["badword"]);
        var output = censor.Censor("hello f@g and badword world");
        Assert.Equal("hello ### and ### world", output);
    }

    [Fact]
    public void ViewerInputParser_SwapKeys_ParsesBAndA()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.SwapKeys];

        var res = ViewerInputParser.ParseForEffect(effect, "B and A", cfg, censor);
        Assert.True(res.Success);
        Assert.Equal("B", res.Value!.SwapKeyAName);
        Assert.Equal("A", res.Value.SwapKeyBName);
    }

    [Fact]
    public void ViewerInputParser_SwapKeys_RejectsBadFormatWithExample()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.SwapKeys];

        var res = ViewerInputParser.ParseForEffect(effect, "onlyonekey", cfg, censor);
        Assert.False(res.Success);
        Assert.Contains("B and A", res.ErrorWithExample);
    }

    [Fact]
    public void ViewerInputParser_DisableKey_RejectsProtectedKey()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.DisableKey];

        var res = ViewerInputParser.ParseForEffect(effect, "Escape", cfg, censor);
        Assert.False(res.Success);
        Assert.Contains("protected", res.ErrorWithExample, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ViewerInputParser_Audio_ListsAvailableSoundsOnUnknownSound()
    {
        var cfg = new AppConfig
        {
            Sounds =
            [
                new SoundClipConfig { Name = "vineboom", FilePath = "vineboom.wav" },
                new SoundClipConfig { Name = "airhorn", FilePath = "airhorn.mp3" }
            ]
        };
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.AudioChaos];

        var res = ViewerInputParser.ParseForEffect(effect, "unknownclip", cfg, censor);
        Assert.False(res.Success);
        Assert.Contains("vineboom", res.ErrorWithExample);
        Assert.Contains("airhorn", res.ErrorWithExample);
    }

    [Fact]
    public void ViewerInputParser_FakeError_ParsesAndCensorsAllFields()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService(["badword"]);
        var effect = cfg.Effects[EffectIds.FakePopupOrGoose];

        var res = ViewerInputParser.ParseForEffect(effect, "Alert | You are badword | Close", cfg, censor);
        Assert.True(res.Success);
        Assert.Equal("Alert", res.Value!.ErrorTitle);
        Assert.Equal("You are ###", res.Value.ErrorMessage);
        Assert.Equal("Close", res.Value.ErrorButton);
    }

    [Fact]
    public void PromptBuilder_Enforces200CharTwitchLimit()
    {
        var cfg = new AppConfig();
        for (int i = 0; i < 40; i++)
        {
            cfg.Sounds.Add(new SoundClipConfig { Name = $"soundeffect{i}" });
        }

        var prompt = PromptBuilderService.BuildRewardPrompt(cfg.Effects[EffectIds.AudioChaos], cfg.Sounds);
        Assert.True(prompt.Length <= PromptBuilderService.TwitchMaxPromptLength);
    }

    [Fact]
    public void AutoLinkRewards_MatchesByKeywordsAndTracksManagedState()
    {
        var effects = EffectDefaults.CreateDefaultEffects();
        var all = new List<TwitchRewardInfo>
        {
            new() { Id = "r1", Title = "Invert Mouse" },
            new() { Id = "r2", Title = "Swap Movement Keys" }
        };
        var manageable = new List<TwitchRewardInfo> { all[0] };

        int linked = TwitchApiService.AutoLinkRewards(effects, all, manageable);
        Assert.Equal(2, linked);
        Assert.Equal("r1", effects[EffectIds.InvertMouse].LinkedRewardId);
        Assert.True(effects[EffectIds.InvertMouse].IsAppManagedReward);
        Assert.Equal("r2", effects[EffectIds.SwapKeys].LinkedRewardId);
        Assert.False(effects[EffectIds.SwapKeys].IsAppManagedReward);
    }

    [Fact]
    public void UpdateService_SemVerComparison_DetectsNewerVersion()
    {
        Assert.True(UpdateService.IsNewerSemVer("0.1.0", "0.1.1"));
        Assert.True(UpdateService.IsNewerSemVer("0.1.0", "v0.2.0"));
        Assert.False(UpdateService.IsNewerSemVer("0.1.0", "0.1.0"));
    }

    [Fact]
    public void ViewerInputParser_BlurScreen_ParsesLightHeavyAndRejectsInvalid()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.BlurScreen];

        var light = ViewerInputParser.ParseForEffect(effect, "light", cfg, censor);
        Assert.True(light.Success);
        Assert.Equal(BlurIntensityMode.Light, light.Value!.BlurMode);

        var heavy = ViewerInputParser.ParseForEffect(effect, "Heavy", cfg, censor);
        Assert.True(heavy.Success);
        Assert.Equal(BlurIntensityMode.Heavy, heavy.Value!.BlurMode);

        var invalid = ViewerInputParser.ParseForEffect(effect, "blurry", cfg, censor);
        Assert.False(invalid.Success);
        Assert.Contains("Heavy", invalid.ErrorWithExample);
    }

    [Fact]
    public void NativeInterop_InputStruct_HasExpectedWin32Size()
    {
        int expected = Environment.Is64BitProcess ? 40 : 28;
        Assert.Equal(expected, System.Runtime.InteropServices.Marshal.SizeOf<TwitchSillyRewards.Native.NativeInterop.INPUT>());
    }

    [Fact]
    public void ViewerInputParser_NewStreamAndGameEffects_ParseCorrectly()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();

        var timeoutOk = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.TimeoutViewer], "@someviewer", cfg, censor);
        Assert.True(timeoutOk.Success);
        Assert.Equal("someviewer", timeoutOk.Value!.TargetUsername);

        var timeoutBad = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.TimeoutViewer], "bad user!", cfg, censor);
        Assert.False(timeoutBad.Success);

        var chatEmoji = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.ChatModeChange], "emoji", cfg, censor);
        Assert.True(chatEmoji.Success);
        Assert.Equal(TwitchChatMode.EmoteOnly, chatEmoji.Value!.ChatMode);

        var chatSub = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.ChatModeChange], "sub", cfg, censor);
        Assert.True(chatSub.Success);
        Assert.Equal(TwitchChatMode.SubOnly, chatSub.Value!.ChatMode);

        var adsOk = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.PlayAds], "60", cfg, censor);
        Assert.True(adsOk.Success);
        Assert.Equal(60, adsOk.Value!.AdLengthSeconds);

        var adsBad = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.PlayAds], "45", cfg, censor);
        Assert.False(adsBad.Success);

        var powerOk = ViewerInputParser.ParseForEffect(cfg.Effects[EffectIds.EndStreamOrShutdown], "shutdown", cfg, censor);
        Assert.True(powerOk.Success);
        Assert.Equal(PowerActionMode.ShutdownPc, powerOk.Value!.PowerMode);
    }

    [Fact]
    public void CloseGameEffect_ExcludesSystemAndStreamingApps()
    {
        Assert.True(TwitchSillyRewards.Effects.CloseGameEffect.IsExcludedNonGameProcess("obs64"));
        Assert.True(TwitchSillyRewards.Effects.CloseGameEffect.IsExcludedNonGameProcess("chrome"));
        Assert.True(TwitchSillyRewards.Effects.CloseGameEffect.IsExcludedNonGameProcess("discord"));
        Assert.False(TwitchSillyRewards.Effects.CloseGameEffect.IsExcludedNonGameProcess("eldenring"));
    }

    [Fact]
    public void CredentialStore_EncryptsAndRestoresClientIdAndSecret()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tsr-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var svc1 = new ConfigService(tempDir);
            svc1.Current.ClientId = "test-client-id-123";
            svc1.Current.ClientSecret = "super-secret-xyz";
            svc1.Save();

            var configJson = File.ReadAllText(Path.Combine(tempDir, "config.json"));
            Assert.DoesNotContain("super-secret-xyz", configJson);
            Assert.DoesNotContain("test-client-id-123", configJson);
            Assert.True(File.Exists(Path.Combine(tempDir, "credentials.dat")));

            var svc2 = new ConfigService(tempDir);
            Assert.Equal("test-client-id-123", svc2.Current.ClientId);
            Assert.Equal("super-secret-xyz", svc2.Current.ClientSecret);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void TwitchApiService_ShouldRequireUserInput_MatchesViewerOptions()
    {
        var effects = EffectDefaults.CreateDefaultEffects();

        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.InvertMouse]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.SwapKeys]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.FakePopupOrGoose]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.BlurScreen]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.AudioChaos]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.TimeoutViewer]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.ChatModeChange]));
        Assert.True(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.PlayAds]));

        Assert.False(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.RotateScreen]));
        Assert.False(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.CloseGame]));
        Assert.False(TwitchApiService.ShouldRequireUserInput(effects[EffectIds.MouseSensitivityChaos]));
    }

    [Fact]
    public void ScreenOverlayEffect_EmbeddedFlashbangAudio_IsPresent()
    {
        using var stream = typeof(TwitchSillyRewards.Effects.ScreenOverlayEffect).Assembly
            .GetManifestResourceStream("TwitchSillyRewards.Assets.flashbang.mp3");
        Assert.NotNull(stream);
        Assert.True(stream!.Length > 10000);
    }
}
