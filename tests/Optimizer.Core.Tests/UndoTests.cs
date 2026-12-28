using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Undo in the cases that went wrong before: removed tweaks, plan switches, keys that existed, value types.</summary>
public class UndoTests
{
    private static readonly Facts Facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("system.laptop", false);
    private static readonly ApplyOptions Options = new() { ExpertMode = true, ContinueWithoutRestorePoint = true };

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) => new()
    {
        Id = id,
        Category = "Test",
        Hidden = true,
        Impact = new ImpactInfo { Gaming = 0, Basis = "situational", Effect = ["none"] },
        Actions = [.. actions],
    };

    private static RegistryAction Reg(string path, string name, object value, string kind = "dword", string? removeKeyOnUndo = null) => new()
    {
        Hive = Hive.Machine, Path = path, Name = name, Kind = kind, Value = JsonSerializer.SerializeToElement(value), RemoveKeyOnUndo = removeKeyOnUndo,
    };

    /// <summary>
    /// Windows' protection driver for user choices keeps administrators from deleting some keys (Policies\Microsoft\Dsh), also
    /// one Tunero created. The value is gone, and an empty key does nothing: the undo is complete. Where the key itself is
    /// the setting (the classic context menu), it is not.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyKeyThatWindowsKeepsLeavesTheUndoCompleteUnlessTheKeyIsTheSetting(bool keyMatters)
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\Test\Kept";
        RegistryValue.Write(fx.Registry, Hive.Machine, @"SOFTWARE\Test", "Other", "dword", "1");
        var t = Tweak("test.kept", Reg(path, "Off", 1, removeKeyOnUndo: keyMatters ? path : null));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);

        using (DenyDelete(fx.Registry, path))
        {
            Assert.Equal(!keyMatters, fx.Engine.Revert(t).Success);
            Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, path, "Off").Existed);
            Assert.Equal(keyMatters, fx.Store.Exists(t.Id));
        }
        // Once the key can go, the change that was left on the Changes page is undone completely.
        if (!keyMatters) return;
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.DoesNotContain(path, fx.Registry.Keys().Select(k => k[(k.IndexOf('\\') + 1)..]));
    }

    private static DenyDeleteScope DenyDelete(IRegistryRoots roots, string path) => new(roots, path);

    /// <summary>A key of the sandbox that its owner cannot delete until this is disposed.</summary>
    private sealed class DenyDeleteScope : IDisposable
    {
        private readonly RegistryKey _key;
        private readonly RegistryAccessRule _rule = new(WindowsIdentity.GetCurrent().User!, RegistryRights.Delete, AccessControlType.Deny);

        public DenyDeleteScope(IRegistryRoots roots, string path)
        {
            string name;
            using (var key = roots.Open(Hive.Machine, path, writable: false)) name = key!.Name[(key.Name.IndexOf('\\') + 1)..];
            _key = Registry.CurrentUser.OpenSubKey(name, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions)!;
            Change(s => s.AddAccessRule(_rule));
        }

        public void Dispose()
        {
            Change(s => s.RemoveAccessRule(_rule));
            _key.Dispose();
        }

        private void Change(Action<RegistrySecurity> change)
        {
            var security = _key.GetAccessControl(AccessControlSections.Access);
            change(security);
            _key.SetAccessControl(security);
        }
    }

    /// <summary>
    /// A newer catalog version asks for another value under the same target: the value the app wrote is still there, so
    /// this is not a reset by Windows (no drift notice), and undo still restores the original.
    /// </summary>
    [Fact]
    public async Task NewValueInTheCatalogIsNotDrift()
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\Test\Drift";
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "Level", "dword", "0");
        await fx.Engine.ApplyAsync(Tweak("test.level", Reg(path, "Level", 1)), Facts, Options);

        var newer = Tweak("test.level", Reg(path, "Level", 2));
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(newer, Facts));

        // Windows resets it: that is drift.
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "Level", "dword", "0");
        Assert.Equal(TweakState.RevertedByWindows, fx.Engine.DetectState(newer, Facts));
    }

    /// <summary>A task that an update or its app removed since has nothing to restore: the undo succeeds and does not bring it back.</summary>
    [Fact]
    public async Task ATaskRemovedSinceTheChangeStaysRemoved()
    {
        using var fx = new EngineFixture();
        const string path = @"\Vendor\Updater";
        fx.Tasks.Enabled[path] = true;
        var tweak = Tweak("test.task", new ScheduledTaskAction { Path = path, Enabled = false });
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(tweak, Facts, Options)).Outcome);
        Assert.False(fx.Tasks.Enabled[path]);

        fx.Tasks.Enabled.Remove(path);
        var undo = fx.Engine.Revert(tweak);
        Assert.True(undo.Success, string.Join("; ", undo.Errors));
        Assert.Empty(fx.Tasks.Enabled);
        Assert.Null(fx.Store.Get(tweak.Id));
    }

    /// <summary>
    /// "Telemetry to minimum" turns off tasks that a newer Windows no longer has: the list of values read "now: Unknown, new:
    /// Disabled" for them. A task or a service that is not there says so, and that nothing happens to it.
    /// </summary>
    [Fact]
    public void WhatThisPcDoesNotHaveIsNoChange()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Enabled[@"\Vendor\Here"] = true;
        var tweak = Tweak("test.task", new ScheduledTaskAction { Path = @"\Vendor\Here" }, new ScheduledTaskAction { Path = @"\Vendor\Gone" }, new ServiceAction { Name = "Gone", StartType = ServiceStart.Disabled });
        var lines = fx.Engine.Preview(tweak);
        string[] Shown(string lang) => [.. lines.Select(l => $"{Docs.Labels.Current.Display(lang, l.Before)} > {Docs.Labels.Current.Display(lang, l.After)}")];
        Assert.Equal(["Enabled > Disabled", "not on this PC > nothing to change", "not on this PC > nothing to change"], Shown("en"));
        Assert.Equal("nicht auf diesem PC > nichts zu ändern", Shown("de")[^1]);
    }

    [Fact]
    public void ChangeOfARemovedTweakCanStillBeUndone()
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "SystemResponsiveness", "dword", "10");
        // Backup as an earlier version wrote it for a catalog tweak that no longer exists (no stored definition).
        var action = Reg(path, "SystemResponsiveness", 10);
        fx.Store.Save(new TweakBackup
        {
            TweakId = "latency.mmcss",
            Entries =
            [
                new BackupEntry
                {
                    TargetKey = action.TargetKey, Description = "SystemResponsiveness", Original = new StoredValue(true, "dword", "20"),
                    Applied = new StoredValue(true, "dword", "10"), Action = JsonSerializer.Serialize<TweakAction>(action, TweakCatalog.JsonOptions),
                },
            ],
        });

        var t = fx.Engine.Resolve("latency.mmcss");
        Assert.NotNull(t);
        Assert.Equal("retired", t!.DocId);
        Assert.Single(fx.Engine.RevertAll());
        Assert.Equal("20", RegistryValue.Read(fx.Registry, Hive.Machine, path, "SystemResponsiveness").Data);
        Assert.Null(fx.Store.Get("latency.mmcss"));
    }

    /// <summary>
    /// The data folder is shared by every Windows account. A backup of one account's own settings is kept for that
    /// account; another account neither sees it nor takes its originals, while backups of PC-wide settings are shared.
    /// </summary>
    [Fact]
    public void BackupsOfAnAccountsOwnSettingsStayWithThatAccount()
    {
        var root = TestFolders.Create("peruser");
        try
        {
            var alice = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1001");
            var bob = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1002");
            BackupEntry Entry(Hive hive) => new()
            {
                TargetKey = new RegistryAction { Hive = hive, Path = @"Software\Test", Name = "V" }.TargetKey,
                Description = "V", Original = new StoredValue(true, "dword", "1"), Applied = new StoredValue(true, "dword", "0"),
            };
            alice.Save(new TweakBackup { TweakId = "personalize.darkMode", Entries = [Entry(Hive.User)] });
            alice.Save(new TweakBackup { TweakId = "power.hibernateOff", Entries = [Entry(Hive.Machine)] });

            Assert.Equal("S-1-5-21-1-1-1-1001", alice.Get("personalize.darkMode")!.Owner);
            Assert.Null(bob.Get("personalize.darkMode"));
            Assert.Equal(["power.hibernateOff"], bob.All().Select(b => b.TweakId));
            Assert.Equal(2, alice.All().Count);

            // Bob applies the same tweak: his own backup, Alice's stays as it was.
            bob.Save(new TweakBackup { TweakId = "personalize.darkMode", Entries = [Entry(Hive.User)] });
            Assert.Equal("S-1-5-21-1-1-1-1002", bob.Get("personalize.darkMode")!.Owner);
            Assert.Equal("S-1-5-21-1-1-1-1001", alice.Get("personalize.darkMode")!.Owner);
            bob.Archive("personalize.darkMode");
            Assert.Null(bob.Get("personalize.darkMode"));
            Assert.NotNull(alice.Get("personalize.darkMode"));

            Assert.True(BackupStore.IsPerUser(Entry(Hive.User).TargetKey));
            Assert.True(BackupStore.IsPerUser("spi:stickykeys:hotkey"));
            Assert.False(BackupStore.IsPerUser(Entry(Hive.Machine).TargetKey));
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    /// <summary>
    /// The uninstall deletes the whole data folder, so its question counts every backup in it: this account's, the other
    /// accounts' (a damaged one too) and those it cannot read. It counted only the first.
    /// </summary>
    [Fact]
    public void TheUninstallCountsTheBackupsOfEveryAccountAndTheUnreadableOnes()
    {
        var root = TestFolders.Create("uninstall-count");
        try
        {
            var alice = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1001");
            var bob = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1002");
            static BackupCounts Numbers(BackupStore store) => store.CountForUninstall() with { Accounts = [], UnreadableFiles = [] };
            Assert.Equal(new BackupCounts(0), Numbers(bob));
            BackupEntry Entry(Hive hive) => new()
            {
                TargetKey = new RegistryAction { Hive = hive, Path = @"Software\Test", Name = "V" }.TargetKey,
                Description = "V", Original = new StoredValue(true, "dword", "1"), Applied = new StoredValue(true, "dword", "0"),
            };
            alice.Save(new TweakBackup { TweakId = "personalize.darkMode", Entries = [Entry(Hive.User)] });
            Assert.Equal(new BackupCounts(0, OtherAccounts: 1), Numbers(bob));

            File.WriteAllText(Path.Combine(alice.UserFolder!, "explorer.fileExtensions.json.damaged"), "{");
            bob.Save(new TweakBackup { TweakId = "power.hibernateOff", Entries = [Entry(Hive.Machine)] });
            File.WriteAllText(Path.Combine(bob.BackupFolder, "power.fastStartupOff.json"), """{ "Format": 99, "TweakId": "power.fastStartupOff" }""");
            File.WriteAllText(Path.Combine(bob.BackupFolder, "gpu.gameMode.json"), "{");
            Assert.Equal(new BackupCounts(1, OtherAccounts: 2, Unreadable: 2), Numbers(bob));
            Assert.Equal(new BackupCounts(2, OtherAccounts: 0, Unreadable: 3), Numbers(alice));

            // Named, also when the shared folder still holds a backup an older version wrote for a third account.
            File.WriteAllText(Path.Combine(bob.BackupFolder, "personalize.clockSeconds.json"),
                """{ "TweakId": "personalize.clockSeconds", "Owner": "S-1-5-21-1-1-1-1003", "Entries": [] }""");
            var counts = bob.CountForUninstall(sid => sid.EndsWith("1001", StringComparison.Ordinal) ? @"PC\Alice" : null);
            Assert.Equal([new AccountBackups("S-1-5-21-1-1-1-1001", @"PC\Alice", 2), new AccountBackups("S-1-5-21-1-1-1-1003", null, 1)], counts.Accounts);
            Assert.Equal(["gpu.gameMode", "power.fastStartupOff"], counts.UnreadableFiles.Select(u => u.TweakId).Order(StringComparer.Ordinal));
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    /// <summary>
    /// What is left of a backup after its per-user entries were restored concerns the whole PC: it belongs to no account,
    /// so another account sees it (and does not record changed values as originals). A shared backup an older version
    /// wrote for one account is never overwritten or deleted by another.
    /// </summary>
    [Fact]
    public void ASharedBackupIsNeverTakenOverByAnotherAccount()
    {
        var root = TestFolders.Create("peruser-owner");
        try
        {
            var alice = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1001");
            var bob = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1002");
            BackupEntry Entry(Hive hive) => new()
            {
                TargetKey = new RegistryAction { Hive = hive, Path = @"Software\Test", Name = "V" }.TargetKey,
                Description = "V", Original = new StoredValue(true, "dword", "1"), Applied = new StoredValue(true, "dword", "0"),
            };
            var mixed = new TweakBackup { TweakId = "test.mixed", Entries = [Entry(Hive.User), Entry(Hive.Machine)] };
            alice.Save(mixed);
            mixed.Entries.RemoveAt(0); // the per-user part was undone
            alice.Save(mixed);
            Assert.Null(bob.Get("test.mixed")!.Owner);
            Assert.False(bob.HeldByAnotherAccount("test.mixed"));

            // A shared backup with an owner (older version): Bob neither sees it nor may replace it.
            var legacy = new TweakBackup { TweakId = "test.legacy", Owner = "S-1-5-21-1-1-1-1001", Entries = [Entry(Hive.Machine)] };
            System.IO.File.WriteAllText(Path.Combine(root, "backups", "test.legacy.json"), System.Text.Json.JsonSerializer.Serialize(legacy));
            Assert.Null(bob.Get("test.legacy"));
            Assert.True(bob.HeldByAnotherAccount("test.legacy"));
            Assert.Throws<IOException>(() => bob.Save(new TweakBackup { TweakId = "test.legacy", Entries = [Entry(Hive.Machine)] }));
            bob.Save(new TweakBackup { TweakId = "test.legacy", Entries = [Entry(Hive.User)] });
            Assert.Equal("S-1-5-21-1-1-1-1001", alice.Get("test.legacy")!.Owner);
            Assert.Equal("S-1-5-21-1-1-1-1002", bob.Get("test.legacy")!.Owner);
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    /// <summary>
    /// A partial undo of a tweak with a per-user and a PC-wide entry leaves only the PC-wide one: that backup moves to the
    /// shared folder, and the account's older copy (with both entries) must not be read first or survive the archive.
    /// </summary>
    [Fact]
    public void ABackupThatLosesItsPerUserEntriesLeavesNoStaleCopy()
    {
        var root = TestFolders.Create("peruser-partial");
        try
        {
            var store = new BackupStore(root, secure: false, userSid: "S-1-5-21-1-1-1-1001");
            BackupEntry Entry(Hive hive) => new()
            {
                TargetKey = new RegistryAction { Hive = hive, Path = @"Software\Test", Name = "V" }.TargetKey,
                Description = "V", Original = new StoredValue(true, "dword", "1"), Applied = new StoredValue(true, "dword", "0"),
            };
            store.Save(new TweakBackup { TweakId = "test.mixed", Entries = [Entry(Hive.User), Entry(Hive.Machine)] });
            store.Save(new TweakBackup { TweakId = "test.mixed", Entries = [Entry(Hive.Machine)] });

            Assert.Equal([Entry(Hive.Machine).TargetKey], store.Get("test.mixed")!.Entries.Select(e => e.TargetKey));
            Assert.Single(store.All());
            store.Archive("test.mixed");
            Assert.Null(store.Get("test.mixed"));
            Assert.Empty(store.All());
        }
        finally
        {
            TestFolders.Delete(root);
        }
    }

    [Fact]
    public async Task PowerSettingKeepsTheOriginalOfEveryPlanItChanged()
    {
        using var fx = new EngineFixture();
        var setting = new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2 };
        var t = Tweak("test.boost", setting);
        var sub = PowerAliases.Resolve("SUB_PROCESSOR");
        var key = PowerAliases.Resolve("PERFBOOSTMODE");
        fx.Power.Ac[(FakePower.Balanced, sub, key)] = 0;
        fx.Power.Ac[(FakePower.High, sub, key)] = 1;

        await fx.Engine.ApplyAsync(t, Facts, Options); // on Balanced
        fx.Power.Active = FakePower.High;
        // Another plan is active: the tweak is simply not applied there, not "reset by Windows".
        Assert.Equal(TweakState.NotApplied, fx.Engine.DetectState(t, Facts));
        await fx.Engine.ApplyAsync(t, Facts, Options); // on High performance

        Assert.Equal(2, fx.Store.Get(t.Id)!.Entries.Count);
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(0u, fx.Power.Ac[(FakePower.Balanced, sub, key)]);
        Assert.Equal(1u, fx.Power.Ac[(FakePower.High, sub, key)]);
    }

    /// <summary>
    /// A later catalog version writes less under the same target (mains only). Applying it again after Windows reset
    /// the mains value must not replace the stored action: undo restores what the first version changed, battery too.
    /// </summary>
    [Fact]
    public async Task ReapplyWithANewerDefinitionKeepsTheFirstUndoAction()
    {
        using var fx = new EngineFixture();
        var sub = PowerAliases.Resolve("SUB_PROCESSOR");
        var key = PowerAliases.Resolve("PERFBOOSTMODE");
        fx.Power.Ac[(FakePower.Balanced, sub, key)] = 0;
        fx.Power.Dc[(FakePower.Balanced, sub, key)] = 0;
        var v1 = Tweak("test.boost", new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2, Dc = 2 });
        var v2 = Tweak("test.boost", new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2 });

        await fx.Engine.ApplyAsync(v1, Facts, Options);
        fx.Power.Ac[(FakePower.Balanced, sub, key)] = 0; // reset by Windows
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(v2, Facts, Options)).Outcome);

        Assert.True(fx.Engine.Revert(v2).Success);
        Assert.Equal(0u, fx.Power.Ac[(FakePower.Balanced, sub, key)]);
        Assert.Equal(0u, fx.Power.Dc[(FakePower.Balanced, sub, key)]);
    }

    /// <summary>
    /// A later catalog version writes more under the same target (battery too): applying it again records the battery
    /// original and the wider action, so undo restores both sides, the mains side to the first original.
    /// </summary>
    [Fact]
    public async Task ReapplyWithANewerDefinitionThatWritesMoreRestoresEverySide()
    {
        using var fx = new EngineFixture();
        var sub = PowerAliases.Resolve("SUB_PROCESSOR");
        var key = PowerAliases.Resolve("PERFBOOSTMODE");
        fx.Power.Ac[(FakePower.Balanced, sub, key)] = 0;
        fx.Power.Dc[(FakePower.Balanced, sub, key)] = 1;
        var v1 = Tweak("test.boost", new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2 });
        var v2 = Tweak("test.boost", new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2, Dc = 2 });

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(v1, Facts, Options)).Outcome);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(v2, Facts, Options)).Outcome);
        Assert.Equal(2u, fx.Power.Dc[(FakePower.Balanced, sub, key)]);

        Assert.True(fx.Engine.Revert(v2).Success);
        Assert.Equal(0u, fx.Power.Ac[(FakePower.Balanced, sub, key)]);
        Assert.Equal(1u, fx.Power.Dc[(FakePower.Balanced, sub, key)]);
        Assert.Null(fx.Store.Get(v2.Id));
    }

    /// <summary>A token tweak changes only its token: parts it cannot read and other tokens come back exactly.</summary>
    [Fact]
    public async Task TokenTweaksKeepTheRestOfTheValue()
    {
        using var fx = new EngineFixture();
        const string path = @"Software\PCOTest\DirectX";
        const string original = "VRROptimizeEnable=0;SomeFlag;AutoHDREnable=1;";
        RegistryValue.Write(fx.Registry, Hive.User, path, "Settings", "string", original);
        var t = Tweak("test.token", new RegistryTokenAction { Hive = Hive.User, Path = path, Name = "Settings", Token = "SwapEffectUpgradeEnable", Value = "1" });

        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(original + "SwapEffectUpgradeEnable=1;", RegistryValue.Read(fx.Registry, Hive.User, path, "Settings").Data);
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(original, RegistryValue.Read(fx.Registry, Hive.User, path, "Settings").Data);

        Assert.Equal("A=2;B=1;", RegistryTokenAction.WithToken("A=1;B=1;", "a", "2"));
        Assert.Equal("B=1;", RegistryTokenAction.WithToken("A=1;B=1;A=3;", "A", null));
    }

    /// <summary>
    /// Taking a change back names its values as the question before it did: a power plan by its name, a time with its unit.
    /// The backup itself keeps ids and bare numbers, which nobody reads.
    /// </summary>
    [Fact]
    public async Task AnUndoNamesTheValuesAsTheQuestionDid()
    {
        using var fx = new EngineFixture();
        fx.PowerSettings.Describes = true;
        var plan = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        var boost = Tweak("test.boost", new PowerSettingAction { Subgroup = "SUB_PROCESSOR", Setting = "PERFBOOSTMODE", Ac = 2 });
        var hover = Tweak("test.hover", new SystemParameterAction { Parameter = SystemParameter.MouseHoverTime, Value = 100 });
        fx.Power.Ac[(FakePower.Balanced, FakePowerSettings.Processor, FakePowerSettings.Boost)] = 1;
        foreach (var t in new[] { boost, hover, plan })
        {
            var asked = Assert.Single(fx.Engine.Preview(t), l => !l.Kept);
            Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);
            var saved = Assert.Single(fx.Engine.Saved(fx.Store.Get(t.Id)!));
            Assert.Equal((asked.After, asked.Before), (saved.Before, saved.After));
        }
        Assert.Equal(("Aggressive", "Enabled"), Values(boost));
        Assert.Equal(("100 ms", "400 ms"), Values(hover));
        Assert.Equal(("Tunero Test", "@plan.balanced"), Values(plan));

        // An entry of an old version without its action, or one nobody can read any more: what the file says.
        var entry = fx.Store.Get(hover.Id)!.Entries.Single();
        entry.Action = null;
        Assert.Equal("400", fx.Engine.Saved(new Backup.TweakBackup { TweakId = hover.Id, Entries = [entry] }).Single().After);

        (string, string) Values(TweakDefinition t) => fx.Engine.Saved(fx.Store.Get(t.Id)!).Select(l => (l.Before, l.After)).Single();
    }

    [Fact]
    public async Task CreatedPlanIsRemovedEvenIfTheUserSwitchedPlans()
    {
        using var fx = new EngineFixture();
        var t = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Contains("Tunero Test", fx.Power.SchemeNames.Values);

        fx.Power.Active = FakePower.High; // the user picked another plan
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(FakePower.High, fx.Power.Active); // the user's choice stays
        Assert.DoesNotContain("Tunero Test", fx.Power.SchemeNames.Values);
    }

    /// <summary>
    /// A value of a type .NET does not name comes back with its own type and bytes, not as REG_NONE and not deleted:
    /// REG_DWORD_BIG_ENDIAN (5), which .NET reads as bytes, and REG_RESOURCE_LIST (8), which it reads as null.
    /// </summary>
    [Theory]
    [InlineData(5u)]
    [InlineData(8u)]
    public async Task UndoKeepsARawRegistryType(uint rawType)
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\PCOTest\Raw";
        byte[] original = [0, 0, 0, 7];
        using (var key = fx.Registry.Open(Hive.Machine, path, writable: true, create: true)!)
            Assert.Equal(0, RegSetValueExW(key.Handle, "Value", 0, rawType, original, original.Length));
        var t = Tweak("test.raw", Reg(path, "Value", 1));
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Facts, Options)).Outcome);
        var stored = fx.Store.Get(t.Id)!.Entries.Single().Original;
        Assert.True(stored.Existed);
        Assert.Equal($"raw:{rawType}", stored.Kind);
        Assert.Equal("00000007", stored.Data);
        Assert.True(fx.Engine.Revert(t).Success);
        using (var key = fx.Registry.Open(Hive.Machine, path, writable: false)!)
        {
            var data = new byte[16];
            var size = data.Length;
            Assert.Equal(0, RegQueryValueExW(key.Handle, "Value", IntPtr.Zero, out var type, data, ref size));
            Assert.Equal(rawType, type);
            Assert.Equal(original, data[..size]);
        }
    }

    /// <summary>A value .NET reads as null (REG_RESOURCE_LIST) still counts as existing and can be deleted.</summary>
    [Fact]
    public void ARegistryValueDotNetReadsAsNullIsReadAndDeleted()
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\PCOTest\RawNull";
        byte[] bytes = [1, 2, 3];
        using (var key = fx.Registry.Open(Hive.Machine, path, writable: true, create: true)!)
            Assert.Equal(0, RegSetValueExW(key.Handle, "List", 0, 8 /* REG_RESOURCE_LIST */, bytes, bytes.Length));
        Assert.Equal(new StoredValue(true, "raw:8", "010203"), RegistryValue.Read(fx.Registry, Hive.Machine, path, "List"));
        RegistryValue.Delete(fx.Registry, Hive.Machine, path, "List");
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, path, "List").Existed);
    }

    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int RegSetValueExW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, string name, int reserved, uint type, byte[] data, int size);

    [System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int RegQueryValueExW(Microsoft.Win32.SafeHandles.SafeRegistryHandle key, string name, IntPtr reserved, out uint type, byte[] data, ref int size);

    /// <summary>A plan with the app's name that existed before the apply (an earlier run's, or the user's own) is only activated: undo switches back and keeps it.</summary>
    [Fact]
    public async Task ExistingPlanWithTheNameIsKeptOnUndo()
    {
        using var fx = new EngineFixture();
        var existing = Guid.NewGuid();
        fx.Power.SchemeNames[existing] = "Tunero Test";
        var t = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(existing, fx.Power.Active);
        Assert.Equal(PowerSchemeAction.ExistingKind, fx.Store.Get(t.Id)!.Entries.Single().Applied!.Kind);

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(FakePower.Balanced, fx.Power.Active);
        Assert.True(fx.Power.SchemeExists(existing));
    }

    /// <summary>
    /// Applied, then the user picked another plan, then "Apply again": the plan is found by its name the second time, but
    /// it is still the one the first apply created, so undo removes it.
    /// </summary>
    [Fact]
    public async Task ApplyAgainAfterAPlanSwitchStillRemovesTheCreatedPlan()
    {
        using var fx = new EngineFixture();
        var t = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        fx.Power.Active = FakePower.Balanced;
        await fx.Engine.ApplyAsync(Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" }), Facts, Options);
        Assert.Equal(PowerSchemeAction.CreatedKind, fx.Store.Get(t.Id)!.Entries.Single().Applied!.Kind);

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(FakePower.Balanced, fx.Power.Active);
        Assert.DoesNotContain("Tunero Test", fx.Power.SchemeNames.Values);
    }

    /// <summary>A read that fails is not a target that is absent: the apply stops before it writes anything.</summary>
    [Fact]
    public async Task AReadThatFailsStopsTheApply()
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\Test\ReadFails";
        var t = Tweak("test.readFails", Reg(path, "A", 1), new ThrowingRead());
        var r = await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(ApplyOutcome.Failed, r.Outcome);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, path, "A").Existed);
        Assert.Null(fx.Store.Get(t.Id));
    }

    private sealed class ThrowingRead : TweakAction
    {
        public override string TargetKey => "test:throwing";
        public override StoredValue Desired(ActionContext c) => new(true, "test", "1");
        public override StoredValue? Read(ActionContext c) => throw new TimeoutException("the tool did not answer");
        public override ActionState State(ActionContext c) => ActionState.NotApplied;
        public override void Apply(ActionContext c) { }
        public override void Restore(ActionContext c, StoredValue original) { }
        public override TargetText TargetLabel(ActionContext c) => TargetText.Verbatim("test target");
    }

    /// <summary>Backups written before the kind was recorded ("scheme") keep the old behavior: the plan counts as created.</summary>
    [Fact]
    public async Task OlderBackupsStillRemoveTheirPlan()
    {
        using var fx = new EngineFixture();
        var t = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        var backup = fx.Store.Get(t.Id)!;
        Assert.Equal(PowerSchemeAction.CreatedKind, backup.Entries.Single().Applied!.Kind);
        backup.Entries.Single().Applied = backup.Entries.Single().Applied! with { Kind = "scheme" };
        fx.Store.Save(backup);

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.DoesNotContain("Tunero Test", fx.Power.SchemeNames.Values);
    }

    [Fact]
    public async Task CreatedPlanIsRemovedWhenThePreviousPlanIsGone()
    {
        using var fx = new EngineFixture();
        var custom = Guid.NewGuid();
        fx.Power.SchemeNames[custom] = "My plan";
        fx.Power.Active = custom;
        var t = Tweak("test.plan", new PowerSchemeAction { DuplicateFrom = "highPerformance", Name = "Tunero Test" });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        fx.Power.SchemeNames.Remove(custom);

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(FakePower.Balanced, fx.Power.Active);
        Assert.DoesNotContain("Tunero Test", fx.Power.SchemeNames.Values);
    }

    [Fact]
    public async Task UndoRemovesOnlyKeysThatAreEmptyAfterwards()
    {
        using var fx = new EngineFixture();
        const string root = @"Software\Classes\CLSID\{test}";
        const string path = root + @"\InprocServer32";
        var t = Tweak("test.keys", Reg(path, "", "", "string", root));

        // Keys did not exist: undo removes both.
        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.True(fx.Engine.Revert(t).Success);
        using (var k = fx.Registry.Open(Hive.Machine, root, writable: false)) Assert.Null(k);

        // The outer key existed with a value of its own: it stays, only the created subkey goes.
        RegistryValue.Write(fx.Registry, Hive.Machine, root, "Keep", "string", "x");
        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal("x", RegistryValue.Read(fx.Registry, Hive.Machine, root, "Keep").Data);
        using (var k = fx.Registry.Open(Hive.Machine, path, writable: false)) Assert.Null(k);

        // The inner key existed with another value: nothing is removed.
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "ThreadingModel", "string", "Both");
        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal("Both", RegistryValue.Read(fx.Registry, Hive.Machine, path, "ThreadingModel").Data);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, path, "").Existed);
    }

    [Fact]
    public void NicActionReadBackFromABackupNamesTheSameTarget()
    {
        var adapter = new NicAdapter(@"SYSTEM\Class\0001", "{11111111-1111-1111-1111-111111111111}", "Test NIC", @"PCI\VEN_8086", false,
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["*eee"] = ["0", "1"] });
        var action = new NicPropertyAction { Properties = new(StringComparer.OrdinalIgnoreCase) { ["*EEE"] = "0" }, Adapter = adapter };
        var stored = JsonSerializer.Deserialize<TweakAction>(JsonSerializer.Serialize<TweakAction>(action, TweakCatalog.JsonOptions), TweakCatalog.JsonOptions)!;
        Assert.Contains("*eee", action.TargetKey);
        Assert.Equal(action.TargetKey, stored.TargetKey);
    }

    [Fact]
    public async Task NicKeywordStoredAsDwordStaysADword()
    {
        using var fx = new EngineFixture();
        var key = $@"{NicAdapters.ClassPath}\0001";
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "NetCfgInstanceId", "string", "{11111111-1111-1111-1111-111111111111}");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "DeviceInstanceID", "string", @"PCI\VEN_8086&DEV_15BC\3");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "Characteristics", "dword", "132");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{key}\Ndi\params\*EEE\enum", "0", "string", "Disabled");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{key}\Ndi\params\*EEE\enum", "1", "string", "Enabled");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "*EEE", "dword", "1");
        var t = Tweak("test.eee", new NicPropertyAction { Properties = new(StringComparer.OrdinalIgnoreCase) { ["*EEE"] = "0" } });

        await fx.Engine.ApplyAsync(t, Facts, Options);
        Assert.Equal(new StoredValue(true, "dword", "0"), RegistryValue.Read(fx.Registry, Hive.Machine, key, "*EEE"));
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Equal(new StoredValue(true, "dword", "1"), RegistryValue.Read(fx.Registry, Hive.Machine, key, "*EEE"));
    }

    /// <summary>
    /// The adapter is replaced and Windows gives its class key number to the new one: the undo stored for the old adapter
    /// writes nothing there (reported as changed since).
    /// </summary>
    [Fact]
    public async Task NicUndoNeverWritesIntoAnotherAdapter()
    {
        using var fx = new EngineFixture();
        var key = $@"{NicAdapters.ClassPath}\0001";
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "NetCfgInstanceId", "string", "{11111111-1111-1111-1111-111111111111}");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "DeviceInstanceID", "string", @"PCI\VEN_8086&DEV_15BC\3");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "Characteristics", "dword", "132");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{key}\Ndi\params\*EEE\enum", "0", "string", "Disabled");
        RegistryValue.Write(fx.Registry, Hive.Machine, $@"{key}\Ndi\params\*EEE\enum", "1", "string", "Enabled");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "*EEE", "string", "1");
        var t = Tweak("test.eee", new NicPropertyAction { Properties = new(StringComparer.OrdinalIgnoreCase) { ["*EEE"] = "0" } });
        await fx.Engine.ApplyAsync(t, Facts, Options);

        // Another adapter in the same slot, with the value the undo would compare against.
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "NetCfgInstanceId", "string", "{22222222-2222-2222-2222-222222222222}");
        RegistryValue.Write(fx.Registry, Hive.Machine, key, "*EEE", "string", "0");

        var result = fx.Engine.Revert(t);
        Assert.Single(result.AlreadyRevertedByWindows);
        Assert.Equal("0", RegistryValue.Read(fx.Registry, Hive.Machine, key, "*EEE").Data);
    }

    /// <summary>The question before an undo said "Restored: 5" also for a value somebody had changed since, which then stayed.</summary>
    [Fact]
    public async Task TheQuestionBeforeAnUndoSaysWhatStays()
    {
        using var fx = new EngineFixture();
        const string path = @"SOFTWARE\TuneroTest\Undo";
        RegistryAction Set(string name) => new() { Hive = Hive.Machine, Path = path, Name = name, Kind = "dword", Value = System.Text.Json.JsonSerializer.SerializeToElement(1) };
        foreach (var name in new[] { "ours", "theirs", "back" }) RegistryValue.Write(fx.Registry, Hive.Machine, path, name, "dword", "5");
        var t = Tweak("test.stays", Set("ours"), Set("theirs"), Set("back"));
        await fx.Engine.ApplyAsync(t, Facts, Options);
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "theirs", "dword", "7");
        RegistryValue.Write(fx.Registry, Hive.Machine, path, "back", "dword", "5");

        Assert.Equal([("5", null, false), ("5", "7", false), ("5", null, true)], fx.Engine.UndoPreview(t, fx.Store.Get(t.Id)!).Select(l => (l.After, l.Since, l.AlreadyBack)));
        var result = fx.Engine.Revert(t);
        // The one that already was the original again did not stay as somebody set it.
        Assert.Equal((2, 1, false), (result.AlreadyRevertedByWindows.Count, result.Stays, result.Kept));
        Assert.Equal(["5", "7", "5"], new[] { "ours", "theirs", "back" }.Select(n => RegistryValue.Read(fx.Registry, Hive.Machine, path, n).Data));
    }

    [Fact]
    public async Task VisualEffectsChangeOnlyTheirOwnBitsOfUserPreferencesMask()
    {
        using var fx = new EngineFixture();
        const string path = @"Control Panel\Desktop";
        // Windows default plus "activate a window by hovering" (bit 0) and "underline access keys" (bit 5).
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "BF1E078012000000");
        var t = TweakCatalog.Current.Get("visual.bestPerformance")!;
        var mask = t.Actions.OfType<RegistryBinaryBitsAction>().Single();
        var only = Tweak("test.mask", mask);

        await fx.Engine.ApplyAsync(only, Facts, Options);
        Assert.Equal("B112038010000000", RegistryValue.Read(fx.Registry, Hive.User, path, "UserPreferencesMask").Data); // bits 0 and 5 kept

        // The user turns off "underline access keys" meanwhile: not a reset by Windows, and undo keeps the user's choice.
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "9112038010000000");
        Assert.Equal(TweakState.Applied, fx.Engine.DetectState(only, Facts));
        Assert.True(fx.Engine.Revert(only).Success);
        Assert.Equal("9F1E078012000000", RegistryValue.Read(fx.Registry, Hive.User, path, "UserPreferencesMask").Data);
    }

    /// <summary>One visual effect turned back on by hand must not keep the others off: only that bit was changed since.</summary>
    [Fact]
    public async Task UndoOfTheVisualEffectsRestoresTheBitsTheUserDidNotTouch()
    {
        using var fx = new EngineFixture();
        const string path = @"Control Panel\Desktop";
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "9E1E078012000000");
        var only = Tweak("test.mask", TweakCatalog.Current.Get("visual.bestPerformance")!.Actions.OfType<RegistryBinaryBitsAction>().Single());
        await fx.Engine.ApplyAsync(only, Facts, Options);
        Assert.Equal("9012038010000000", RegistryValue.Read(fx.Registry, Hive.User, path, "UserPreferencesMask").Data);

        // Windows Settings, "Animation effects" on: sets the client area animation bit (byte 4, bit 1) again.
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "9012038012000000");
        Assert.True(fx.Engine.Revert(only).Success);
        Assert.Equal("9E1E078012000000", RegistryValue.Read(fx.Registry, Hive.User, path, "UserPreferencesMask").Data);
        Assert.Null(fx.Store.Get(only.Id));
    }

    /// <summary>All bits set again (Windows' "Let Windows choose"): nothing of ours is left, as before.</summary>
    [Fact]
    public async Task UndoOfTheVisualEffectsLeavesAValueThatHasNoneOfItsBitsLeft()
    {
        using var fx = new EngineFixture();
        const string path = @"Control Panel\Desktop";
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "9E1E078012000000");
        var only = Tweak("test.mask", TweakCatalog.Current.Get("visual.bestPerformance")!.Actions.OfType<RegistryBinaryBitsAction>().Single());
        await fx.Engine.ApplyAsync(only, Facts, Options);
        RegistryValue.Write(fx.Registry, Hive.User, path, "UserPreferencesMask", "binary", "9E3E078012000000");
        Assert.Single(fx.Engine.Revert(only).AlreadyRevertedByWindows);
        Assert.Equal("9E3E078012000000", RegistryValue.Read(fx.Registry, Hive.User, path, "UserPreferencesMask").Data);
    }

    [Fact]
    public void EthernetMeansInterfaceType6()
    {
        using var fx = new EngineFixture();
        void Add(string sub, string guid, int ifType)
        {
            var key = $@"{NicAdapters.ClassPath}\{sub}";
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "NetCfgInstanceId", "string", guid);
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "DeviceInstanceID", "string", @"PCI\VEN_1234&DEV_" + sub);
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "Characteristics", "dword", "132");
            RegistryValue.Write(fx.Registry, Hive.Machine, key, "*IfType", "dword", ifType.ToString());
            RegistryValue.Write(fx.Registry, Hive.Machine, $@"{key}\Ndi\params\*EEE\enum", "0", "string", "Disabled");
        }
        Add("0001", "{11111111-1111-1111-1111-111111111111}", 6);   // Ethernet
        Add("0002", "{22222222-2222-2222-2222-222222222222}", 243); // mobile broadband modem
        Add("0003", "{33333333-3333-3333-3333-333333333333}", 71);  // Wi-Fi
        var t = Tweak("test.eth", new NicPropertyAction { Properties = new(StringComparer.OrdinalIgnoreCase) { ["*EEE"] = "0" }, Media = "ethernet" });

        var expanded = fx.Engine.Expand(t).Cast<NicPropertyAction>().ToList();
        Assert.Equal(["{11111111-1111-1111-1111-111111111111}"], expanded.Select(a => a.Adapter!.InterfaceGuid));
    }

    [Fact]
    public async Task UndoOfAServiceThatWasUninstalledSucceeds()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["OldSvc"] = ServiceStart.Automatic;
        var t = Tweak("test.svc", new ServiceAction { Name = "OldSvc", StartType = ServiceStart.Manual });
        await fx.Engine.ApplyAsync(t, Facts, Options);
        fx.Services.Start.Remove("OldSvc");

        Assert.True(fx.Engine.Revert(t).Success);
        Assert.Null(fx.Store.Get(t.Id));
        Assert.False(fx.Services.Start.ContainsKey("OldSvc"));
    }
}

/// <summary>Rules every catalog entry has to follow.</summary>
public class CatalogRuleTests
{
    [Fact]
    public void ExpertAndBootCriticalTweaksArePreviewsAndPreviewsAreNeverBatched()
    {
        foreach (var t in TweakCatalog.Current.Tweaks.Where(t => !t.Hidden))
        {
            if (t.EffectiveRisk == Risk.Expert || t.IsBootCritical) Assert.True(t.Preview, $"{t.Id} is Expert or boot-critical but not marked preview");
            if (t.Preview) Assert.False(t.IsBatchSafe, t.Id);
        }
    }

    /// <summary>
    /// Inking and typing personalization off deletes the personal dictionary, which undo does not bring back: it is
    /// permanent, so it never goes into a batch without its own confirmation. The docs lint lets it stay undocumented
    /// only because it is on the explicit list, and every tweak on that list is undocumented and permanent.
    /// </summary>
    [Fact]
    public void InkingTypingOffIsPermanentAndNeverBatched()
    {
        var t = TweakCatalog.Current.Get("privacy.inkingTypingOff")!;
        Assert.Equal(Reversibility.Permanent, t.Reversibility);
        Assert.False(t.IsBatchSafe);
        Assert.Empty(Docs.DocLint.CheckUndocumented(t));
        foreach (var id in Docs.DocLint.UndocumentedPermanentAllowed)
        {
            var listed = TweakCatalog.Current.Get(id);
            Assert.True(listed is { Undocumented: true, Reversibility: not Reversibility.Reversible }, $"{id} does not need to be on the list");
        }
    }

    [Fact]
    public void NoTweakMixesPlanSwitchesAndPlanSettings()
    {
        // Settings are written to the plan that is active when the tweak is expanded, before a plan switch in the
        // same tweak would run.
        foreach (var t in TweakCatalog.Current.Tweaks)
            Assert.False(t.Actions.Any(a => a is PowerSchemeAction) && t.Actions.Any(a => a is PowerSettingAction), t.Id);
    }

    [Fact]
    public void ConsumerFeaturesPolicyOnlyAppliesWhereWindowsHonorsIt()
    {
        var t = TweakCatalog.Current.Get("privacy.consumerFeaturesOff")!;
        Assert.False(TweakEngine.AppliesTo(t, new Facts().Set("os.build", 26300).Set("os.edition", "Professional")));
        Assert.False(TweakEngine.AppliesTo(t, new Facts().Set("os.build", 26300).Set("os.edition", "Core")));
        Assert.True(TweakEngine.AppliesTo(t, new Facts().Set("os.build", 26300).Set("os.edition", "Enterprise")));
    }

    [Theory]
    [InlineData("updates.driversExcluded", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate")]
    [InlineData("privacy.deviceMetadataOff", @"SOFTWARE\Policies\Microsoft\Windows\Device Metadata", "PreventDeviceMetadataFromNetwork")]
    [InlineData("system.registryBackup", @"SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager", "EnablePeriodicBackup")]
    public async Task NewPolicyTweaksWriteOneValueAndUndoRemovesIt(string id, string path, string name)
    {
        using var fx = new EngineFixture();
        var t = TweakCatalog.Current.Get(id)!;
        var facts = new Facts().Set("os.build", 26300).Set("elevated", true).Set("os.edition", "Professional");
        var options = new ApplyOptions { ExpertMode = true, ContinueWithoutRestorePoint = true };

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, facts, options)).Outcome);
        Assert.Equal("1", RegistryValue.Read(fx.Registry, Hive.Machine, path, name).Data);
        Assert.True(fx.Engine.Revert(t).Success);
        Assert.False(RegistryValue.Read(fx.Registry, Hive.Machine, path, name).Existed);
    }

    [Theory]
    [InlineData("updates.driversExcluded")]
    [InlineData("privacy.deviceMetadataOff")]
    public void PoliciesMicrosoftListsForProAndUpAreNotOfferedOnHome(string id)
    {
        var t = TweakCatalog.Current.Get(id)!;
        Assert.False(TweakEngine.AppliesTo(t, new Facts().Set("os.build", 26300).Set("os.edition", "Core")));
        Assert.True(TweakEngine.AppliesTo(t, new Facts().Set("os.build", 26300).Set("os.edition", "Professional")));
    }

    [Fact]
    public void VbsTweakShowsNoGainWhenVbsIsAlreadyOff()
    {
        var t = TweakCatalog.Current.Get("security.vbsOff")!;
        Assert.Equal(0, TweakEngine.ImpactFor(t, new Facts().Set("vbs.running", false)).Impact);
        Assert.True(TweakEngine.ImpactFor(t, new Facts().Set("vbs.running", true)).Impact > 0);
    }
}
