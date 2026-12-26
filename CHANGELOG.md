# Changelog

## Unreleased

### Added

- **Games** from Steam, Xbox, Epic, GOG, Ubisoft Connect, EA, Riot, Battle.net and Rockstar, found by the program that really draws them (Counter-Strike 2 and Unreal games too).
- **Games on a hard disk** are named, with the steps to move them for each launcher; the drive OBS records to counts as well.
- **History:** Tunero remembers what each scan found and what it changed, undid, cleaned or removed. It stays on your PC, and Settings > Delete history empties it.
- **Ignored results** show again when they get worse, with a line that says why.
- **Every problem** has a plain line: where the fix happens, about how long it takes and whether it is free.
- **G-SYNC setup** (Preview): one fix sets V-Sync and a frame limit 3 FPS below the refresh rate, and one undo takes both back.
- **DLSS on GeForce RTX 20 and 30:** a note when the driver forces the slower model 4.5, with a fix (Preview).
- **Solved problems** disappear by themselves and are named, whether you solved them on another page or in Windows Settings.
- **15 tweaks:** Firefox without AI features, telemetry, sponsored content and tips, Edge that stays closed at Windows start, finer Start and File Explorer settings, the Widgets board off (26H2), no keyboard layout switch with Alt+Shift, and as Preview Office privacy.
- **Tweaks that do not apply** say why, with the Windows Settings page that has the same switch.
- **Benchmark:** a run starts 5 to 20 seconds after the button or with a key in the game, and also shows 0.1 % lows, spikes, delay and what sets the pace: graphics card, frame limit or V-Sync.
- **Benchmark sets** per game with a name, driver, Windows version, display and active changes; any two compare.
- **Protection** on the Overview: virus protection, firewall, User Account Control, missing or paused updates, risky Defender exclusions, the recovery environment, unusual autostart entries and remote control programs.
- **Known faults:** drivers, BIOS versions and SSD firmware with a fault the maker confirmed, and the version that fixes it.
- **Memory and graphics card:** installed memory Windows cannot use, and graphics cards whose 8 GB run out where the link or the PC's memory is small.
- **Stability checks** for crashes and freezes: hardware errors, graphics card resets, drive errors, drivers Windows refuses to load and devices that do not work, read from Windows' own logs.
- **Games page** with every installed game, its launcher and its drive, next to the NVIDIA settings and the profiles per game.
- **Performance page** with the live readings, the frame rate benchmark and the throttle check; Health keeps the drives.
- **Something is not working?** The Changes page shows which changes can affect the problem, or turns them off and narrows them down to the one it came with.
- **History tab** on Changes: what Tunero did on this PC, by date and kind, with an export to CSV.
- **A run cut off** by a crash or power loss is named at the next start; finish it, undo it or leave it.
- **A row per game** with its drive, graphics card, anti-cheat, NVIDIA profile, start priority, last measurement and the makers' tips; add games that no launcher lists.
- **No tearing or lowest delay** per game in its NVIDIA profile (Preview), and the fast graphics card for a game on PCs with two.
- **Precompiled shaders and Xbox mode:** what they need, and whether this PC can use them.
- **Slow right now?** Tunero watches the PC for 20 seconds and names what is overloaded, by which program and what to do.
- **Cooling test:** Tunero loads the processor itself and stops at its limit temperature, to show whether the cooler keeps up.
- **Graphs** of the last two minutes in the live readings, and the benchmark result as a chart.
- **Filters on Tweaks** by state and property, a view of what differs from the Windows default, and **Set back to Windows default** where a source names that default.
- **Power and sleep** on the Tools page: screen, sleep, power button and lid, on mains and on battery.
- **8 more tweaks** for the Start menu, the taskbar on several displays, File Explorer, the Windows Photo Viewer and update hours.
- **For people who check:** copy a tweak's registry paths or a PowerShell script, or open the key in the Registry Editor.
- **Every tweak, every check and everything left out** has its own page on tunero.dev, in English and German, with a search that also finds registry values.
- **Every problem says what to do next:** a button opens the right setting, page or program, or shows the steps. Where nothing can go back by itself, the steps say what to do when the PC does not start afterwards.
- **For your next visit to the BIOS:** one list of every BIOS setting your results ask for, with the menu paths of your board, to copy and take along. Tools > Fixes can restart the PC into the BIOS.
- **Is something bothering you?** Choose a symptom (stutter, noise, slow PC and more) on the Overview or find it in the search, and see the checks, tests and tweaks that have to do with it.
- **Technical words are explained** where they appear: point at an underlined word or focus it.
- **Health** answers in three parts: is the PC stable, protected, and are its drives and battery in good condition? The last 30 days show faults day by day, with updates, new drivers and your changes with Tunero beside them.
- **Battery** on laptops: capacity now and when new, what it uses, and whether a change made it last longer, once there is enough data.
- **System info** shows for each part how fast it runs and how fast it could, and for a slow PC whether an upgrade is enough.
- **USB 3 devices at USB 2 speed** are named (new check).
- **Startup explains programs:** what 119 known ones do, whether they can stay off and what is missing then. It also shows how long Windows took to start, before and after your changes, and says when Windows reopens apps after a restart.
- **Program icons** on Startup, Services & tasks, Installed programs and Install & update.
- **Programs whose uninstaller is missing or broken** can be taken off the list, with undo.
- **Cleanup shows what you get:** the free space, a goal you can set and what each category brings, largest first. Windows can remove its previous installation (Windows.old) from there.
- **Storage starts with your drives:** several analyses stay open side by side, and "What grew" compares a drive with an earlier analysis.
- **Moving to another PC:** the export can also hold settings that were already set, your installed apps and your profile. The import shows a list to tick first and says what is left out and why.
- **Install several apps in one run,** and leave apps out of "Update all apps" for good.
- **Install media** can carry your own changes and the apps installed here.
- **Command line:** `--status`, `--plan`, `--allow` and `--json` for scripts.
- **Short lists on Changes** for finishing a new PC and for passing one on.
- **What limits my game?** Tunero records while you play, up to 6 hours, and then says what set the pace (graphics card, processor, a frame limit, V-Sync), how often the game stuttered, and what happened at the same moments. Where it cannot tell, it says so.
- **Check the internet connection** (Tools > Network): Tunero says where it breaks, from the adapter over the router to the names of websites, and offers the fix that fits.
- **DNS presets set IPv6 servers too**, and one undo puts both back. The page says when lookups go to servers other than the ones shown.
- **Network drives** are listed with their server path; as Preview, programs run as administrator can use them as well.
- **Share your result** from the Overview: a short text for a forum or chat, the whole report as a web page or Markdown, or a picture, also with your last benchmark. You see everything first; names, folders, serial numbers and device IDs are left out, and Tunero sends nothing.
- **Save problem report** (Settings > Diagnostics): one file with what somebody needs to help you, without names. Copy log leaves them out too.
- **Search understands questions** such as "game stutters", registry paths as guides write them, small typos and both languages' words. It also finds pages, your games, Windows' own settings and why something is left out, and shows the closest results when nothing matches.
- **The Overview says what to do in one sentence:** how many things can be improved and how many of them Tunero does for you. Your own steps stand apart, each with its place, time and cost.
- **After Review and apply** a card says what was solved, the readiness before and after, what waits for a restart and what was not applied; after the restart it says what works now.
- **Since your last visit:** up to six changes on this PC, Windows updates included, each leading to its place.
- **What's new** shows once after an update, and again under Settings > About.
- **First start:** a small start window appears at once, and the Overview offers to install Tunero or to use it without installing, with the most important things in two sentences.
- **From a USB stick or network drive,** installing copies Tunero and leaves the file on the stick.
- **The whole app by keyboard:** F6 goes round the parts of the window, Ctrl+Down and Ctrl+Up from section to section, and explanations can be read line by line and copied. A page opened by the search starts at the place you looked for.
- **Measure first:** before you apply changes for games, the Overview offers to measure your game, so you can see whether they helped. The benchmark also names its method and how often chance alone looks like a difference.

### Changed

- **After a Windows update** the Overview says once which changes were applied again. When Windows was set back to an earlier version, Tunero leaves the changes that went with it alone.
- **Explanations** lead with the steps, and a tweak's page starts with what you give up. Office, older PC, battery and quiet profiles read without game talk.
- **BIOS steps** mention the recovery key only when your Windows drive is encrypted.
- **Overview:** one unexpected shutdown is a note, stability no longer lowers the gaming score, and results with nothing to do count as passed.
- **V-Sync, G-SYNC and the frame limit** give one piece of advice instead of two that contradict each other.
- **Memory integrity** is shown as a protection without a rating; with Riot Vanguard or FACEIT the advice is to keep it on.
- **Game access** lists every known anti-cheat with what is missing.
- **Security:** the task that applies your changes again runs as SYSTEM, so no other program can slip code into it. Tunero refuses to run as administrator with more .NET variables set, such as `DOTNET_GCName` or `DOTNET_DiagnosticPorts=0`; the message names the one to remove.
- **Self-update** keeps the previous version until the new one has finished its first scan, and offers to go back when a start never gets that far.
- **Uninstall** names the accounts whose changes would stay, and changes whose backup cannot be read.
- **Windows install media:** files your own ISO adds are listed, and its scripts are left out unless you keep them.
- **Switches** stay usable after a change: turn on several tweaks in a row, and each is applied in the order of your clicks.
- **Gaming and Ultimate plan** keep your times for screen, sleep and hibernation and what your buttons and the lid do. A plan an earlier version created keeps its own; set yours under Tools > Power and sleep.
- **Storage Sense** is no longer recommended: undo cannot bring back files Windows deleted.
- **Profiles:** Older PC up to 8 GB without a graphics card, Office for desktops without a graphics card and without games.
- **Benchmark results** say how large the real difference very likely is. Saved comparisons can get another verdict: the old rule was wrong in 1 of 10 cases with three runs.
- **Leftovers of other tweak tools:** 59 settings are checked instead of one, each with what it does; most go back to the Windows default in one change you can undo.
- **Hardware checks look closer:** a monitor that is only fast at a low resolution, a laptop charger that is too weak, an NVMe drive that overheats, and many more memory brands. 8 lanes of PCIe 5.0 are no problem anymore.
- **Unexpected shutdowns** names the stop code in plain words with its steps, and what was installed or changed in the week before.
- **Cleanup** keeps error reports and crash dumps of the last 30 days, because they explain a crash.
- **Navigation** in five groups: Gaming, Windows, Clean up, Maintain and Advanced. After the update a note says which pages moved, and the search still finds the old names.
- **Manual checks** are part of the Overview now, with one verdict and one count of problems.
- **DNS servers and the DNS test** moved to Tools, next to the network repairs.
- **Dates and times** use the format of your Windows region everywhere, also in the English app on a PC outside the USA.
- **Details of a result** fit its state: a passed check no longer lists repair steps ("upgrade to 16 GB" with 32 GB installed), a note says what you can do, and a result that could not be read says how to get an answer.
- **Changes** are grouped by run and day, with undo for a whole group, details and a search box, and backups that cannot be read are listed with the reason.
- **Undo** says when a restart or a new sign-in is needed, and the restart notice has a Restart now button.
- **The throttle check** lists its last ten results and names the PCIe link under load, the power limit and a battery that drains while plugged in.
- **Tweaks page:** what can help in games comes first, and tweaks Windows blocks on this PC stand together with a button to the right page of Windows Settings.
- **Check for a new version at start** is on for new installations; you can turn it off in Settings. If you already use Tunero, your setting stays as it is.
- **Services on Startup** have the same start type box as on Services & tasks.
- **Before the Recycle Bin is emptied,** Tunero says how many pictures and videos in it would be gone for good.
- **Overview:** the profile is chosen at the top, and the counts filter the results; screen readers hear why a row is listed, and the keyboard focus stays in place after a fix.
- **Explanations** corrected after every new page's sources were opened again; the steps for G-SYNC and V-Sync name the NVIDIA App, because a clean driver installation no longer brings the NVIDIA Control Panel.
- **Install media:** choosing an ISO says what to enter for a file on a network drive.
- **A part of the PC that does not answer** no longer holds up the scan: the other results show, and its own join when they are there.
- **On a Windows that is too old,** Tunero says what to do next and opens the right page for it.
- **Changes that are no longer in place:** you decide for each one whether Tunero applies it again or leaves it as it is and stops mentioning it. Tunero no longer blames Windows for what you may have changed back yourself.
- **Titles of checks:** a check that passed or could not run no longer carries the title of the problem, such as "Display refresh rate below its maximum" with a green tick.
- **German:** more than 50 texts in the app and on the website read more naturally, and names of pages stand in quotes.
- **New version:** the Overview says it once, in the bar at the top; the bar at the bottom says it only on the other pages.
- **Buttons and switches that are off** say why.
- **Light mode:** cards stand out from the page, as in Windows Settings.
- **Ratings**: a problem and its fix show the same impact, an estimate is called one, and "Disputed" and "Preview" say exactly what is known. Ultimate Performance is rated 0 for games.
- **Command line**: an unknown switch ends with exit code 14 instead of opening the window, and an elevated run whose log file exists with 13, before it changes anything.
- **Confirmations** say where you may notice a change, which one has a moderate risk, and that removing an app deletes its data.
- **One look for boxes and buttons** on every page, and the rows on Changes keep room for their text in a small window.
- **Error reports for GitHub** leave out every folder and file name, not only the profile folder.
- **Two ratings** follow NVIDIA's own tests: a monitor plugged into the motherboard rates 4 instead of 5, a laptop screen behind the integrated graphics 3 instead of 2.
- **Search in a list** (Tweaks, Startup, Services & tasks): when a filter hides matches, a link names how many and shows them.

### Fixed

- **DNS:** undo works while the network adapter is unplugged, and no longer blocks the other presets.
- **Undo** puts back what is left of a change that you partly changed yourself.
- **Power cut:** a power cut in or right after a run no longer leaves settings changed that Tunero shows as undone, or takes back changes it shows as made.
- **Refresh rate fix:** no false reset notice after swapping monitor cables.
- **Startup, Services & tasks, Tools** show the current state after a change was undone elsewhere, and a start type changed in two places is no longer refused.
- **Startup:** Windows' own tasks keep their publisher, and task titles leave out account numbers.
- **Installed programs:** Stop for an uninstaller that hangs.
- **Search winget** installs more packages and shows the real result.
- **Search** finds the Windows install media page, more repairs and more settings.
- **Uninstall** names backups of other Windows accounts before it deletes them.
- **Results:** a failed change stays in the message after an import, Apply again or undoing several.
- **Confirmations** scroll, so you see every change of a large batch, and risks stand out.
- **Mouse wheel:** over a closed drop-down it scrolls the page instead of changing the value.
- **Tweaks:** Select mode has check boxes on closed groups.
- **Windows install media:** Resume keeps the image of the saved build, a second build asks before it replaces an ISO, and a lost connection or a full drive is named as the reason.
- **Tweaks** are applied, not turned on: the buttons say Apply, also where a title ends in "off".
- **Memory check:** B560 and H570 boards with a 10th generation Intel processor get a note that XMP may raise the speed.
- **Graphics cards:** Radeon R9 Fury, R9 Nano and AI PRO count as graphics cards.
- **Explanations:** German pages name settings and policies as German Windows shows them, and three settings whose policy Home ignores are no longer offered there.
- **Undo** of Auto HDR and three more tweaks leaves no empty registry keys.
- **System Protection:** turning it on keeps a larger limit for restore points.
- **An open window rests:** after you opened a page a second time, a hidden loading ring kept Tunero drawing at the full speed of your screen. An untouched window now uses next to no processor time.
- **Installed programs:** the scroll bar no longer covers the button in the first row while programs are being uninstalled.
- **Undo during a search for a cause:** an undo that worked only in part keeps what it restored, an undo of the found change ends the search, and a restart that is still needed is said.
- **Cleanup** counts the Recycle Bin again when you open the page and before it asks, so the question names what is in it now.
- **`--apply` and `--apply-recommended`** end with their own exit code (12) while a search for a cause runs, before anything is saved or removed.
- **Installed programs:** Refresh forgets a crashed uninstaller, since the program can be repaired by now.
- **Secure Boot and Resizable BAR:** on a PC that starts without UEFI the steps always say to convert the drive first, or Windows would not start any more.
- **Throttle check:** where Windows does not report the processor's limit, the result says so instead of "no throttling".
- **Memory and Resizable BAR checks:** ready-made PCs and laptops no longer get the BIOS menu path of a retail board.
- **Benchmark:** closing Tunero during a run ends the recording and leaves no file behind.
- **Exports:** saving over an older file no longer loses the older one when the drive is full or pulled out.
- **Changes, updates and the installation** no longer fail because a virus scanner or the search index has a file open at that moment: Tunero waits for it.
- **Keyboard:** the focus stays on a result when the list is updated a few seconds after a scan.
- **Fix button:** a problem whose tweak is already set in part gets one too, for example a power plan that caps the processor but leaves its boost on.
- **Memory modules:** boards that number their slots per channel no longer show "DIMM 1" twice; the channel stands behind the name.
- **Drivers:** Windows' own drivers (NVMe, SATA, Bluetooth services) are a group of their own instead of pointing to the mainboard maker.
- **Laptop memory:** for a model Tunero does not know, it no longer says that the fast profile is probably off, because most laptops fix the speed.
- **Work PCs**: a policy your organization has set stays as it is, also with an import, the command line and "Apply again".
- **Changed by Tunero** on Tweaks also lists changes that no longer apply to this PC, with Undo.
- **Tweaks** no longer hangs at some window widths.
- **Unexpected shutdowns** show in every profile, also Battery and Quiet.
- **Laptops:** the steps for crashes and for a hard disk fit a laptop, with the backup first. "Hibernation off" is no longer offered there: with an empty battery, unsaved work could be lost.
- **Keyboard:** typing in a search box while an explanation is open no longer moves the keyboard into the explanation.
- **Command line over a remote connection:** settings of the signed-in desktop are left out there, instead of being read and set in the wrong session.
- **Startup:** titles leave out the install id at the end (Mozilla-Firefox instead of Mozilla-Firefox-308046B0AF4A39CB).
- **Keyboard:** after a confirmation, the focus is back on the switch you used. Before, it was nowhere, and Tab started at the top again.
- **Buttons with a menu** (Share result, Copy, More) open with Enter, Space and a screen reader too, not only by mouse.
- **Restart the graphics driver** no longer reports a failure on PCs that were used over Remote Desktop, and quick fixes that fail give the reason in one sentence.
- **Startup** lists a program redirect (IFEO) once, not once for 32-bit and once for 64-bit programs.
- **Storage** left out most files of Windows and Store apps, because it took them for files that are only in OneDrive; now they count.
- **Byte values** in confirmations and details read as in the Registry Editor (`90 12 03 80`); some were converted as if they were a number.
- **Undo confirmations** say "Set by Tunero" over the values Tunero wrote. They said "Now", also for a value that was changed since and that Undo leaves alone.
- **Keyboard:** the arrow keys, Home and End move through the pages in the navigation and through a row of tabs. They did nothing there, so Tab reached only one page and one tab of each row.

## 1.8.5

Fixes for two error messages, a window that opened too high, two wrong readings, and the classic right-click menu after the autumn 2026 updates.

### Fixed

- **Details pane:** selecting a scan result no longer fails with "Something went wrong" (#17).
- **Result bar:** a message of several lines stays inside the bar, without a dark box around it.
- **Install & update:** scrolling to the end of the app list no longer shows "Something went wrong".
- **Window:** no longer opens with its title bar above the screen on small displays, for example 1920 x 1080 at 125 %.
- **G-SYNC** is no longer reported as off just because no game uses it at that moment. Where the driver does not say whether it is on, Tunero tells you where to check.
- **Overview:** a result that is only worth a look shows its Fix button when it has a one-click fix.
- **Classic right-click menu** works with the new menu of the autumn 2026 updates. If you already use it, open its details and select Apply again.
- **Live readings:** an NVMe drive shows its temperature, not its temperature limit.

## 1.8.2

Presets for Windows install media.

### Added

- **Windows install media:** presets. Gaming removes the consumer apps and Teams, keeps the Xbox apps games need, and applies the Gaming profile at the first sign-in.

### Changed

- **Windows install media:** a PC installed with the Gaming profile gets Laptop gaming when it is a laptop.

## 1.8.1

Set back to Windows default, faster pages and a sign-out that waits for a running change.

### Added

- **Set back to Windows default** in the details pane for 173 tweaks, with defaults from Microsoft's pages or measured on a fresh Windows.
- **Startup:** Delete entry also covers exit monitors, RunOnceEx commands, icon overlays and copy hooks.
- **Text size** from 100 to 150 %, following Windows' own by default.
- **Overview:** a "Free up space and start faster" section; **Changes:** a Values button with the original values.
- **winget:** `winget install jozuern.Tunero`.

### Changed

- **Faster:** pages load about 4 seconds sooner after the first scan and most open in a third of the time.
- **Clearer changes:** Apply recommended and Undo all list what they do first; Undo all says what it could not undo.
- **Search** finds registry value names and everyday words; German umlauts match again.
- **Tidier pages** with one-line intros and an info button; plainer German throughout.
- **Keyboard and screen readers:** one Tab stop for the navigation and spoken verdicts and counts.
- **Runtime:** .NET 10.0.16.

### Removed

- **Windows install media:** Remove optional Windows parts and Keep device encryption off did not work in tests.

### Fixed

- **Command line runs:** a sign-out no longer ends `--apply` or `--undo-all` halfway: they show a small window, and Windows waits with the reason.
- **Update all** from a winget copy of Tunero no longer fails on Tunero with "Access is denied".
- **Restore points:** System Protection on another drive alone no longer counts as on.
- **Drivers:** dates up to the 12th no longer swap day and month.
- **Remove apps:** screen readers reach the app rows again.
- **Storage:** an analysis started on another tab no longer fails.

## 1.7.0

Easier for newcomers: plainer page intros, a calmer default view and a navigation rail ordered from everyday to advanced.

### Changed

- **Navigation:** Services & tasks, Tools and Windows install media move to a new last group, Advanced; laptop screens keep the page names instead of icons only; Technical details is off on a first start.
- **Overview:** the verdict counts Manual checks too, the readiness line says what 100 means, the profile card says why it was suggested, and an Insider PC gets one banner, not two.
- **Tweaks:** "Already set" instead of "Already on", a legend for the impact bars, and tweaks your profile advises against in a closed group.
- **Clearer pages:** each page intro says who needs it; Startup tags, start types, SFC and DISM, throttling and DNS are explained in plain words.
- **Remove apps** says up front that removing cannot be undone; **Install & update** has a Find an app box.
- **Dialogs** focus Cancel when they remove or risk something.
- **Runtime:** .NET 10.0.15.

### Fixed

- **Undo** restores both sides of a power setting.
- **Windows Update repair** no longer leaves the update services stopped.
- **Services preset:** switching it off again works without a new scan.
- **FAT32 and exFAT drives:** exports to a USB stick and the self-update from one work again.
- **Remove apps:** Stop ends a hung quiet uninstall, and folders on the PATH are never offered as unused.
- **Checks:** a failed read shows as unknown instead of passing or disappearing.
- **Storage:** a chain of thousands of nested folders no longer ends the app when the treemap draws it.
- **Windows install media:** a short network outage no longer throws away the download.
- **Screen readers** hear every info bar's message and each build stage's state.

## 1.6.0

Clearer, more consistent pages, ratings that follow the measurements, and a closer look at what starts with Windows.

### Changed

- **Runtime:** .NET 10.0.14, Microsoft's security release of October 25, 2026.
- **Pages:** tabs in one row, commands next to the title, On or Off beside every switch, the same empty states everywhere and easier to read text in light mode.
- **Ratings follow the evidence:** power mode, NVIDIA Prefer maximum performance and Power throttling off are rated lower; Inking and typing personalization off says that it deletes the dictionary.
- **Startup:** Show Windows entries, as on Services & tasks; Tunero's own task has a name and links to Settings.
- **Storage:** the treemap frames each folder with its name and size.

### Fixed

- **Startup and Services & tasks:** every program a task runs is checked, per-user COM registrations and moved Startup folders count, and paths use the signed-in user's variables.
- **Undo** restores a registry key in full when Tunero could delete it only in part.
- **DNS servers: automatic** leaves adapters with a fixed IP address alone.
- **Apply my changes again** no longer applies a change again that you turned back yourself.
- **Windows install media:** a missing or replaced ISO is noticed before Build and no longer freezes the window; Resume checks the free space first.
- **Uninstall leftovers** asks first and checks each folder again right before moving it.
- **Screen readers and keyboard:** buttons name what they act on, and Tab follows the order on screen.

## 1.5.0

More control over the Windows ISO, several tweaks at once, and Startup in tabs.

### Added

- **Windows install media:** remove optional Windows parts (WordPad, Recall, speech data), install apps at the first sign-in, a Smaller ISO option and Expert options such as device encryption off. Choices are remembered and can be saved to a file.
- **Windows install media:** a build that fails late keeps its work for up to 14 days and offers Resume or Discard.
- **Tweaks:** an impact filter, a Select mode for several tweaks at once, Num Lock at sign-in, and Ignore for a recommendation.
- **Install & update:** Check for updates shows only apps that have a newer version.
- **Remove apps:** several preinstalled apps at once; scheduled tasks have a search box.

### Changed

- **Windows install media:** a review before the build, every stage with its time, the ISO's SHA-256, and an app list that matches the image.
- **Startup:** tabs for sign-in apps, tasks, services, drivers and advanced places.
- **Long work** such as SFC, DISM and the ISO build says how long it can take.
- **Remove apps:** the Edge card says whether Windows lets you remove Edge on this PC.

### Fixed

- **Other accounts:** per-user paths, uninstallers and leftovers are the signed-in user's, also under a separate administrator account.
- **One window:** a renamed copy brings the open window to the front.
- Time limits for winget and PresentMon, clearer DISM errors, and smaller fixes for Search, Startup, Tools and screen readers.

## 1.4.0

Tunero now builds a debloated Windows 11 ISO, shows which programs use each device, and updates Chocolatey and Scoop apps too.

### Added

- **Windows install media:** a Windows 11 ISO from Microsoft's newest download or your own ISO, without the apps you tick and the account questions, if you like for unsupported PCs (Preview). At the first sign-in Tunero applies your profile's recommendations, each one undoable on Changes.
- **Live readings per program:** each device card names its busiest programs, with a sortable list, Open in Explorer, a priority rule and End task.
- **More package managers:** Update all also runs Chocolatey and Scoop and opens the Store's updates; a new card lists Chocolatey's outdated packages and update commands for developer tools.

### Changed

- **Website and README:** current screenshots, tunero.dev at the top of the README, and Chocolatey back as a way to install.
- **Icons:** no embedded content credentials (C2PA); they look the same.

### Fixed

- **Scan:** checks Windows does not answer for show "unknown" instead of disappearing; a tweak with nothing to change on this PC no longer says "already in place".
- **Install and Apply again:** closing or signing out waits for the install; the reapply task runs only from a folder users cannot change, and `choco uninstall` removes it.
- **Uninstall leftovers:** a folder shared with a program that is still installed is no longer offered.
- **Startup page:** a PowerShell entry behind a Windows path no longer passes as Microsoft's.
- **Undo:** the refresh rate fix returns at your current resolution, and Game Mode's original value comes back.
- Smaller fixes for Storage, Export and Import, messages and screen reader names.

## 1.3.0

Tunero can now install itself into Program Files on the first start, and it opens only one window.

### Changed

- **Install on the first start:** a signed release offers to put itself in Program Files (only administrators can change it there, so the reapply task can start it), add the Start menu entry and appear under Installed apps; "Run from here" keeps it where it is. Uninstall from Tunero or from Windows Settings removes the folder and the entry too.
- **One window:** starting Tunero while it is open brings the open window to the front, restored if minimized, instead of opening a second one. Runs with switches (command line, reapply task) are not affected.
- **Checking a download:** the README and the website name the code signature first (Properties > Digital Signatures) and the SHA-256 file second. The website's second download button also shows what to do when Windows warns.

## 1.2.3

Tunero.exe is now signed.

### Changed

- **Code signing:** Tunero.exe is signed with a Certum code signing certificate for open source developers, so Windows names the publisher, Open Source Developer Joshua Zürn, and Smart App Control lets the exe run. SmartScreen may still warn at first, until enough people have run it.
- **Website:** the answers on SmartScreen and Smart App Control match the signed releases and current Windows 11, where Smart App Control can be turned on again in Windows Security. The header links to the questions, and a click on Download points to what to do when Windows warns.

## 1.2.0

A new Storage page shows what fills your drives, and a progress card with Stop now shows over every page.

### Changed

- **Storage page** (under Clean up): Analyze reads a drive, straight from its NTFS file table when Tunero runs as administrator (about twice as fast as folder by folder in the test VM). It shows the drive as a folder tree beside a treemap, by file type and as its 100 largest files, and finds duplicate files when you ask. Files and folders can go to the Recycle Bin, each checked again when it is moved; Windows, program, game and AppData locations, profile folders such as Documents, links and OneDrive items are never offered, and the page says why.
- **Progress over every page:** applying or undoing changes, cleanups, uninstalls, app updates, SFC, DISM and the storage analysis show what runs and how far it is. Stop (Apply recommended, Apply again, Import, Cleanup) ends after the current step, so no change is left half done.
- **Website:** says what to do when Smart App Control blocks the exe.

### Fixed

- The result bar at the bottom of the window has a solid background, so the page no longer shows through it.
- Screen readers and voice control can open every page in the navigation and hear which one is open.

## 1.1.0

Tunero now covers more of what the tools it replaces do. Your tweaks can go to accounts created later and are applied again when Windows resets them (both off until you turn them on). The changes file can also carry removed apps, service start types and startup entries. Install & update searches all of winget, the program list finds folders of programs uninstalled long ago, the Startup page can delete files and tasks with a backup, and Tools has four more quick fixes. A scan result you keep on purpose can be ignored. Eleven new tweaks, a check that every release came from GitHub's release workflow, and the October .NET security update. Tested in Hyper-V on Windows 11 Pro and Home 26H2.

### Changed

- **Checking a download:** releases now carry a build provenance attestation, so `gh attestation verify Tunero.exe --repo jozuern/Tunero` shows that GitHub's release workflow built the exe from the tagged commit. Published releases cannot be changed afterwards.
- **New accounts get your tweaks:** "Copy to new accounts" on the Changes page writes the per-user tweaks you turned on with Tunero (Explorer, taskbar, privacy and others made only of registry values in your account) into the Default profile, the template Windows copies for every new account. The confirmation lists each value; Undo on the Changes page puts the Default profile back. Accounts that exist already keep their settings. The hive is loaded only for the change (never by a scan) and unloaded right after, so Windows can always create a profile; when it cannot be loaded (another program has it open), the copy fails with the reason; a hive left loaded by a Tunero that was ended during the change is unloaded at the next start. Tested in the VM: a new local account started with the copied values.
- **Export, three opt-in parts:** besides the tweaks and start priorities, the changes file can now carry the removed apps, the service start types and the startup entries turned off, each only when you tick it under "Also export" on the Changes page (or name it with `--include apps,services,startup` after `--export`). Import changes a service only where that PC's rules for it allow the change (also a service among the startup entries, so Windows' protected services stay as they are), turns off only startup entries that PC has (it never deletes one), and removes apps only after its own question that names every app, since removing cannot be undone. `--apply` lists the apps in the file and leaves them for the app. When a part of that PC cannot be read (the app list), only that part is skipped. Older versions read such a file and skip these parts.
- **Ignore a scan result:** a result you keep on purpose (a game library on a hard disk as a backup, or because copying is faster than downloading) can be ignored in its details. It leaves the list, the score and the problem count, nothing is recommended or applied for it (also not by `--apply-recommended`), and it stays under "Ignored results" on the Overview with Stop ignoring. Only that result is ignored, and only as it read: another library on a hard disk still shows, and the result comes back when it changes (a disk that could not be checked reports a problem, a problem turns critical, another disk takes its place).
- **Apply my changes again when Windows resets them** (Settings, off by default): a scheduled task starts Tunero two minutes after you sign in, as your account with administrator rights, and applies again only the changes a Windows update reset (of what "Apply again" offers; no Expert, boot-critical or anti-cheat sensitive change). A change you turned back yourself stays as you left it, and so does a setting two of your changes set differently. Each administrator account has its own task, and Uninstall in Settings removes it. Nothing keeps running. The task is a change on the Changes page, and undo removes it. It can only be turned on when Tunero is in a folder only administrators can change (Program Files, or winget or Chocolatey for all users), since the task starts it elevated without asking. The same run is `--reapply` on the command line.
- **Five right-click menu entries can go:** "Give access to", "Restore previous versions", "Open in Terminal", "Cast to Device" and "Share", one Explorer tweak each, as in Winaero Tweaker. Each blocks the shell extension behind the entry through Explorer's block list. Microsoft does not document the list; a VM test showed each entry gone from the menu and back after Undo, without an Explorer restart. "Give access to" also takes the Sharing tab out of Properties and "Restore previous versions" the Previous Versions tab (checked in the VM); their pages say so. "Include in library" ignores the list and stays.
- **Drive letters first and no "- Shortcut" suffix:** two Explorer tweaks, as in Winaero Tweaker. This PC shows "(C:) Local Disk" (after Explorer restarts), and new shortcuts are named without "- Shortcut". Microsoft does not document either value; a VM test showed both working and both gone again after Undo.
- **Faster submenus and a shorter hover time:** two new Personalize tweaks set the submenu delay to 100 ms and the hover time to 200 ms (Windows: 400 ms each) through SystemParametersInfo, the documented way: they take effect at once without signing out, and Undo sets the earlier values. Checked in the VM: the running session had the new values right away, and the old ones after Undo.
- **Two more documented policies:** "Start without Recommended" removes the Recommended section (recent files, new apps) from Start on Pro and up; a VM test on Windows 11 Pro confirmed that Pro honors it. "Click to Do off" turns off the screen analysis of Copilot+ PCs.
- **Start priorities, low memory priority:** a rule can now also give a program low memory priority (PagePriority), so Windows takes memory from it first when memory runs short; useful for a launcher or chat program that stays open next to a game. A VM test showed that Windows applies the value at program start (memory priority 1, 2 and 3 for those values, normal again without it).
- **Installed programs, unused program folders:** "Find unused program folders" looks in Program Files for folders of programs uninstalled long ago, as Bulk Crap Uninstaller does. A folder is listed only when no uninstall entry (also hidden components and Windows Installer records), service, autostart entry, App Paths entry, COM server, running program, shortcut or taskbar pin points into it (also by its short 8.3 name), it is not shared infrastructure (NuGet, Windows Kits and similar), its name matches no installed program or publisher, and nothing in it changed for 30 days. The folders appear under Left behind without a tick, with their size and last change, and go to the Recycle Bin only when you tick them.
- **Install & update, search winget:** besides the 91 reviewed apps, a search finds any package of the winget community repository by name or id (at most 50 results). Installing one asks first and says that Tunero has not reviewed it; it installs for the whole PC where the package offers that, otherwise winget opens for your account.
- **Startup page, Delete for files and tasks:** Delete entry now also works for a file in a Startup folder and for a scheduled task of another program, as in Autoruns. The file's content or the task's XML goes into the backup first, and Undo on the Changes page writes the file back or registers the task again under the same name and account; the undo confirmation names the file's size and the task's program. When the program puts a deleted entry back, Tunero leaves it (it is not a reset), and deleting it again keeps the new version for Undo. A file in your own Startup folder is a change of your account only. A task that keeps a stored password is not offered, since it could only come back with that password; Windows' own tasks stay on Services & tasks.
- **Tools, four more quick fixes:** "Rebuild the icon cache" for blank or wrong icons (Explorer ends, the signed-in user's IconCache.db is deleted as Microsoft's troubleshooting article does, Explorer starts again as that user). "Update Microsoft Defender" downloads the newest definitions now (Update-MpSignature). "Reset winget sources" restores winget's default sources when Install & update cannot reach the catalog; sources you added are removed, so it asks first. "Restart to Advanced startup" restarts into the menu where Startup Settings offers Safe Mode, for DDU for example; nothing in the boot settings changes, so the next start is normal again without a way back to set up.

### Fixed

- **.NET runtime 10.0.13:** the exe carries the .NET and Windows Desktop runtime of October 2026, Microsoft's security release ([release notes](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.13/10.0.13.md)), instead of 10.0.12.
- **Widgets off, only where it works:** current Windows 11 lets no program write the Widgets policy while the User Choice Protection Driver runs, also not with administrator rights, so "Apply recommended" ended with a failed change on such PCs (found in the VM on 26H2 Home; with the driver's service disabled the same write succeeded). The tweak is now offered only where that driver is off, and its page points to Settings, Personalization, Taskbar.
- **Navigation badges:** the count next to Overview, Manual checks and Settings is now a round 16 px badge as in Windows 11; it was an upright oval.
- **Health, sensors:** fan headers and temperature inputs with nothing on them (0 RPM or 0 °C, and never more since the sensors were turned on) are no longer listed. A fan that stopped after it turned (zero fan mode at idle) still shows.
- **Update now:** the new version could refuse to start right after the update ("the native runtime folder is not the protected one"), because the old version passed its own restart marker on to it. It now starts, also when 1.0.0 runs the update.
- **Tools, quick fixes:** the confirmation of a fix now names its own action on the button ("Restart" for Restart to Advanced startup, not "Run"), and each fix's button carries the fix's name for screen readers instead of only "Run" or "Restart".
- **Startup page, undo of a deleted task:** when the task's folder in Task Scheduler had gone too (an uninstaller removed it), putting the task back failed with "file not found"; the folder is now created again.
- **Screen readers and voice control, clickable cards:** the cards that open details or a group were reported as a plain "pane" without a way to click them through UI Automation; they are now buttons that Narrator announces as such and Voice Access can click by name.
- **German, change targets and values:** targets that stayed English ("Task Scheduler\...", registry values changed bit by bit, a network adapter without a name) and stored states ("Disabled", a service's "Manual") now read in German in the confirmation, the explanation page and the change log, as the other targets already did.

## 1.0.0

The first release out of preview.

### Changed

- **New check, restart pending:** the scan now says when Windows waits for a restart to finish updates (Windows Update's RebootRequired) or a feature change (component based servicing's RebootPending), the two flags Configuration Manager shows as "Pending Restart". Restart before you change settings or compare speed. Queued file renames do not count: programs leave them behind all the time.
- **Command line, `--apply-recommended` and `--export`:** `--apply-recommended` applies the Overview's recommended list without the window, for the profile named with `--profile` (or the saved one), with the same rules as the button; changes that need their own confirmation are listed in the log. `--export <file>` writes the changes file of the Changes page. A profile this PC does not offer ends with the new exit code 9. Start priorities in an exported file now apply with `--apply` too, since they are no longer a preview.
- **Startup page, Delete entry:** like Autoruns, a value in a Run, RunOnce or policy Run key and the cmd.exe AutoRun can now be deleted, for example one whose program was uninstalled. Unlike Autoruns, Tunero backs the value up first: the Changes page lists the deletion and Undo writes it back with its type. RunOnce, policy Run and AutoRun entries had no switch before, so this is the first way to stop them here.
- **Installed programs, several at once:** tick programs and select "Uninstall selected" to remove them one after the other, as Bulk Crap Uninstaller does. With "Quietly where possible" on, Windows Installer programs and programs that register their own quiet command run without questions; the others show their window, and the next one starts when the program has left the list (or when you select Continue). Afterwards the page lists what the programs left behind: their folder in Program Files, ProgramData or AppData (also for Windows Installer programs that record no install folder) and Start menu or desktop shortcuts into it, but only folders no installed program, hidden component or service still uses. You review the list and move it to the Recycle Bin. A single uninstall gets the same check.
- **Program start priorities are no longer a preview:** a test in the VM confirmed that Windows applies them (a program with a rule for Below normal and low disk priority started with both, and with Normal again after Undo). They keep the "Undocumented value" badge, because Microsoft does not document the values.
- **Faster start:** the first scan result shows about half a second sooner (1.95 s to 1.4 s on a test PC). Scheduled tasks and shortcuts are read through their COM interfaces directly instead of late-bound calls, which compiled a binder on first use (the task list takes half as long, a shortcut a fifth). Memory compression and the DoH servers are read from the WMI classes behind Get-MMAgent and Get-DnsClientDohServerAddress instead of starting PowerShell twice per scan (milliseconds instead of about half a second each; the changes still run through the cmdlets). The tweak states are read in the same background step as the scan, while the window is still being drawn. The embedded catalogs are read on a background thread while WPF starts, instead of on the UI thread after it.

- **Health, live sensor readings:** instead of one long list of lines, every component (processor, graphics card, memory, mainboard, drives) has its own card with its main values set large: the hottest temperature, the total load with a bar, the fastest core clock, power and fan, each with the sensor it comes from and its peak since you switched the readings on. "All readings" opens a table of every sensor of that component by kind, with the value now and the peak. The values change in place every two seconds, so an open table stays open, and a line under the switch says when the sensors are still opening. The library's two memory entries share one card. New developer switch `--sensors on|all` for screenshots.

- **Windows 11 25H2 or newer:** Home and Pro 24H2 get no updates since 13 October 2026, so Tunero now supports 25H2 (build 26200) and newer. On 24H2 the app still starts, with a note that the version is no longer supported, so changes made there can still be undone; update Windows before you make new changes.
- **Startup page, scheduled tasks:** like Autoruns, the page now lists every task of other programs (an updater that runs daily, not only tasks at sign-in), and each program a task runs gets its own row, so a second program cannot hide behind a signed first one. Tasks that run a COM handler show the DLL behind it. Windows' own tasks (`\Microsoft\Windows\`) are listed but switched only on Services & tasks, where the catalog says which are safe to turn off: turning off TextServicesFramework\MsCtfMonitor, for example, stops typing in Start search.
- **Search, what Process Lasso does that Tunero leaves out:** live process rules (ProBalance, a power plan while a game runs, memory trimming) need a program in the background, and Windows has no setting that applies a processor affinity at every start; the search and docs/not-included.md now say so and point to the start priorities, which Windows applies itself.
- **Three more privacy tweaks** from documented Windows policies (Pro and up): Windows apps can no longer take screenshots of other windows or hide the capture border (a preview until a test shows the Snipping Tool and Game Bar keep working), Windows apps can no longer use presence sensing, and Windows no longer downloads speech model updates in the background. Microsoft Rewards in Edge stays out: its policy does not apply to profiles signed in with a Microsoft account, the only ones that see Rewards, and the search now says so.
- **Install & update, 57 more apps:** 91 apps in all, in two new groups (game streaming and recording; peripherals, lighting and audio) and the existing ones: Playnite, Heroic, itch, the Rockstar and Minecraft launchers, Prism Launcher, Modrinth, CurseForge, GeForce NOW, PS Remote Play, Moonlight, Sunshine, Streamlabs, CapFrameX, PresentMon, HWMonitor, CrystalDiskMark, System Informer, Process Explorer, Autoruns, Fan Control, SignalRGB, Logitech G HUB, Razer Synapse, SteelSeries GG, Voicemeeter, EarTrumpet, DDU, NVCleanstall, Notepad++, ShareX, Greenshot, Everything, WizTree, TreeSize, PowerShell 7, Windows Terminal, NanaZip, PeaZip, KeePassXC, Bitwarden, qBittorrent, Rufus, Ventoy, LibreOffice, PotPlayer, SumatraPDF, Signal, Telegram, Brave, LibreWolf, Vivaldi, the Visual C++ 2005 and 2008 runtimes and XNA. Each winget id and the install scopes its manifest offers were checked; per-user installers run as the signed-in user.
- **Startup page, export the list:** "Export list" saves every entry with its kind, state, publisher, signature, command, file and location as a CSV file in your language (semicolons where Excel expects them), for a forum post or to compare later. A cell that starts like a formula is written as text.
- **Startup page, more Autoruns locations:** the cmd.exe AutoRun, Explorer add-ons (icon overlays, shell service objects, shared task schedulers, copy hooks), context menu handlers registered for your account only, changed open commands of programs and batch files, SilentProcessExit monitors, sign-in providers, AppCertDlls, DirectShow filters, the 32-bit Image File Execution Options and Winlogon values Windows does not set. They are listed with their file and signature; the ones Windows never sets are marked for a look.
- **Update all apps:** programs installed for the whole PC update in the app as before; programs installed only for your account now update as you, in a winget window of their own, instead of with administrator rights (which installed them for the wrong account, or failed). A failed update says "Update failed" instead of "Install failed".
- **Backup update key:** every version now also accepts updates signed with a second key that is kept offline, so losing the release key would not strand installed copies. The release workflows check against both keys.
- **Sources are links:** the numbered sources at the end of every explanation page open in your browser (as the signed-in user, never as administrator) and can be reached with the keyboard; before, the address was only in a tooltip.
- **High contrast:** with a Windows contrast theme on, the app uses it (Windows' own colors, no Mica) instead of the Fluent light or dark colors, and follows when you turn it on or off.
- **Small screens:** the window and the confirmation dialog fit the screen's free area: on a laptop at 150 % (about 1280 x 672) the window no longer reaches under the taskbar, and the list of changes in the confirmation scrolls so its buttons stay on screen.
- **Accessibility:** the search and key boxes have names for screen readers, and dialogs carry their title as the window title (Alt+Tab, screen readers).
- **Signing out during a change:** Windows is asked to wait until the change has finished, as closing the window already did.
- **Delivery Optimization cleanup** asks once before it deletes, like the other cleanups.
- **README and website:** they say "every setting it changes can be undone" instead of "everything" (removed apps and deleted files are the exception), mark the winget and Chocolatey commands as pending until the first version has passed review, describe the Startup page by its locations instead of "everything that starts with Windows", mark program start priorities as preview, state how far the tests reach, and list what Tunero does not replace (a driver cleaner, live per-process rules, security trade-offs, installing Windows).
- **Release notes** are the version's section of this changelog; a release without one stops before it is drafted.
- **Command line:** `--apply` and `--undo-all` no longer show a message box when the start is refused for safety (a profiler variable, or a data or runtime folder other accounts can change); they end with the new exit code 8, so a script does not wait on a dialog.

### Fixed

- **Keyboard and screen readers:** Tab no longer stops on cards and lists that do nothing (a screen reader read them as an empty "pane" or "list", and on Tools every card before its own button), the group headings in the navigation are no Tab stops and are read by their text instead of a control type name, and the navigation button, the window buttons and the explanation in the details pane have names. Checked on every page and in the confirmation: every stop now has a name. Screen readers also reach the switches and buttons inside list rows (Startup, Services, Tweaks, Installed programs and the other lists): UI Automation showed each row as an empty item, so Narrator's scan mode and Voice Access could not find them.
- **Change log after an undo:** undoing a change built for this PC (a deleted or switched-off startup entry, a service, a device setting, a fix from the scan) logged its internal id, such as `startup.delete.runkey.runuserrun...`, on the Changes page. It now shows the title, as in the list above it ("Delete startup entry: Steam").
- **Small screens:** at 1920 x 1080 with 150 % scaling (a common laptop setting) the navigation rail cut off its last page, Manual checks, under the footer. On short windows the pages now take the compact item height of Windows Settings.
- **System info, memory:** without a reported speed (virtual machines, some firmware) the tile read "Unknown,  MT/s"; it now leaves the speed out.
- **Contrast themes:** text in the accent color (the "Recommended" lines on the Tweaks page, the place of a search result) stayed dark blue on black. It now uses Windows' link color, like Windows' own apps.
- **Undo all and `--undo-all`** passed over a backup they could not read (damaged, locked by another program, or written by a newer version), so the change it records stayed in place without a word. It is now reported as not undone, with the file and the reason.
- **Restore point:** within Windows' limit (one restore point a day unless the limit is lifted) Windows skips a new one and still reports success, so the app counted an older restore point as made for this change. It now checks the limit first and asks you, as when System Protection is off.
- **Backup not updated after a change:** when the backup could not be updated after an apply (the originals are saved before the first write), the result said only "Applied". It now says so; Undo still restores the original values.
- **Startup page, shell extensions:** one blocked in your account's own list (HKCU) showed as on. It now shows as off, and turning it on clears it there.
- **Scans** read the backup folder once instead of once per tweak, and the history of undone changes keeps its newest 500 files instead of growing with every undo.
- **Undo across updates is tested:** backup files now record their format, and the tests restore a saved backup of every kind of change (registry, services, power plans, boot options, tasks, DNS, network adapter, NVIDIA and the others) the way an earlier version wrote it. A backup from a newer version of Tunero is left alone instead of being misread, and the stored catalog version now changes with every catalog change.
- **A setting that could not be read** during an apply was skipped, and the change was still reported as applied. The apply now stops before it writes anything and says which setting it could not read.
- **Power plan undo after "Apply again":** when you had switched to another plan and applied Tunero's plan again, undo switched back but left the plan Tunero created in Power Options. It is removed again.
- **Backups not owned by Administrators** counted as "no backup", so undo reported success without restoring anything, and the next start deleted the file. Every backup is now given to the Administrators group when it is saved (or the change is not made), and a file owned by another account blocks apply and undo of that change instead.
- **Network adapter undo** could fail for a change made with an adapter that is no longer connected, when the driver spelled a keyword differently.
- **Undo all** now also restores the settings of the two "permanent" AI tweaks (what they deleted does not come back), so undoing everything before uninstalling no longer leaves them, and it reports a change it cannot undo instead of skipping it silently.
- **Expert mode:** its question no longer opens inside the switch while it is still being set; screen readers could hang on it.
- **Settings file:** one that cannot be read is kept as settings.json.bad instead of being overwritten with the defaults at the next save.
- **Explanation pane:** an explanation that failed to build once is built again on the next selection, and a check without a page says so in your language.
- **Sensors** are closed when the app ends.
- **Location:** "Location service off for everything" and "Location access off" wrote the same policy value, so undoing one left a false "reset by Windows" note on the other. The first is no longer offered; changes made with it can still be undone.
- **NVIDIA settings undo** while the driver was being updated reported success and dropped the originals; it now fails and can be repeated.
- **Gaming power plan undo** could delete a plan of the same name that you made yourself, when the app could not tell which plan it had created; it now leaves such plans alone.
- **Error reports** no longer contain your account's security id (SID) from registry messages.
- **Self-update:** when the new version could not start after the update (antivirus took the new exe away or blocked it), only the renamed old exe was left and the shortcut started nothing. The version you were using is now put back, and the message says so. The new version also no longer inherits a profiler or startup hook from the user's environment.
- **Startup page, services:** without a valid signature (the signature service turned off, a failed check) a Windows service could become switchable here in Expert mode; the Services page's rule, which counts a file in the Windows folder as Windows' own, now applies here too.
- **Startup page, script hosts:** a variable of your own account could make a script look like it lives in System32, so the entry was hidden as Microsoft's. The check now uses the machine's variables only.
- **A hung part of the scan** (a startup entry on a network share that does not answer, a stuck WLAN service or WMI query) emptied the whole extra section of the scan for up to two minutes, and with it most checks. Each part now has its own time limit of 30 seconds and only its own result stays empty; a probe that did not answer is not started a second time by "Scan again". The memory compression read and the DNS change have time limits too.
- **Memory integrity check:** when Windows could not report it, the check said memory integrity was off. It now says unknown.
- **Ethernet speed check:** a link at 100 Mbit/s that the adapter negotiated by itself is shown as a note instead of a problem: often the other end (a router port, a powerline adapter, an older switch) is the limit, which the scan cannot see. A speed forced lower in the driver stays a problem.
- **Games on a hard disk:** two game libraries on the same hard disk counted as two problems; they are now one finding for the disk.
- **Start menu entry:** an old entry that points to a folder or a web address could stop the app at start while it renamed old entries.
- **Virtual machines** on Amazon EC2 and Google Compute Engine are recognized as such, so the checks for real hardware are skipped there.
- **Import:** a file with two or more changes that need their own confirmation (Expert, preview or anti-cheat sensitive) applied only the first one and refused the others as "busy", because each change starts a scan. A change now waits for the running scan instead.
- **Ryzen AI 300 laptops** (for example the Ryzen AI 9 HX 370) were taken for a Ryzen X3D with two chiplets, because their two core clusters have L3 caches of different size. The app then blocked the High performance plan, reported a problem with impact 4 and guarded the Xbox Game Bar. Only processors named X3D count now.
- **A failed scan** was never shown: the Overview kept saying "The scan is reading this PC". The verdict now says the scan could not finish, and the result bar shows the error.
- **Leftovers check:** the boot option useplatformclock set to No counted as a problem; only Yes forces the slower timer.

## Before 1.0

Eleven preview releases, from 0.4.0 on 2026-10-10 to 0.9.14 on 2026-10-13, led up to 1.0. In short:

- **0.4.0 to 0.5.0:** every tweak, check and text reviewed against Microsoft and vendor documentation; 15 tweaks without evidence removed (reasons in [docs/not-included.md](docs/not-included.md)); the Preview marker for tweaks not yet tested on real Windows; a protected data folder; fixes from the first VM test run and a code audit.
- **0.6.0 to 0.6.8:** an interface pass for public use: tweaks in groups, the details pane, results in one result bar.
- **0.7.1:** Export and Import of your changes, new tweaks, and security fixes for what the app runs as administrator.
- **0.7.3:** open source under the GPL 3.0 (releases up to 0.7.1 were PolyForm Strict 1.0.0), and the app can remove itself.
- **0.8.0:** PCOptimizer is renamed Tunero; Chocolatey and Scoop packages next to winget.
- **0.8.8 to 0.9.14:** checks for memory integrity and a G-SYNC frame limit, update hardening, a new website, the rating mark and an Overview that leads with its verdict.

The full notes of every preview are in the [changelog as of 1.3.0](https://github.com/jozuern/Tunero/blob/v1.3.0/CHANGELOG.md#0914-preview) and on the [releases page](https://github.com/jozuern/Tunero/releases).
