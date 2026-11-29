# TitanTools Desktop Sync

**Find a guild crafter sooner.** Keep the Titan Profession Hub up to date from your TitanTools save. Once you pair your PC, the app quietly checks for fresh recipes so guild members can see who can craft what.

## Download

- [Latest Windows release](https://github.com/helloiam-ben/TitanToolsDesktopSync/releases/latest)
- [Profession Hub and device requests](https://forever.titan-guild.com.au/#profession-sync)

The app uses the .NET Framework that ships with Windows 10 22H2 and Windows 11. It does not need Node, PowerShell modules, browser extensions, an administrator account, or a running browser. Windows and Task Scheduler must allow you to run desktop apps and create a task for your own account. The build is tested on Windows 11 x64. Other Windows versions and architectures have not been tested on real hardware.

The executable is unsigned. Windows may show an unknown publisher warning. The release publishes a SHA-256 checksum so you can check the file you received. If your computer blocks unsigned software, leave that protection in place.

## Get started

1. Log out of WoW or type `/reload` in game to save your TitanTools data.
2. Sign in to the Tracker with Discord and open **Settings → Misc → TitanTools Desktop Sync → Get device key**. Guild members with an approved Raider List link receive a key. Keep it private.
3. Run **TitanToolsDesktopSync.exe** and follow the setup guide. Choose your WoW account, choose a character if prompted, and paste the key. Choose **Pair this PC**.
4. Choose **Start Background Sync** when ready. The app checks every five minutes while you’re signed in to Windows, including with its window closed. Open **Last sync report** to see what reached the Tracker.

Existing users can run the downloaded update. The app keeps the saved key and the current background sync setting. The installed app lives at `%LOCALAPPDATA%\TitanToolsRecipeSync\TitanToolsDesktopSync.exe`. Choose **Stop Background Sync** to pause scheduled uploads. To uninstall, stop background sync, remove its task in Windows Task Scheduler, and remove the TitanToolsRecipeSync folder from your local app data. Ask the guild owner to revoke your key.

## Data and controls

The home screen shows whether background sync is running. Drag the helmet header to move the window. **Change setup** opens the account controls. **Enter a new key** asks for confirmation before showing a field. The existing key stays saved until the Tracker verifies the replacement. **Last sync report** shows the most recent upload or error, with **Previous** and **Next** for longer reports. The upload time can stay the same when a check finds no new data.

Only the character names, profession IDs and recipe IDs needed by the directory are uploaded to the Tracker over HTTPS. The app reads the local file as data and does not execute Lua. It does not collect analytics. Windows encrypts the stored key for your Windows user. The guild owner can revoke it.

The Tracker saves new and additive lists. It flags characters from guild collector uploads that are missing from the Raider List, and skips ambiguous matches. The guild owner reviews proposed removals under **Officer Hub → TitanTools imports → Recipe sync**. Unchanged files are skipped.

Keys requested by members can update only characters linked to the requesting Tracker account. The app sends the selected character’s recipes by default. For an owner-managed guild collector, select **Include guild reports** during pairing to submit other cached guild lists. Use a separate key for each device you authorise.

### Guild loot history

Desktop Sync includes guild loot history for the selected WoW account. It checks that your key can upload before sending loot. Pause background sync to stop all scheduled uploads. If you replace a member device key in the Tracker, the old key stops working and the new key is shown once.

Desktop Sync sends up to 500 eligible delivered awards from the selected addon save in TitanTools History format. The Tracker merges them into Loot History and ignores duplicates, including awards already added by an officer. Removing a local award does not delete it from the Tracker. **Legacy Loot History Import** in Officer Hub accepts a History code from TitanTools → Raid Loot → Settings → Export → History.

## Build and verify

On Windows, run Build.ps1 from this repository. Add the -Verify switch to compile and run the offline checks. Building uses the system Windows .NET Framework compiler. The app binaries are separate from the test binary.

If you find a security issue, use [private vulnerability reporting](https://github.com/helloiam-ben/TitanToolsDesktopSync/security/advisories/new) if available. Keep real SavedVariables, device keys and guild data out of issues.
