using System.IO;
using System.Text;
using System.Text.Json;
using TwitchSillyRewards.Effects;
using TwitchSillyRewards.Models;
using TwitchSillyRewards.Platform;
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

#if WINDOWS
    [Fact]
    public void NativeInterop_InputStruct_HasExpectedWin32Size()
    {
        int expected = Environment.Is64BitProcess ? 40 : 28;
        Assert.Equal(expected, System.Runtime.InteropServices.Marshal.SizeOf<TwitchSillyRewards.Native.NativeInterop.INPUT>());
    }
#endif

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

    [Fact]
    public void TwitchEventSubService_TryParseNotificationJson_ExtractsCostAndUserLogin()
    {
        const string json = """
        {
          "metadata": {
            "message_type": "notification"
          },
          "payload": {
            "event": {
              "id": "redemption-123",
              "user_id": "42",
              "user_login": "viewerlogin",
              "user_name": "ViewerDisplayName",
              "user_input": "Stay hydrated!",
              "redeemed_at": "2026-12-13T22:15:00Z",
              "reward": {
                "id": "reward-999",
                "title": "Hydrate",
                "cost": 500
              }
            }
          }
        }
        """;

        var parsed = TwitchEventSubService.TryParseNotificationJson(json);
        Assert.NotNull(parsed);
        Assert.Equal("redemption-123", parsed!.RedemptionId);
        Assert.Equal("reward-999", parsed.RewardId);
        Assert.Equal("Hydrate", parsed.RewardTitle);
        Assert.Equal(500, parsed.RewardCost);
        Assert.Equal("42", parsed.ViewerId);
        Assert.Equal("viewerlogin", parsed.ViewerLogin);
        Assert.Equal("ViewerDisplayName", parsed.ViewerName);
        Assert.Equal("Stay hydrated!", parsed.RawUserInput);
        Assert.Equal(DateTimeOffset.Parse("2026-12-13T22:15:00Z"), parsed.RedeemedAt);
    }

    [Fact]
    public void TwitchEventSubService_TryParseNotificationJson_ReturnsNullForNonNotification()
    {
        const string keepalive = """
        {
          "metadata": { "message_type": "session_keepalive" },
          "payload": {}
        }
        """;

        Assert.Null(TwitchEventSubService.TryParseNotificationJson(keepalive));
    }

    [Fact]
    public void RedemptionFeedService_RecordsArbitraryRedemptionsAndEvictsOldestAtCapacity()
    {
        var feed = new RedemptionFeedService(capacity: 3);

        for (int i = 1; i <= 5; i++)
        {
            feed.Record(new RedemptionEventArgs
            {
                RedemptionId = $"id-{i}",
                RewardId = $"unlinked-reward-{i}",
                RewardTitle = $"Custom Reward {i}",
                RewardCost = i * 100,
                ViewerName = $"Viewer{i}",
                ViewerLogin = $"viewer{i}",
                RawUserInput = $"msg {i}",
                RedeemedAt = new DateTimeOffset(2026, 12, 13, 22, 15, i, TimeSpan.Zero)
            });
        }

        var snapshot = feed.GetSnapshot();
        Assert.Equal(3, snapshot.Count);
        Assert.Equal(["id-3", "id-4", "id-5"], snapshot.Select(x => x.Id).ToArray());
        Assert.Equal(300, snapshot[0].Cost);
        Assert.Equal("viewer5", snapshot[2].ViewerLogin);
    }

    [Fact]
    public void RedemptionFeedService_BuildApiResponseJson_MatchesContractAndHandlesEmpty()
    {
        var feed = new RedemptionFeedService();
        var emptyJson = feed.BuildApiResponseJson("0.1.10", "channel_login", eventSubConnected: true);

        using (var doc = JsonDocument.Parse(emptyJson))
        {
            var root = doc.RootElement;
            Assert.Equal("0.1.10", root.GetProperty("appVersion").GetString());
            Assert.Equal("channel_login", root.GetProperty("broadcasterLogin").GetString());
            Assert.True(root.GetProperty("eventSubConnected").GetBoolean());
            Assert.Equal(JsonValueKind.Array, root.GetProperty("redemptions").ValueKind);
            Assert.Equal(0, root.GetProperty("redemptions").GetArrayLength());
            Assert.False(root.TryGetProperty("accessToken", out _));
            Assert.False(root.TryGetProperty("clientId", out _));
            Assert.False(root.TryGetProperty("clientSecret", out _));
        }

        feed.Record(new RedemptionEventArgs
        {
            RedemptionId = "redemption-id",
            RewardId = "reward-id",
            RewardTitle = "Hydrate",
            RewardCost = 500,
            ViewerName = "ViewerDisplayName",
            ViewerLogin = "viewerlogin",
            RawUserInput = "Optional viewer message",
            RedeemedAt = new DateTimeOffset(2026, 12, 13, 22, 15, 0, TimeSpan.Zero)
        });

        var populatedJson = feed.BuildApiResponseJson("0.1.10", "channel_login", eventSubConnected: true);
        using (var doc = JsonDocument.Parse(populatedJson))
        {
            var item = doc.RootElement.GetProperty("redemptions")[0];
            Assert.Equal("redemption-id", item.GetProperty("id").GetString());
            Assert.Equal("reward-id", item.GetProperty("rewardId").GetString());
            Assert.Equal("Hydrate", item.GetProperty("rewardTitle").GetString());
            Assert.Equal(500, item.GetProperty("cost").GetInt32());
            Assert.Equal("ViewerDisplayName", item.GetProperty("viewerName").GetString());
            Assert.Equal("viewerlogin", item.GetProperty("viewerLogin").GetString());
            Assert.Equal("Optional viewer message", item.GetProperty("userInput").GetString());
            Assert.Equal("2026-12-13T22:15:00Z", item.GetProperty("redeemedAt").GetString());
        }
    }

    [Fact]
    public async Task RedemptionFeedService_IsThreadSafeUnderConcurrentWritesAndReads()
    {
        var feed = new RedemptionFeedService(capacity: 50);

        var writers = Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                feed.Record(new RedemptionEventArgs
                {
                    RedemptionId = $"w{worker}-{i}",
                    RewardId = "r1",
                    RewardTitle = "Hydrate",
                    RewardCost = 100,
                    ViewerName = "User",
                    ViewerLogin = "user"
                });
            }
        }));

        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                var snap = feed.GetSnapshot();
                Assert.True(snap.Count <= 50);
            }
        }));

        await Task.WhenAll(writers.Concat(readers));
        Assert.Equal(50, feed.Count);
    }

    [Fact]
    public void SecretProtector_RoundTripsBytes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tsr_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var raw = Encoding.UTF8.GetBytes("{\"ClientId\":\"abc123\",\"ClientSecret\":\"sec456\"}");
            var encrypted = SecretProtector.Protect(raw, tempDir);
            Assert.NotEqual(raw, encrypted);

            var decrypted = SecretProtector.Unprotect(encrypted, tempDir);
            Assert.Equal(raw, decrypted);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(0x41, "a")]
    [InlineData(0x5A, "z")]
    [InlineData(0x30, "0")]
    [InlineData(0x39, "9")]
    [InlineData(0x20, "space")]
    [InlineData(0x1B, "Escape")]
    [InlineData(0x70, "F1")]
    [InlineData(0x7B, "F12")]
    [InlineData(0x26, "Up")]
    [InlineData(0x5B, "Super_L")]
    public void LinuxKeyMap_MapsVirtualKeysToX11Keysyms(int vk, string expectedKeysym)
    {
        Assert.Equal(expectedKeysym, LinuxKeyMap.ToX11Keysym(vk));
    }

    [Theory]
    [InlineData("gnome-shell")]
    [InlineData("Xorg")]
    [InlineData("obs")]
    [InlineData("bash")]
    [InlineData("pipewire")]
    public void CloseGameEffect_ExcludesLinuxSystemAndStreamingProcesses(string processName)
    {
        Assert.True(CloseGameEffect.IsExcludedNonGameProcess(processName));
    }

    [Fact]
    public void LinuxInputHookManager_ResetAllModifiers_DoesNotThrow()
    {
        using var manager = new LinuxInputHookManager();
        manager.AddBlockedKey(0x20);
        manager.SetSwappedKeys(0x41, 0x42);
        manager.SetMouseInversion(true, false);
        manager.SetMouseMultiplier(1.5);
        manager.ResetAllModifiers();
    }

    [Fact]
    public async Task EffectQueueService_TestCooldownAndRestart_PreventsSpamAndReplacesExisting()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tsr_qtest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var cfgService = new ConfigService(tempDir);
            var tokenStore = new TokenStore(tempDir);
            var censor = new SlurCensorService();
            var auth = new TwitchAuthService(cfgService, tokenStore);
            var api = new TwitchApiService(cfgService, auth);
            using var hooks = new LinuxInputHookManager();
            using var queue = new EffectQueueService(cfgService, api, censor, hooks)
            {
                IsQueuePaused = true,
                TestCooldown = TimeSpan.FromMilliseconds(200)
            };

            var effect = cfgService.Current.Effects[EffectIds.DisableKey];

            await queue.TriggerTestEffectAsync(effect, "Space");
            var firstId = Assert.Single(queue.PendingItems).QueueId;

            // Immediate second click within cooldown should be ignored
            await queue.TriggerTestEffectAsync(effect, "Space");
            Assert.Single(queue.PendingItems);
            Assert.Equal(firstId, queue.PendingItems[0].QueueId);

            // After cooldown elapses, clicking Test again restarts/replaces the pending test
            await Task.Delay(250);
            await queue.TriggerTestEffectAsync(effect, "R");
            var restarted = Assert.Single(queue.PendingItems);
            Assert.NotEqual(firstId, restarted.QueueId);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void BlurScreen_IsDisabledOnLinuxAndEnabledOnWindowsByDefault()
    {
        var cfg = new AppConfig();
        Assert.Equal(OperatingSystem.IsWindows(), cfg.Effects[EffectIds.BlurScreen].Enabled);
    }

    [Fact]
    public void FakePopupOrGoose_GooseOptionIsWindowsOnly()
    {
        var cfg = new AppConfig();
        var censor = new SlurCensorService();
        var effect = cfg.Effects[EffectIds.FakePopupOrGoose];

        var res = ViewerInputParser.ParseForEffect(effect, "goose", cfg, censor);
        var prompt = PromptBuilderService.BuildRewardPrompt(effect, cfg.Sounds);

        if (OperatingSystem.IsWindows())
        {
            Assert.True(res.Success);
            Assert.Equal(PopupMode.DesktopGoose, res.Value!.PopupMode);
            Assert.Contains("goose", prompt, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            Assert.False(res.Success);
            Assert.DoesNotContain("goose", prompt, StringComparison.OrdinalIgnoreCase);
        }
    }
}
