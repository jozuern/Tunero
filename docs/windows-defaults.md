# Windows defaults measured

"Set back to Windows default" writes the value a setting has on a fresh Windows. Where no Microsoft or vendor page
states that value, it comes from this reading of Windows itself. Each value below was read in two places, and only
values that agree in both are used:

1. **The installation image:** Windows 11 Pro 26H2 (build 26300.9457, German), from Microsoft's ISO: the machine
   hives and the default user profile, read offline before setup.
2. **A fresh installation:** the same edition installed from that ISO in a Hyper-V VM (build 26300.9550), read
   offline from its first checkpoint, with the hives of the account created during setup.

"Not set" means the value does not exist on a fresh Windows, so setting it back deletes it. Values that depend on the
hardware (GPU scheduling, memory integrity, LSA protection, Fast Startup, the page file, last access time stamps,
per-adapter network values) are not taken from this reading, nor are values that setup or the first sign-in writes
(they differ between the image and the installation). Read on 2026-12-17.

| Tweak | Key | Value | Windows default |
|---|---|---|---|
| `ai.paintOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint` | `DisableCocreator` | not set |
| `ai.paintOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint` | `DisableGenerativeFill` | not set |
| `ai.paintOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Paint` | `DisableImageCreator` | not set |
| `explorer.compactView` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `UseCompactMode` | not set |
| `explorer.driveLettersFirst` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer` | `ShowDriveLettersFirst` | not set |
| `explorer.endTask` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarDeveloperSettings` | `TaskbarEndTask` | not set |
| `explorer.menuCastOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` | `{7AD84985-87B4-4a16-BE58-8B72A5B390F7}` | not set |
| `explorer.menuGiveAccessOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` | `{f81e9010-6ea4-11ce-a7ff-00aa003ca9f6}` | not set |
| `explorer.menuPreviousVersionsOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` | `{596AB062-B4D2-4215-9F74-E9109B0A8153}` | not set |
| `explorer.menuShareOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` | `{e2bf9676-5f8f-435c-97eb-11607a5bedf7}` | not set |
| `explorer.menuTerminalOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` | `{9F156763-7844-4DC4-B2B1-901F640F5155}` | not set |
| `explorer.shortcutSearchOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer` | `NoResolveSearch` | not set |
| `explorer.shortcutSearchOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer` | `NoResolveTrack` | not set |
| `explorer.shortcutSuffixOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\NamingTemplates` | `ShortcutNameTemplate` | not set |
| `explorer.syncProviderNotificationsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `ShowSyncProviderNotifications` | not set |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{088e3905-0323-4b02-9826-5d99428e115f}` | `HiddenByDefault` | 1 |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{24ad3ad4-a569-4530-98e1-ab02f9417aa8}` | `HiddenByDefault` | 1 |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{3dfdf296-dbec-4fb4-81d1-6a3438bcf4de}` | `HiddenByDefault` | 1 |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}` | `HiddenByDefault` | 1 |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{d3162b92-9365-467a-956b-92703aca08af}` | `HiddenByDefault` | 1 |
| `explorer.thisPcFolders` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\MyComputer\NameSpace\{f86fa3ab-70d2-4fc7-9c99-fcbf05467f3a}` | `HiddenByDefault` | 1 |
| `focus.finishSetupOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\UserProfileEngagement` | `ScoobeSystemSettingEnabled` | not set |
| `focus.lockScreenTipsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `RotatingLockScreenOverlayEnabled` | 1 |
| `focus.lockScreenTipsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SubscribedContent-338387Enabled` | not set |
| `focus.notificationSoundsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings` | `NOC_GLOBAL_SETTING_ALLOW_NOTIFICATION_SOUND` | not set |
| `focus.taskbarBadgesOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `TaskbarBadges` | not set |
| `focus.taskbarFlashingOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `TaskbarFlashing` | not set |
| `gpu.gameBarControllerOff` | `HKCU\Software\Microsoft\GameBar` | `UseNexusForGameBarEnabled` | not set |
| `gpu.gameDvrOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR` | `AppCaptureEnabled` | not set |
| `gpu.gameDvrOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR` | `HistoricalCaptureEnabled` | not set |
| `gpu.gameMode` | `HKCU\Software\Microsoft\GameBar` | `AllowAutoGameMode` | not set |
| `gpu.gameMode` | `HKCU\Software\Microsoft\GameBar` | `AutoGameModeEnabled` | not set |
| `gpu.mpoOff` | `HKLM\SOFTWARE\Microsoft\Windows\Dwm` | `OverlayTestMode` | not set |
| `input.mouseAccelOff` | `HKCU\Control Panel\Mouse` | `MouseSpeed` | "1" |
| `input.mouseAccelOff` | `HKCU\Control Panel\Mouse` | `MouseThreshold1` | "6" |
| `input.mouseAccelOff` | `HKCU\Control Panel\Mouse` | `MouseThreshold2` | "10" |
| `input.printScreenSnippingOff` | `HKCU\Control Panel\Keyboard` | `PrintScreenKeyForSnippingEnabled` | not set |
| `network.smbThrottlingOff` | `HKLM\SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters` | `DisableBandwidthThrottling` | not set |
| `network.throttlingIndex` | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile` | `NetworkThrottlingIndex` | 10 |
| `office.clipboardHistoryOn` | `HKCU\Software\Microsoft\Clipboard` | `EnableClipboardHistory` | not set |
| `office.launchToThisPc` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `LaunchTo` | not set |
| `personalize.clockSeconds` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `ShowSecondsInSystemClock` | not set |
| `personalize.communicationsDuckingOff` | `HKCU\Software\Microsoft\Multimedia\Audio` | `UserDuckingPreference` | not set |
| `personalize.desktopThisPc` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel` | `{20D04FE0-3AEA-1069-A2D8-08002B30309D}` | not set |
| `personalize.firstLogonAnimationOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System` | `EnableFirstLogonAnimation` | not set |
| `personalize.logonBlurOff` | `HKLM\SOFTWARE\Policies\Microsoft\Windows\System` | `DisableAcrylicBackgroundOnLogon` | not set |
| `personalize.settingsHomeHidden` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer` | `SettingsPageVisibility` | not set |
| `personalize.showDesktopCornerOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `TaskbarSd` | not set |
| `personalize.snapAssistOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `SnapAssist` | not set |
| `personalize.snapLayoutsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `EnableSnapAssistFlyout` | not set |
| `personalize.snapLayoutsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `EnableSnapBar` | not set |
| `personalize.taskbarLeft` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `TaskbarAl` | not set |
| `personalize.taskbarNeverCombine` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `MMTaskbarGlomLevel` | not set |
| `personalize.taskbarNeverCombine` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `TaskbarGlomLevel` | not set |
| `power.throttlingOff` | `HKLM\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling` | `PowerThrottlingOff` | not set |
| `privacy.appCompatTelemetryOff` | `HKLM\SOFTWARE\Policies\Microsoft\Windows\AppCompat` | `AITEnable` | not set |
| `privacy.appLaunchTrackingOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `Start_TrackProgs` | not set |
| `privacy.inkingTypingOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput` | `AllowLinguisticDataCollection` | not set |
| `privacy.inkingTypingOff` | `HKCU\Software\Microsoft\InputPersonalization` | `RestrictImplicitInkCollection` | 0 |
| `privacy.inkingTypingOff` | `HKCU\Software\Microsoft\InputPersonalization` | `RestrictImplicitTextCollection` | 0 |
| `privacy.inkingTypingOff` | `HKCU\Software\Microsoft\InputPersonalization\TrainedDataStore` | `HarvestContacts` | 1 |
| `privacy.inkingTypingOff` | `HKCU\Software\Microsoft\Personalization\Settings` | `AcceptedPrivacyPolicy` | 1 |
| `privacy.inkingTypingOff` | `HKCU\Software\Microsoft\input\Settings` | `InsightsEnabled` | not set |
| `privacy.languageListOff` | `HKCU\Control Panel\International\User Profile` | `HttpAcceptLanguageOptOut` | not set |
| `privacy.mapsTrafficOff` | `HKLM\SOFTWARE\Policies\Microsoft\Windows\Maps` | `AllowUntriggeredNetworkTrafficOnSettingsPage` | not set |
| `privacy.onlineTipsOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer` | `AllowOnlineTips` | not set |
| `privacy.recentFilesOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `Start_TrackDocs` | not set |
| `privacy.searchHistoryOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\SearchSettings` | `IsDeviceSearchHistoryEnabled` | not set |
| `privacy.silentAppInstallsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SilentInstalledAppsEnabled` | 1 |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SoftLandingEnabled` | 1 |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SubscribedContent-310093Enabled` | not set |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SubscribedContent-338393Enabled` | not set |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SubscribedContent-353694Enabled` | not set |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SubscribedContent-353696Enabled` | not set |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` | `SystemPaneSuggestionsEnabled` | 1 |
| `privacy.suggestionsOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` | `Start_IrisRecommendations` | not set |
| `privacy.webSearchOff` | `HKCU\Software\Policies\Microsoft\Windows\Explorer` | `DisableSearchBoxSuggestions` | not set |
| `security.autoPlayOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer` | `NoDriveTypeAutoRun` | not set |
| `security.autoRestartSignOnOff` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System` | `DisableAutomaticRestartSignOn` | not set |
| `security.defenderSandbox` | `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Environment` | `MP_FORCE_USE_SANDBOX` | not set |
| `security.deviceEncryptionPrevented` | `HKLM\SYSTEM\CurrentControlSet\Control\BitLocker` | `PreventDeviceEncryption` | not set |
| `storage.trimOn` | `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem` | `DisableDeleteNotification` | 0 |
| `system.bsodDetails` | `HKLM\SYSTEM\CurrentControlSet\Control\CrashControl` | `DisplayParameters` | not set |
| `system.longPaths` | `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem` | `LongPathsEnabled` | 0 |
| `system.registryBackup` | `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager` | `EnablePeriodicBackup` | not set |
| `system.verboseStatus` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System` | `VerboseStatus` | not set |
| `visual.bestPerformance` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects` | `VisualFXSetting` | not set |
| `visual.transparencyOff` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` | `EnableTransparency` | 1 |
| `visual.wallpaperFullQuality` | `HKCU\Control Panel\Desktop` | `JPEGImportQuality` | not set |

## Values other tools leave behind

The scan compares some values with what tweak tools are known to write (`leftovers.json`). Where no page states their
Windows default, it comes from Windows itself: from the component manifests in `C:\Windows\WinSxS\Manifests` of Windows 11
build 26300, or for the power setting from the defaults of Windows' own three plans in the registry
(`DefaultPowerSchemeValues`). Read on 2026-12-23 and, for the services with `Start` 2, on 2026-12-24. An installation of the
same build one or two days old had these values too. They are not part of the two readings above.

| Entry | Key | Value | Windows default |
|---|---|---|---|
| `updates.waasMedicSvc` | `HKLM\SYSTEM\CurrentControlSet\Services\WaaSMedicSvc` | `Start` | 3 |
| `updates.usoSvc` | `HKLM\SYSTEM\CurrentControlSet\Services\UsoSvc` | `Start`, `DelayedAutostart` | 2, 1 (Automatic, delayed start) |
| `security.wscsvc` | `HKLM\SYSTEM\CurrentControlSet\Services\wscsvc` | `Start`, `DelayedAutostart` | 2, 1 (Automatic, delayed start) |
| `search.wSearch` | `HKLM\SYSTEM\CurrentControlSet\Services\WSearch` | `Start`, `DelayedAutostart` | 2, 1 (Automatic, delayed start) |
| `store.appXSvc` | `HKLM\SYSTEM\CurrentControlSet\Services\AppXSvc` | `Start` | 2 (component version 26100.10248; 3 in version 26100.1742) |
| `mmcss.gamesPriority` | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games` | `Priority` | 2 |
| `mmcss.gamesCategory` | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games` | `Scheduling Category` | "Medium" |
| `mmcss.gamesSfio` | `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games` | `SFIO Priority` | "Normal" |
| `power.idleDisabled` | power setting `IDLEDISABLE` (5d76a2ca-e8c0-402f-a133-2158492d58ad), each plan, mains and battery | index | 0 |
