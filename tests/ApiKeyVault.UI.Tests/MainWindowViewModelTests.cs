using ApiKeyVault.Core;
using ApiKeyVault.Core.Cryptography;
using ApiKeyVault.Core.Model;
using ApiKeyVault.Core.Storage;
using ApiKeyVault.Core.Vault;
using ApiKeyVault.UI.ViewModels;

namespace ApiKeyVault.UI.Tests;

public class MainWindowViewModelTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _vaultPath;
    private readonly string _statePath;
    private readonly InMemoryDeviceKeyStore _deviceStore;
    private readonly LocalStateManager _stateManager;

    private static readonly Argon2idParameters FastKdf = new()
    {
        MemoryKiB = CryptoConstants.MinMemoryKiB,
        Iterations = CryptoConstants.MinIterations,
        Parallelism = 1
    };

    public MainWindowViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "akv_ui_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _vaultPath = Path.Combine(_tempDir, "vault.akv");
        _statePath = Path.Combine(_tempDir, "state.json");
        _deviceStore = new InMemoryDeviceKeyStore();
        _stateManager = new LocalStateManager(_statePath);
    }

    private MainWindowViewModel CreateViewModel() => new(_deviceStore, _stateManager, defaultVaultPath: _vaultPath);

    [Fact]
    public void InitialState_WhenVaultDoesNotExist_ShowsFirstRun()
    {
        var vm = CreateViewModel();
        Assert.True(vm.IsFirstRun);
        Assert.False(vm.IsUnlocked);
        Assert.False(vm.IsLocked);
        Assert.StartsWith("v", vm.AppVersionText);
        Assert.Matches(@"^v\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", vm.AppVersionText);
        Assert.DoesNotContain('+', vm.AppVersionText);
    }

    [Fact]
    public void CreateVault_TransitionsToUnlocked()
    {
        var vm = CreateViewModel();
        vm.FirstRunVaultPath = _vaultPath;
        vm.FirstRunPassphrase = "test-passphrase-123";
        vm.FirstRunConfirmPassphrase = "test-passphrase-123";

        vm.CreateVaultCommand.Execute(null);

        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsFirstRun);
        Assert.False(vm.IsLocked);
        Assert.True(vm.IsRecoveryDialogOpen);
        Assert.True(vm.IsRecoveryCodeStep);
        Assert.NotNull(vm.RecoveryCode);
        Assert.True(File.Exists(_vaultPath));
    }

    [Fact]
    public void LockAndUnlock_Flow()
    {
        VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);

        var vm = CreateViewModel();
        // By default should unlock via device store
        Assert.True(vm.IsUnlocked);

        // Lock
        vm.LockCommand.Execute(null);
        Assert.False(vm.IsUnlocked);
        Assert.True(vm.IsLocked);

        // Unlock with wrong passphrase
        vm.UnlockPassphrase = "wrong-pass";
        vm.UnlockCommand.Execute(null);
        Assert.False(vm.IsUnlocked);
        Assert.NotNull(vm.UnlockErrorMessage);

        // Unlock with correct passphrase
        vm.UnlockPassphrase = "test-pass";
        vm.UnlockCommand.Execute(null);
        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsLocked);
    }

    [Fact]
    public void Entries_SearchAndFiltering()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        var session = createResult.Session;

        session.AddEntry("openai", "personal-dev", "demo-openai-key-dev");
        session.AddEntry("anthropic", "claude-code", "demo-anthropic-key-code");
        session.AddEntry("openai", "work-prod", "demo-openai-key-prod", expires: DateTimeOffset.UtcNow.AddDays(5)); // due!
        session.Dispose();

        var vm = CreateViewModel();
        Assert.True(vm.IsUnlocked);
        Assert.Equal(3, vm.TotalKeysCount);
        Assert.Equal(1, vm.AttentionCount);
        Assert.Equal(1, vm.ProductionCount);
        Assert.Equal(1, vm.DevelopmentCount);

        // Search text filter
        vm.SearchText = "claude";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("anthropic/claude-code", vm.FilteredEntries[0].Address);

        // Clear search
        vm.SearchText = "";
        Assert.Equal(3, vm.FilteredEntries.Count);

        // Attention filter
        vm.SelectedFilter = "attention";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("openai/work-prod", vm.FilteredEntries[0].Address);

        // Production filter
        vm.SelectedFilter = "production";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("openai/work-prod", vm.FilteredEntries[0].Address);

        // Development filter
        vm.SelectedFilter = "development";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("openai/personal-dev", vm.FilteredEntries[0].Address);

        // Provider filter
        vm.SelectedFilter = "openai";
        Assert.Equal(2, vm.FilteredEntries.Count);
    }

    [Fact]
    public void RevealAndCopy_Operations()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("openai", "test-key", "secret-value-123");
        createResult.Session.AddEntry("openai", "short-key", "short-12345"); // 11 chars (< 12)
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        var longEntry = vm.FilteredEntries.Single(e => e.Name == "test-key");
        var shortEntry = vm.FilteredEntries.Single(e => e.Name == "short-key");

        vm.SelectedEntry = longEntry;
        Assert.False(vm.IsSecretRevealed);
        Assert.False(vm.IsSecretPeeking);
        Assert.False(vm.IsSecretVisible);
        Assert.Equal("se••••••••23", vm.RevealedSecret);

        // Reveal (10s toggle)
        vm.ToggleRevealSecretCommand.Execute(null);
        Assert.True(vm.IsSecretRevealed);
        Assert.True(vm.IsSecretVisible);
        Assert.Equal("secret-value-123", vm.RevealedSecret);

        // Toggle back
        vm.ToggleRevealSecretCommand.Execute(null);
        Assert.False(vm.IsSecretRevealed);
        Assert.False(vm.IsSecretVisible);
        Assert.Equal("se••••••••23", vm.RevealedSecret);

        // Peek (hold-to-reveal)
        vm.BeginPeekSecretCommand.Execute(null);
        Assert.True(vm.IsSecretPeeking);
        Assert.True(vm.IsSecretVisible);
        Assert.Equal("secret-value-123", vm.RevealedSecret);

        vm.EndPeekSecretCommand.Execute(null);
        Assert.False(vm.IsSecretPeeking);
        Assert.False(vm.IsSecretVisible);
        Assert.Equal("se••••••••23", vm.RevealedSecret);

        // Short entry (< 12 chars) hides all characters when not peeking/revealed
        vm.SelectedEntry = shortEntry;
        Assert.Equal(SecretMasker.FullMask, vm.RevealedSecret);
        vm.BeginPeekSecretCommand.Execute(null);
        Assert.Equal("short-12345", vm.RevealedSecret);
        vm.LockCommand.Execute(null);
        Assert.False(vm.IsSecretPeeking);
        Assert.Equal(SecretMasker.FullMask, vm.RevealedSecret);
    }

    [Fact]
    public void AddKeyDialog_CreatesNewKeySuccessfully()
    {
        VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);

        var vm = CreateViewModel();
        Assert.True(vm.IsUnlocked);
        Assert.Equal(0, vm.TotalKeysCount);

        // Open Add Key Dialog
        vm.OpenAddKeyDialogCommand.Execute(null);
        Assert.True(vm.IsAddKeyDialogOpen);
        Assert.False(vm.KeyDialogIsEditing);

        // Fill out fields
        vm.KeyDialogAddress = "stripe/live";
        vm.KeyDialogSecret = "demo-stripe-secret-999";
        vm.KeyDialogComment = "Primary billing key";
        vm.KeyDialogExpiryDays = 90;

        // Save
        vm.SaveKeyDialogCommand.Execute(null);

        Assert.False(vm.IsAddKeyDialogOpen);
        Assert.Equal(1, vm.TotalKeysCount);
        Assert.NotNull(vm.SelectedEntry);
        Assert.Equal("stripe/live", vm.SelectedEntry.Address);
        Assert.Equal("Primary billing key", vm.SelectedEntry.Comment);
    }

    [Fact]
    public void EditKeyDialog_UpdatesKeySuccessfully()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("openai", "prod", "old-secret-123", "Old comment");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.True(vm.IsUnlocked);
        Assert.NotNull(vm.SelectedEntry);

        // Open Edit Key Dialog
        vm.OpenEditKeyDialogCommand.Execute(null);
        Assert.True(vm.IsAddKeyDialogOpen);
        Assert.True(vm.KeyDialogIsEditing);
        Assert.Equal("openai/prod", vm.KeyDialogAddress);

        // Edit comment and rotate secret
        vm.KeyDialogComment = "Updated billing comment";
        vm.KeyDialogSecret = "new-rotated-secret-456";

        // Save
        vm.SaveKeyDialogCommand.Execute(null);

        Assert.False(vm.IsAddKeyDialogOpen);
        Assert.Equal("Updated billing comment", vm.SelectedEntry.Comment);
        Assert.Equal("new-rotated-secret-456", vm.SelectedEntry.Entry.Secret);
    }

    [Fact]
    public void EditKeyDialog_UpdatesProviderInAddress()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("giutlab", "personal/dev", "glpat-secret-123456");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.Equal("giutlab/personal/dev", vm.SelectedEntry!.Address);

        vm.OpenEditKeyDialogCommand.Execute(null);
        vm.KeyDialogAddress = "gitlab/personal/dev";
        vm.SaveKeyDialogCommand.Execute(null);

        Assert.False(vm.IsAddKeyDialogOpen);
        Assert.Equal("gitlab/personal/dev", vm.SelectedEntry!.Address);
        Assert.Equal("gitlab", vm.SelectedEntry.Provider);
        Assert.Equal("GitLab", vm.SelectedEntry.ProviderDisplayName);

        var reloaded = CreateViewModel();
        Assert.Equal("gitlab/personal/dev", reloaded.SelectedEntry!.Address);
    }

    [Fact]
    public void AddKeyDialog_WithCalendarExpirationDate_AndPresetShortcuts()
    {
        VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);

        var vm = CreateViewModel();
        vm.OpenAddKeyDialogCommand.Execute(null);

        vm.KeyDialogAddress = "github/pat";
        vm.KeyDialogSecret = "demo-github-token-998877";
        vm.KeyDialogComment = "CI Token";

        // Initially null (optional expiry)
        Assert.Null(vm.KeyDialogExpiresDate);

        // Test preset +30d
        vm.SetExpirationDaysCommand.Execute("30");
        Assert.NotNull(vm.KeyDialogExpiresDate);
        Assert.Equal(DateTime.Today.AddDays(30), vm.KeyDialogExpiresDate.Value.Date);

        // Test clear
        vm.ClearExpirationDateCommand.Execute(null);
        Assert.Null(vm.KeyDialogExpiresDate);

        // Set specific calendar date
        var targetDate = DateTime.Today.AddDays(60);
        vm.KeyDialogExpiresDate = targetDate;

        vm.SaveKeyDialogCommand.Execute(null);

        Assert.Equal(1, vm.TotalKeysCount);
        Assert.NotNull(vm.SelectedEntry);
        Assert.NotNull(vm.SelectedEntry.Entry.Expires);
        Assert.Equal(targetDate, vm.SelectedEntry.Entry.Expires.Value.LocalDateTime.Date);
    }

    [Fact]
    public void EditKeyDialog_LoadsAndClearsExpirationDate()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        var initialExpiry = DateTimeOffset.UtcNow.AddDays(45);
        createResult.Session.AddEntry("slack", "bot-token", "demo-slack-token-554433", expires: initialExpiry);
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.NotNull(vm.SelectedEntry);

        // Open edit dialog
        vm.OpenEditKeyDialogCommand.Execute(null);
        Assert.NotNull(vm.KeyDialogExpiresDate);
        Assert.Equal(initialExpiry.LocalDateTime.Date, vm.KeyDialogExpiresDate.Value.Date);

        // Clear expiration date
        vm.ClearExpirationDateCommand.Execute(null);
        Assert.Null(vm.KeyDialogExpiresDate);

        vm.SaveKeyDialogCommand.Execute(null);

        Assert.Null(vm.SelectedEntry.Entry.Expires);
        Assert.Null(vm.SelectedEntry.Entry.ReviewBy);
    }

    [Fact]
    public void RecentVaults_SelectionAndRemoval()
    {
        var state = _stateManager.Load();
        string vault1 = Path.Combine(_tempDir, "v1.akv");
        string vault2 = Path.Combine(_tempDir, "v2.akv");
        state.Settings.AddRecentVault(vault1);
        state.Settings.AddRecentVault(vault2);
        _stateManager.Save(state);

        var vm = CreateViewModel();
        Assert.Contains(vm.RecentVaults, r => r.FullPath == vault1);
        Assert.Contains(vm.RecentVaults, r => r.FullPath == vault2);

        // Select vault1
        var item1 = vm.RecentVaults.First(r => r.FullPath == vault1);
        vm.SelectRecentVaultCommand.Execute(item1);
        Assert.Equal(vault1, vm.TargetVaultPath);

        // Remove vault2
        var item2 = vm.RecentVaults.First(r => r.FullPath == vault2);
        vm.RemoveRecentVaultCommand.Execute(item2);
        Assert.DoesNotContain(vm.RecentVaults, r => r.FullPath == vault2);
    }

    [Fact]
    public void FirstRun_PathSynchronization()
    {
        var vm = CreateViewModel();
        vm.FirstRunDirectory = @"C:\TestDirectory";
        vm.FirstRunFileName = "custom.akv";

        Assert.Equal(@"C:\TestDirectory\custom.akv", vm.FirstRunVaultPath);
    }

    [Fact]
    public void PassphraseStrength_CalculatesScoreCorrectly()
    {
        var vm = CreateViewModel();
        vm.FirstRunPassphrase = "abc";
        Assert.Equal(1, vm.PassphraseStrengthScore);
        Assert.True(vm.IsStrengthBar1Active);
        Assert.False(vm.IsStrengthBar2Active);

        vm.FirstRunPassphrase = "P@ssw0rd123456789!SafeKeyVault";
        Assert.Equal(4, vm.PassphraseStrengthScore);
        Assert.True(vm.IsStrengthBar4Active);
    }

    [Fact]
    public async Task TestKey_ForUnsupportedProvider_DoesNotMarkKeyFailing()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("aws", "s3-access", "demo-aws-secret");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.NotNull(vm.SelectedEntry);
        Assert.False(vm.SelectedEntry.IsTestSupported);

        await vm.TestSelectedEntryCommand.ExecuteAsync(null);

        Assert.Null(vm.SelectedEntry.Entry.LastTest);
        Assert.Equal(KeyStatus.Ok, vm.SelectedEntry.Status);
        Assert.Equal(0, vm.AttentionCount);
        Assert.Equal("No automated test", vm.SelectedEntry.TestStatusDescription);
    }

    [Fact]
    public async Task RecoveryCode_Regenerate_RequiresPassphrase_RevokesOldCode_AndVerifiesGroup()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        string oldCode = createResult.RecoveryCode;
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.True(vm.IsUnlocked);

        // Step 1: wrong passphrase is rejected and nothing changes
        vm.OpenRecoveryDialogCommand.Execute(null);
        Assert.True(vm.IsRecoveryDialogOpen);
        Assert.True(vm.IsRecoveryConfirmStep);
        vm.RecoveryPassphrase = "wrong-pass";
        await vm.RegenerateRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsRecoveryConfirmStep);
        Assert.NotNull(vm.RecoveryErrorMessage);
        using (VaultManager.OpenWithRecovery(_vaultPath, oldCode, new InMemoryDeviceKeyStore(), _stateManager)) { }

        // Step 2: correct passphrase issues a new code and revokes the old one
        vm.RecoveryPassphrase = "test-pass";
        await vm.RegenerateRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsRecoveryCodeStep);
        string newCode = vm.RecoveryCode!;
        Assert.NotEqual(oldCode, newCode);
        Assert.Empty(vm.RecoveryPassphrase);
        Assert.ThrowsAny<Exception>(() => VaultManager.OpenWithRecovery(_vaultPath, oldCode, new InMemoryDeviceKeyStore(), _stateManager));
        using (VaultManager.OpenWithRecovery(_vaultPath, newCode, new InMemoryDeviceKeyStore(), _stateManager)) { }

        // The code step can't be dismissed until a group is typed back correctly
        vm.CancelRecoveryDialogCommand.Execute(null);
        Assert.True(vm.IsRecoveryDialogOpen);
        vm.RecoveryCheckInput = "XXXX";
        vm.FinishRecoveryDialogCommand.Execute(null);
        Assert.True(vm.IsRecoveryDialogOpen);

        string expected = CrockfordBase32.GetGroups(newCode)[vm.RecoveryCheckGroupNumber - 1];
        vm.RecoveryCheckInput = expected.ToLowerInvariant();
        Assert.True(vm.IsRecoveryCheckValid);
        vm.FinishRecoveryDialogCommand.Execute(null);
        Assert.False(vm.IsRecoveryDialogOpen);
        Assert.Null(vm.RecoveryCode);
    }

    [Fact]
    public async Task UnlockWithRecoveryCode_SetsNewPassphrase_AndEnrolsDevice()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "forgotten-pass", "OLD-PC", FastKdf, _deviceStore, _stateManager);
        string recoveryCode = createResult.RecoveryCode;
        createResult.Session.Dispose();

        // A different machine: nothing enrolled, so the app starts on the lock screen
        var newDeviceStore = new InMemoryDeviceKeyStore();
        var vm = new MainWindowViewModel(newDeviceStore, _stateManager, defaultVaultPath: _vaultPath);
        Assert.True(vm.IsLocked);

        vm.SetUnlockModeCommand.Execute("recovery");
        Assert.True(vm.IsRecoveryUnlockMode);

        // Malformed code
        vm.RecoveryUnlockCode = "not-a-code";
        vm.RecoveryNewPassphrase = vm.RecoveryConfirmPassphrase = "brand-new-pass";
        await vm.UnlockWithRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsLocked);
        Assert.NotNull(vm.UnlockErrorMessage);

        // Well-formed code for a different vault
        vm.RecoveryUnlockCode = CrockfordBase32.GenerateRecoveryCode();
        await vm.UnlockWithRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsLocked);
        Assert.Contains("didn't open", vm.UnlockErrorMessage);

        // Mismatched new passphrases
        vm.RecoveryUnlockCode = recoveryCode.ToLowerInvariant();
        vm.RecoveryConfirmPassphrase = "typo";
        await vm.UnlockWithRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsLocked);

        // Correct code + matching passphrases
        vm.RecoveryConfirmPassphrase = "brand-new-pass";
        await vm.UnlockWithRecoveryCodeCommand.ExecuteAsync(null);
        Assert.True(vm.IsUnlocked);
        Assert.False(vm.IsRecoveryUnlockMode);
        Assert.Empty(vm.RecoveryUnlockCode);

        // Device was enrolled during recovery before locking
        using (var deviceSession = VaultManager.OpenWithDevice(_vaultPath, newDeviceStore, _stateManager))
        {
            Assert.True(deviceSession.IsDeviceEnrolled);
        }

        // Locking removes the device key from this machine
        vm.LockCommand.Execute(null);
        Assert.Throws<VaultAccessDeniedException>(() => VaultManager.OpenWithDevice(_vaultPath, newDeviceStore, _stateManager));

        using (VaultManager.OpenWithPassphrase(_vaultPath, "brand-new-pass", new InMemoryDeviceKeyStore(), _stateManager)) { }
        Assert.ThrowsAny<Exception>(() => VaultManager.OpenWithPassphrase(_vaultPath, "forgotten-pass", new InMemoryDeviceKeyStore(), _stateManager));
    }

    [Fact]
    public void CompromisedStatus_And_Toggle_Works()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("anthropic", "intent-key", "sk-ant-test-123");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.NotNull(vm.SelectedEntry);
        Assert.False(vm.SelectedEntry.IsCompromised);
        Assert.Equal(KeyStatus.Ok, vm.SelectedEntry.Status);
        Assert.Equal(0, vm.AttentionCount);

        // Toggle Compromised
        vm.ToggleSelectedEntryCompromisedCommand.Execute(null);
        Assert.True(vm.SelectedEntry.IsCompromised);
        Assert.Equal(KeyStatus.Compromised, vm.SelectedEntry.Status);
        Assert.Equal("compromised", vm.SelectedEntry.StatusText);
        Assert.Equal(1, vm.AttentionCount);

        // Toggle off
        vm.ToggleSelectedEntryCompromisedCommand.Execute(null);
        Assert.False(vm.SelectedEntry.IsCompromised);
        Assert.Equal(KeyStatus.Ok, vm.SelectedEntry.Status);
        Assert.Equal(0, vm.AttentionCount);
    }

    [Fact]
    public void RevokedStatus_PreservesKey_And_DistinctFromDelete()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("openai", "personal-key", "sk-proj-test-456");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.NotNull(vm.SelectedEntry);
        Assert.False(vm.SelectedEntry.IsRevoked);
        Assert.Equal("Revoke Key", vm.SelectedEntry.RevokeButtonText);

        // Revoke key (does NOT delete)
        vm.ToggleSelectedEntryRevokedCommand.Execute(null);
        Assert.True(vm.SelectedEntry.IsRevoked);
        Assert.Equal(KeyStatus.Revoked, vm.SelectedEntry.Status);
        Assert.Equal("revoked", vm.SelectedEntry.StatusText);
        Assert.Equal("Restore Key", vm.SelectedEntry.RevokeButtonText);
        Assert.Equal(1, vm.TotalKeysCount); // Still preserved in vault!

        // Restore key
        vm.ToggleSelectedEntryRevokedCommand.Execute(null);
        Assert.False(vm.SelectedEntry.IsRevoked);
        Assert.Equal(KeyStatus.Ok, vm.SelectedEntry.Status);

        // Delete permanently removes it
        vm.DeleteSelectedEntryCommand.Execute(null);
        Assert.Equal(0, vm.TotalKeysCount);
        Assert.Empty(vm.FilteredEntries);
    }

    [Fact]
    public void DynamicTags_IntentAndPersonal_And_TagFiltering()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.AddEntry("anthropic", "dev/intent", "key-1", tags: ["intent"]);
        createResult.Session.AddEntry("gitlab", "dev/personal", "key-2", tags: ["personal"]);
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.Equal(2, vm.TotalKeysCount);

        // TagFilters populated
        Assert.Contains(vm.TagFilters, t => t.Tag == "intent" && t.Count == 1);
        Assert.Contains(vm.TagFilters, t => t.Tag == "personal" && t.Count == 1);

        // Filter by tag:intent
        vm.SelectedFilter = "tag:intent";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("anthropic/dev/intent", vm.FilteredEntries[0].Address);

        // Filter by tag:personal
        vm.SelectedFilter = "tag:personal";
        Assert.Single(vm.FilteredEntries);
        Assert.Equal("gitlab/dev/personal", vm.FilteredEntries[0].Address);
    }

    [Fact]
    public void AddKeyDialog_SupportsTagsAndCompromisedFlag()
    {
        VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        var vm = CreateViewModel();

        vm.OpenAddKeyDialogCommand.Execute(null);
        vm.KeyDialogAddress = "openai/intent";
        vm.KeyDialogSecret = "sk-intent-secret-777";
        vm.KeyDialogTags = "intent, personal";
        vm.KeyDialogIsCompromised = true;

        vm.SaveKeyDialogCommand.Execute(null);

        Assert.Equal(1, vm.TotalKeysCount);
        Assert.NotNull(vm.SelectedEntry);
        Assert.True(vm.SelectedEntry.IsCompromised);
        Assert.Equal(KeyStatus.Compromised, vm.SelectedEntry.Status);
        Assert.Contains("intent", vm.SelectedEntry.Tags);
        Assert.Contains("personal", vm.SelectedEntry.Tags);
    }

    [Fact]
    public void DetectedTags_MultiSlice_BadgesAndExcludesPureNumbers()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager);
        // Multi-slice: anthropic/dev/intent with comment "#2 counter"
        createResult.Session.AddEntry("anthropic", "dev/intent", "sec-1", comment: "Testing key #2");
        createResult.Session.Dispose();

        var vm = CreateViewModel();
        Assert.Single(vm.FilteredEntries);
        var item = vm.FilteredEntries[0];

        // Should detect 'dev' and 'intent', but NOT '2'
        Assert.Contains("dev", item.Tags);
        Assert.Contains("intent", item.Tags);
        Assert.DoesNotContain("2", item.Tags);

        // Badges: intent should be sorted ahead of dev
        Assert.Equal(2, item.TagBadges.Count);
        Assert.Equal("intent", item.TagBadges[0].Name);
        Assert.Equal("#intent", item.TagBadges[0].DisplayText);
        Assert.Equal("dev", item.TagBadges[1].Name);
        Assert.Equal("#dev", item.TagBadges[1].DisplayText);

        // Visible badges
        Assert.Equal(2, item.VisibleTagBadges.Count);
        Assert.False(item.HasOverflowTags);
    }

    [Fact]
    public void PassphraseUnlock_EnrolsUnenrolledDevice_AndLockRemovesDeviceKey()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "CREATOR-PC", FastKdf, _deviceStore, _stateManager);
        createResult.Session.Dispose();

        // Simulate a new device that has no credential for this vault yet
        var freshStore = new InMemoryDeviceKeyStore();
        var vm = new MainWindowViewModel(freshStore, _stateManager, defaultVaultPath: _vaultPath);

        Assert.True(vm.IsLocked);
        Assert.False(vm.IsTargetDeviceEnrolled);
        Assert.True(vm.ShowEnrolDeviceCheckbox);
        Assert.True(vm.EnrolDeviceOnUnlock);
        Assert.Contains("isn't enrolled", vm.LockScreenEnrollmentNotice);

        // Unlock without enrolling first -> stays unenrolled
        vm.EnrolDeviceOnUnlock = false;
        vm.UnlockPassphrase = "test-pass";
        vm.UnlockCommand.Execute(null);
        Assert.True(vm.IsUnlocked);
        Assert.Null(freshStore.Get(VaultFileFormat.ParseContainer(File.ReadAllBytes(_vaultPath)).Header.VaultId));

        vm.LockCommand.Execute(null);
        Assert.True(vm.IsLocked);
        Assert.False(vm.IsTargetDeviceEnrolled);

        // Unlock with EnrolDeviceOnUnlock = true -> enrolls this device
        vm.EnrolDeviceOnUnlock = true;
        vm.UnlockPassphrase = "test-pass";
        vm.UnlockCommand.Execute(null);
        Assert.True(vm.IsUnlocked);

        // Next launch (closed without locking) auto-unlocks silently
        var relaunchedVm = new MainWindowViewModel(freshStore, _stateManager, defaultVaultPath: _vaultPath);
        Assert.True(relaunchedVm.IsUnlocked);
        Assert.False(relaunchedVm.IsLocked);

        // Explicit Lock removes the local device key and requires passphrase again even after relaunch
        relaunchedVm.LockCommand.Execute(null);
        Assert.True(relaunchedVm.IsLocked);
        Assert.False(relaunchedVm.IsTargetDeviceEnrolled);
        Assert.True(relaunchedVm.ShowEnrolDeviceCheckbox);

        var afterLockVm = new MainWindowViewModel(freshStore, _stateManager, defaultVaultPath: _vaultPath);
        Assert.True(afterLockVm.IsLocked);
        Assert.False(afterLockVm.IsUnlocked);

        // Re-unlocking with passphrase re-enrols without creating duplicate device entries
        afterLockVm.UnlockPassphrase = "test-pass";
        afterLockVm.UnlockCommand.Execute(null);
        Assert.True(afterLockVm.IsUnlocked);
    }

    [Fact]
    public void RemovedDevice_ShowsNotice_AndReEnrolsOnPassphraseUnlock()
    {
        var createResult = VaultManager.CreateVault(_vaultPath, "test-pass", "ADMIN-PC", FastKdf, _deviceStore, _stateManager);
        using (var adminSession = createResult.Session)
        {
            var removedStore = new InMemoryDeviceKeyStore();
            var removedKey = CryptoPrimitives.GenerateRandomBytes(32);
            adminSession.EnrolDevice("LAPTOP-02", removedKey);
            var reg = adminSession.Payload.LockboxRegistry.Single(r => r.Name == "LAPTOP-02");
            removedStore.Set(adminSession.Header.VaultId, new DeviceSecret(reg.LockboxId, removedKey, Convert.FromBase64String(adminSession.Payload.IdentitySecret)));

            // Remove LAPTOP-02 from another device
            adminSession.RemoveDevices(["LAPTOP-02"]);

            var vm = new MainWindowViewModel(removedStore, _stateManager, defaultVaultPath: _vaultPath);
            Assert.True(vm.IsLocked);
            Assert.False(vm.IsTargetDeviceEnrolled);
            Assert.Contains("removed from this vault", vm.LockScreenEnrollmentNotice);

            // Unlocking with passphrase re-enrols this device
            vm.UnlockPassphrase = "test-pass";
            vm.UnlockCommand.Execute(null);
            Assert.True(vm.IsUnlocked);

            var relaunched = new MainWindowViewModel(removedStore, _stateManager, defaultVaultPath: _vaultPath);
            Assert.True(relaunched.IsUnlocked);
        }
    }

    [Fact]
    public void AccessDialog_ListsDevices_RenamesCurrent_AndRemovesSelected()
    {
        VaultManager.CreateVault(_vaultPath, "test-pass", "MAIN-PC", FastKdf, _deviceStore, _stateManager).Session.Dispose();

        // Simulate two additional devices enrolling from their own credential stores
        var laptopStore = new InMemoryDeviceKeyStore();
        using (var laptopSession = VaultManager.OpenWithPassphrase(_vaultPath, "test-pass", laptopStore, _stateManager))
        {
            laptopSession.EnrolDevice("LAPTOP-02");
        }
        using (var oldSession = VaultManager.OpenWithPassphrase(_vaultPath, "test-pass", new InMemoryDeviceKeyStore(), _stateManager))
        {
            oldSession.EnrolDevice("OLD-SURFACE");
        }

        var vm = CreateViewModel();
        Assert.True(vm.IsUnlocked);
        Assert.Equal("3 devices", vm.DeviceCountText);

        vm.OpenAccessDialogCommand.Execute(null);
        Assert.True(vm.IsAccessDialogOpen);
        Assert.Equal(3, vm.AccessDevices.Count);
        Assert.True(vm.HasCurrentDevice);
        Assert.False(vm.HasNoOtherDevices);

        var current = vm.AccessDevices.Single(d => d.IsCurrentDevice);
        Assert.Equal("MAIN-PC", current.Name);
        Assert.False(current.CanRemove);

        // Rename current device
        vm.AccessRenameDeviceInput = "DESK-01";
        vm.RenameCurrentDeviceCommand.Execute(null);
        Assert.Null(vm.AccessErrorMessage);
        Assert.Contains(vm.AccessDevices, d => d.IsCurrentDevice && d.Name == "DESK-01");

        // Remove the two other devices together
        foreach (var d in vm.AccessDevices.Where(d => d.CanRemove))
        {
            d.IsSelected = true;
        }
        Assert.True(vm.HasSelectedDevicesToRemove);

        vm.RequestRemoveSelectedDevicesCommand.Execute(null);
        Assert.True(vm.IsRemoveDevicesConfirmVisible);

        vm.ConfirmRemoveDevicesCommand.Execute(null);
        Assert.False(vm.IsRemoveDevicesConfirmVisible);
        Assert.Single(vm.AccessDevices);
        Assert.True(vm.HasNoOtherDevices);
        Assert.Equal("1 device", vm.DeviceCountText);

        // Removed device can no longer open the vault, while DESK-01 still can
        Assert.Throws<VaultAccessDeniedException>(() => VaultManager.OpenWithDevice(_vaultPath, laptopStore, _stateManager));
        using var check = VaultManager.OpenWithDevice(_vaultPath, _deviceStore, _stateManager);
        Assert.Equal("DESK-01", check.CurrentDeviceName);
    }

    [Fact]
    public async Task AccessDialog_ChangePassphrase_ValidatesAndRotates()
    {
        VaultManager.CreateVault(_vaultPath, "old-pass-123", "MAIN-PC", FastKdf, _deviceStore, _stateManager).Session.Dispose();

        var vm = CreateViewModel();
        vm.OpenAccessDialogCommand.Execute(null);
        vm.ToggleChangePassphraseCommand.Execute(null);
        Assert.True(vm.IsChangePassphraseOpen);

        // Wrong current passphrase
        vm.AccessCurrentPassphrase = "wrong-pass";
        vm.AccessNewPassphrase = "new-pass-456";
        vm.AccessConfirmPassphrase = "new-pass-456";
        await vm.ChangePassphraseCommand.ExecuteAsync(null);
        Assert.Contains("incorrect", vm.AccessErrorMessage);
        Assert.Empty(vm.AccessCurrentPassphrase);

        // Valid passphrase change
        vm.AccessCurrentPassphrase = "old-pass-123";
        vm.AccessNewPassphrase = "new-pass-456";
        vm.AccessConfirmPassphrase = "new-pass-456";
        await vm.ChangePassphraseCommand.ExecuteAsync(null);

        Assert.Null(vm.AccessErrorMessage);
        Assert.False(vm.IsChangePassphraseOpen);
        Assert.Empty(vm.AccessNewPassphrase);
        Assert.Empty(vm.AccessConfirmPassphrase);

        Assert.Throws<VaultAccessDeniedException>(() => VaultManager.OpenWithPassphrase(_vaultPath, "old-pass-123", new InMemoryDeviceKeyStore(), _stateManager));
        using var opened = VaultManager.OpenWithPassphrase(_vaultPath, "new-pass-456", new InMemoryDeviceKeyStore(), _stateManager);
        Assert.NotNull(opened);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, true);
            }
        }
        catch { }
    }
}
