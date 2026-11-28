# TitanTools Desktop Sync

**Find a guild crafter sooner.** Keep the Titan Profession Hub up to date from your TitanTools save. Once you pair your PC, the app quietly checks for fresh recipes so guild members can see who can craft what.

## Download

- [Latest Windows release](https://github.com/bb4kjnkhg6-del/TitanToolsDesktopSync/releases/latest)
- [Profession Hub and device requests](https://forever.titan-guild.com.au/#profession-sync)

The app uses the .NET Framework that ships with Windows 10 22H2 and Windows 11. It does not need Node, PowerShell modules, browser extensions, an administrator account, or a running browser. Windows and Task Scheduler must allow you to run desktop apps and create a task for your own account. The build is tested on Windows 11 x64. Other Windows versions and architectures have not been tested on real hardware.

The first release is unsigned. Windows may show an unknown publisher warning. The release publishes a SHA-256 checksum so you can check the file you received. If your computer blocks unsigned software, leave that protection in place.

## Get started

1. Sign in to the Tracker with the Discord account you use in Titan. Open **Settings → Misc → TitanTools Desktop Sync** or use the device request link above. Request a device key and return to collect it after the guild owner approves it.
2. Run **TitanToolsDesktopSync.exe**. Select the TitanTools save and character. **Browse** if your WoW install is somewhere else. Select the file called TitanTools.lua inside your WoW account’s SavedVariables folder.
3. Paste the key into the app and choose **Pair and enable**. The key is shown once. Keep it private and out of screenshots or support requests.
4. Check the first report. WoW writes the file on logout, exit or /reload. The app checks every five minutes while you’re signed in to Windows, including with its window closed.

Existing users of the PowerShell setup can start the app and choose **Install quiet background sync**. It uses the existing device key and replaces the background launch task. **Pause / resume** controls the schedule. To uninstall, pause the app, remove its task in Windows Task Scheduler, and remove the TitanToolsRecipeSync folder from your local app data. Ask the guild owner to revoke your key.

## Data and controls

Once paired, **This PC is already paired** appears by the empty key field. Open the installed app by pasting %LOCALAPPDATA%\TitanToolsRecipeSync into File Explorer and running **TitanToolsDesktopSync.exe**. The status line shows whether automatic sync is on or paused. **Last sync report** shows the most recent upload or error. The upload time can stay the same when Windows checks and finds no new recipe data.

Only the character names, profession IDs and recipe IDs needed by the directory are uploaded to the Tracker over HTTPS. The app reads the local file as data and does not execute Lua. It does not collect analytics. Windows encrypts the stored key for your Windows user. The guild owner can revoke it.

The Tracker saves new and additive lists. It flags characters from guild collector uploads that are missing from the Raider List, and skips ambiguous matches. The guild owner reviews proposed removals under **Officer Hub → TitanTools imports → Recipe sync**. Unchanged files are skipped.

Keys requested by members can update only characters linked to the requesting Tracker account. The app sends the selected character’s recipes by default. For an owner-managed guild collector, select **Include guild reports** during pairing to submit other cached guild lists. Use a separate key for each device you authorise.

### Optional guild loot history

The guild owner can choose **Allow loot history sync** for an owner-managed collector in **Officer Hub → TitanTools imports → Recipe sync**. On that PC, select **Include guild loot history**. If the PC is already paired, select **Save loot setting** to keep using its current key. The app checks permission before each loot upload. Uncheck and save to opt out, or pause background sync to stop all scheduled uploads.

Desktop Sync sends up to 500 eligible delivered awards from the selected addon save in TitanTools History format. The Tracker merges them into Loot History and ignores duplicates, including awards already added by an officer. Removing a local award does not delete it from the Tracker. **Legacy Loot History Import** in Officer Hub accepts a History code from TitanTools → Raid Loot → Settings → Export → History.

## Build and verify

On Windows, run Build.ps1 from this repository. Add the -Verify switch to compile and run the offline checks. Building uses the system Windows .NET Framework compiler. The app binaries are separate from the test binary.

If you find a security issue, use [private vulnerability reporting](https://github.com/bb4kjnkhg6-del/TitanToolsDesktopSync/security/advisories/new) if available. Keep real SavedVariables, device keys and guild data out of issues.
