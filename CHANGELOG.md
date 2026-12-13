# What's new in PC Butler

This file is shown inside the program (Help & about, and once after each update).
Each version is a heading that starts with `##`, followed by lines that start with `- `.

## 2.3.6

- Phone app (Android 1.2.20): sharing a file, a photo or anything else now shows two PC Butler icons in Android's Share menu, each going straight to its tool: "PC Butler File Sharing" (green, sends it to your PC with Courier) and "Photo Finder" (amber, for pictures: finds similar photos). Before, some phones (Xiaomi's, for one) showed a single PC Butler icon with a menu behind it. Both also appear when you long-press the app's icon.

## 2.3.5

- Linux: closing the window keeps PC Butler running in the tray, as on Windows, so Courier and clipboard history go on. Click the tray icon (or start PC Butler again) to bring the window back; "Quit PC Butler" in the tray icon's menu ends it.
- Linux: PC Butler uses much less memory. It draws its window without loading the graphics driver, uses the same memory settings as the Windows version, and while it is in the tray it lets go of the open page and of Search's file list (Search reads the folders again when you open it). About 110 MB with the window open and 90 MB in the tray, from about 155 MB.

## 2.3.4

- Fixed: after closing PC Butler from the tray (clipboard history keeps running), opening Clipboard, Search or another tool sometimes did nothing at all. A new launch handed itself to a copy that was still closing, and that copy went away without showing anything. Now a launch waits for the running copy to say its window came up; if it doesn't, the launch opens the window itself (and ends a stuck copy that has no window).
- While only clipboard history runs after the tray's Exit, the shortcuts that open something keep working too: open PC Butler, the search box, the command palette, Search and Courier.

## 2.3.3

- Phone app (Android 1.2.19): fixed "PC Butler keeps stopping". Android 15 lets an app keep a background "data sync" connection for only 6 hours a day, and when Courier's time ran out Android closed the whole app, and closed it again each time Courier tried to start. Courier now runs as a connection to your PCs, which has no such limit, and if Android ever refuses it or its time is up, Courier stops quietly instead of taking the app down. Photo Finder's indexing stops quietly at that limit too and goes on next time.

## 2.3.2

- Fixed: a picture sent from the phone (a screenshot, for example) with clipboard sharing on made PC Butler show "Something went wrong. The calling thread cannot access this object because a different thread owns it." and the picture never reached the clipboard. It now lands on the clipboard, ready for Ctrl+V.

## 2.3.1

- Phone app (Android 1.2.18): Photo Finder scrolls smoothly. Indexing now runs below the screen's priority, so it no longer steals frames while you scroll; the small pictures are kept ready in memory and drawn straight away, and tiles you fling past are skipped instead of being read for nothing. The page no longer redraws itself every second while indexing.
- Photo Finder on the phone: a big handle on the right edge of the photo grid. Drag it to jump anywhere in your photos at once, with a bubble that shows the month you're at (or the likeness, in search results).

## 2.3.0

- New: PC Butler for Linux. A Linux version of the app for Ubuntu, Debian, Mint, Fedora and other desktop Linux (64-bit). It has Search, Sorter, Duplicates, Storage, Cleaner, Shredder, Internet (speed test and addresses), Scan LAN, Courier, Clipboard history, Vault and History, in English and Arabic, with the same dark look and the board of tools. Get it from the repository's dist/linux folder: the .deb installs on Ubuntu, Debian and Mint with a menu entry; the .tar.gz runs on any distribution once unpacked (./pcbutler).
- Linux: Courier is the same as on Windows and the phone, so a Linux PC connects to your Windows PCs and the PC Butler phone app by their six-digit IDs, sends and receives files, and shares copied text. The vault uses the same format too, so a vault folder copied from Windows opens on Linux.
- Linux: deleted files go to the desktop's Trash (they show up in the file manager's Trash and History can bring them back), "Show in folder" opens the file manager with the file selected, and the Cleaner knows Linux's places (browser caches including Flatpak ones, ~/.cache, thumbnails, /tmp, the Trash, crash reports, logs). The tools that only make sense on Windows (Booster, Benchmark, Programs, Photo Finder, the FPS overlay, the File Explorer menu) are not in the Linux version.
- Linux: install steps for Ubuntu, Debian, Mint, Fedora and Arch are in dist/linux/README.md (in English and Arabic), and the main README now mentions the Linux version.

## 2.2.1

- Clipboard history's watchdog is now a small helper that runs beside it and checks once a minute, instead of a Windows scheduled task. Windows does not let PC Butler create scheduled tasks without administrator rights, so the 2.1.10 watchdog never started. The helper starts clipboard history again if it stops, and clipboard history starts the helper again if the helper stops. It closes by itself when you switch clipboard history off.

## 2.2.0

- New tool: Photo Finder (in the Files group, with its own PhotoFinder.exe). Pick a photo and it finds the ones like it on this PC: Similar places finds the same place or scene, Same location finds photos taken nearby (from the photo's GPS), and clicking a face finds that person's other photos. It looks in Pictures, Desktop, Downloads and OneDrive\Pictures by default (Folders… changes that) and indexes them quietly in the background while the tool is open; searches already work on the photos done so far. Everything stays on the PC.
- Photo Finder: a slider sets how alike (or how close) results must be. For a person, pick photos and press "This is them" to find more of them, or "Not them" to stop a look-alike from showing up. Picked photos can be opened, shown in their folder, copied, moved (logged in History) or deleted (to the Recycle Bin, or for good). Photos you moved or copied can be hidden from later searches. You can also drop a photo on the window or choose one with "Choose a photo…".
- Phone app (Android 1.2.17): Photo Finder in the Tools sheet. It indexes the phone's photos in the background (a notification shows the progress and has a Stop button), and works like on the PC: similar places, same location, and tap a face to find that person, with "This is them" / "Not them". Picked photos can be shared, copied or moved to an album, or sent to the bin, with Android asking you first. "Find similar photos" also appears in Android's Share menu for any picture. Not in the Google Play version.

## 2.1.10

- Clipboard history: The list now opens on the item you copied last, not on the first pinned item. Pinned items still sit at the top; press Enter right away to paste your latest copy.
- Clipboard history's shortcut (Win+V) no longer stops working now and then. Windows sometimes quietly drops the keyboard hook that catches it (after a busy moment, or after sleep); PC Butler now puts it back every minute and after the PC wakes up. If the window that shows the list stops answering, the shortcut ends it and opens the list in a fresh one. The background part starts again by itself after a crash, and a small Windows task checks every 5 minutes that clipboard history is still running and starts it again if it stopped. (After you choose Exit, it only keeps clipboard history itself running, as Exit already does.)

## 2.1.9

- Phone app (Android 1.2.16): Hold the floating button to disconnect from the PC. A short tap still sends what's copied; holding it for about half a second stops Courier, says "Disconnected from the PC." and the button goes away until Courier is on again.

## 2.1.8

- Clipboard sharing: files or folders you copy (Ctrl+C) are no longer sent to the connected phone straight away. A small window asks "Send the files you copied to the connected device?" first: Yes sends them, No (or closing the window) does not. Copied text and pictures are shared as before.

## 2.1.7

- Clipboard history now keeps running when PC Butler is closed. Exit in the tray icon's menu (or Quit in the command palette) closes everything else, but clipboard history, while it is on, goes on recording in a small process of its own with no tray icon, and its shortcut keeps opening the list. It also starts at sign-in by itself, even when PC Butler is not set to start with Windows. It stops by itself when you switch clipboard history off, and hands over to PC Butler when PC Butler runs again. (It is not a Windows service because Windows does not let a service read your clipboard; it runs in your own session instead.)

## 2.1.6

- Phone app (Android 1.2.15): Sharing a big file (a video, say) from another app to PC Butler no longer freezes the app while it is copied: the copy happens in the background and Courier opens when it is ready.
- Phone app (Android 1.2.15): Courier's page no longer redraws itself and reads the settings file every 0.7 seconds while another tab is shown, and clipboard sharing and the vault's lock timer no longer reread the settings each time they look (only when they changed).
- Phone app (Android 1.2.15): Screenshot sharing looks only at the newest picture instead of listing the whole gallery each time a photo is added.
- Phone app (Android 1.2.15): Courier's notification can no longer close the app if an update of it fails.
- Phone app (Android 1.2.15): Saved snippets, the phone's Recycle Bin list, the Sorter's undo list and the History are written safely: closing the app or a dead battery while saving can no longer empty them (an emptied bin list left its files impossible to put back).

## 2.1.5

- Faster and lighter in the background: the background agent no longer reads and parses the settings file every few seconds (only when it changes), the companion gives memory back every few minutes instead of every 30 seconds, the performance overlay reads the graphics card only while a game (or the Benchmark tool) is shown instead of all the time, and Courier's link wakes 10 times a second instead of about 64 while nothing is being sent.
- Duplicates (Same content) is much faster on big folders: files of the same size are compared by their first 64 KB first, and only those that still match are read in full.
- Clipboard: pinning, tagging, locking or removing an item from the clipboard list no longer gets lost when something was copied meanwhile. Locking such an item used to leave its text unencrypted on disk.
- Settings and History are written safely: a crash or power cut while saving can no longer leave them cut short (which lost every undo and Recycle Bin restore).
- Sorter: undoing a move that fails (the file is in use) no longer records a wrong name, so trying again works.
- Cleaner: empty folders made in the last day (an installer's work folder, say) are left alone, like new files, and PC Butler's own folders are never touched.
- Booster now shows a Boost that switched on by itself or from the tray icon, and its button switches that one off, instead of quietly undoing it underneath.
- Benchmark and Internet show what was recorded while they are open, and Clear no longer comes back a few minutes later.
- Resume yesterday keeps noting what is open after a shutdown you called off (it used to stop until the next restart).
- Help & about: a new version found there now also appears in the tray icon's menu.
- Courier: a transfer being received whose sender went away stops after ten minutes instead of showing "receiving" for ever; a file that can't be put in place (a name already taken) now fails on both PCs instead of showing as sent; history entries of several files can be removed, and the list no longer redraws every second.
- Search: names starting with Korean, Chinese or full-width characters sort in the right place, and opening search no longer rebuilds the name order each time because of them.
- Scan LAN no longer fails on a PPPoE or single-address VPN connection; the vault says a damaged file is damaged instead of crashing; one failing background task no longer holds up the others.

## 2.1.4

- Clipboard sharing no longer loses what you copied on the PC. Before text or a picture from a phone or another PC replaces this PC's clipboard, what was on it is saved in clipboard history first, even when clipboard history is off and even for passwords a password manager marked private (they stay on this PC and are never sent). Clipboard history also keeps what was already copied when PC Butler starts, so a copy made before the program was open is not missed.

## 2.1.3

- Phone app (Android 1.2.14): Share and Show in folder now work when several files arrive in one go. Share sends exactly the files that came (it used to try every file in the Courier folder, and failed), and Show in folder opens the folder they are in. Open, for several files, opens their folder. When the phone's Files app can't open a folder directly, it opens at the phone's storage and says which folder the files are in.

## 2.1.2

- Screenshots go across with clipboard sharing: with "Share the clipboard" on in Courier, a screenshot you take on the PC (Print Screen, Win+Shift+S or the Snipping Tool), or any picture you copy, lands on the clipboard of your connected PCs and phones, ready to paste, with a notification. A screenshot taken on a phone goes to the connected PCs' clipboards the same way: press Ctrl+V there. The phone asks once for access to its photos to notice new screenshots (the Google Play version of the phone app only receives them). Needs the phone app 1.2.13 or later.

## 2.1.1

- Clipboard sharing now sends files too: with "Share the clipboard" on in Courier, files and folders you copy in File Explorer (Ctrl+C) go to your connected phones by themselves and are saved in the phone's Download/PC Butler Courier folder, with a notification when they arrive. Copying the same files again does not send them twice. Connected PCs are left alone (a copy there is usually just for pasting into another folder), and very big copies (over 2 GB or 500 files) are not sent by themselves: use Courier's page for those. Needs the phone app 1.2.12 or later (Help & about, Get the phone app).

## 2.1.0

- Search can now be instant: switch on "Make search instant" in Settings > Search. It installs a small read-only Windows service (one administrator prompt) that reads the NTFS file table, so a drive is indexed in seconds instead of minutes, and follows the change journal, so changes made while PC Butler was closed are caught at the next start. It serves only you and leaves out other users' folders. Without it, search walks the folders as before. Uninstalling PC Butler removes the service.

## 2.0.5

- Courier: Clear history now empties the Transfers list at once. Before, transfers that had finished since Courier started stayed on the screen (they were only gone after PC Butler was restarted), and when only those were on the list the button did nothing. Clear history also says so when there is nothing to clear.
- Courier: finished transfers turn grey as soon as they finish, and in the history the time and "Done" are now in their own Time and Status columns.
- Courier: a file that is still being sent or received is no longer offered for "Delete (to Recycle Bin)", and Cancel selected says what to select when no running transfer is chosen.

## 2.0.4

- Photos, Terminal, Notepad and other Store apps no longer stop opening after a clean-up. Cleaning "Program log files" also removed every empty folder under AppData, and Store apps cannot start without some of theirs (in AppData\Local\Packages). The Cleaner now removes emptied folders only inside temporary and cache folders, never in AppData, and leaves Store apps' data and databases' own .log files alone. Apps already damaged are repaired once, quietly, the first time this version starts: they are registered again with Windows, keeping their settings and data.

## 2.0.3

- Cleaner no longer fills the Recycle Bin with junk: browser caches, temporary files, crash dumps and the rest are now deleted for good, both when you press Clean and in scheduled cleaning, so the space is freed at once. Before, scheduled cleaning (and Clean, unless you picked Delete for good) sent them to the Recycle Bin, where thousands of cache files such as Chrome's piled up. They are still listed in History. Your own files deleted elsewhere in PC Butler still go to the Recycle Bin.

## 2.0.2

- Exit in the tray icon's menu (near the clock) now closes all of PC Butler: the board, every open tool window and the quick search box close with it. The same happens for Quit PC Butler in the command palette and before an update installs. A tool that does not close within a few seconds is ended.

## 2.0.1

- Every tool now opens maximized, filling its screen without covering the taskbar: Search, Sorter, Cleaner, Courier, Settings, History, Help & about and the rest, and also What's new and the report after an automatic sort. Opening a tool that is already open brings it back maximized. The board, the quick search box, the command palette, Courier's widget and questions, the clipboard list, the drop zone, the performance overlay and dialogs keep their own size.

## 2.0.0

- PC Butler 2.0: the move to small separate parts is complete. The board is how you open everything, every tool is its own window (with its own program file and taskbar button), the background part is its own small program, and the old all-in-one window with its sidebar and Home page is gone. Every tool is on the board; Settings and Help & about are on its header and footer.
- Each tool's window now always opens at its own size in the middle of the screen.

## 1.26.0

- Under the hood, PC Butler's code is split into smaller libraries: one for settings and what all parts share, and one each for files, search, sensors, system tools and Courier, plus one for the look every window shares. The background part loads only the ones it needs (no search, no Courier). Nothing changes in how it works.

## 1.25.0

- The background part is a program of its own now, PCButler.Agent.exe, built without the window framework the tools use, so it is much smaller. It holds the tray icon, the shortcuts, clipboard history, automatic sorting and update checks, usage alerts, automatic Boost, the usage and internet records and Resume yesterday.
- Its right-click menu is now Windows' own menu: open the board, switch each background feature on or off, Sort now, Resume yesterday, install an update, Exit. A left click opens the board, as before.
- What has to appear on screen (the drop zone, Courier and its widget and questions, the performance overlay, the clipboard list, the report after a sort) is shown by a small companion process that runs only while one of those is on, and closes by itself otherwise. Courier runs there too, so the firewall rule and the administrator helper keep working.

## 1.24.1

- The background part now gives unused memory back to Windows also while the performance overlay or the drop zone is on screen (only not while you are using one of its windows).

## 1.24.0

- Each tool has a program file of its own now (PCButler.Search.exe, PCButler.Cleaner.exe and so on, beside PCButler.exe), so Task Manager names the tool that is running. A tool's program file opened by itself opens that tool. Courier, the board and the background part stay in PCButler.exe, so the firewall rule and the administrator helper keep working.
- The background part gives the memory it no longer uses back to Windows once it has started and every few minutes after, while none of its windows is open.

## 1.23.2

- The quick search box is back: Win+F brings up the small search box over whatever program is in front, and Alt+Space the command palette, as before. They run in a small process of their own that loads the saved index when it opens and closes by itself after ten idle minutes, so the index is still not kept in memory all day.
- Settings, Hotkeys: a shortcut another program already uses is reported again the moment you set it (and so is the clipboard list's shortcut).
- Benchmark shows the performance overlay's live readings again (frames per second, processor and graphics card).
- The board shows "Update to …" in its footer when a newer version is out.

## 1.23.1

- The board stays open when it comes up without the focus (started from another program), instead of closing at once.

## 1.23.0

- A lighter PC Butler. Opening it now shows the board: a small floating window in the middle of the screen with six blocks (Files, Clean up, Speed, Network, Share & protect, History). Click a block to see its tools, click a tool to open it, and the board is gone. Type in "Find a tool" to jump straight to one. Esc or a click anywhere else closes the board. A click on the tray icon and the command palette shortcut (Alt+Space) open it too.
- Every tool is a program of its own now: Search, Sorter, Cleaner, Courier and the rest each open in their own window, with their own taskbar button you can pin, and a Board button at the top to get back to the board. Closing a tool's window ends it completely, so nothing it used stays in memory. File Explorer's right-click entries open the matching tool directly.
- Much less memory in the background: only the tray icon and the background features you have switched on (automatic sorting, clipboard history and sharing, hotkeys, Courier, internet and usage tracking, Resume yesterday, the drop zone, the performance overlay) keep running. The file search index is no longer held in memory all day: the Search tool loads it when it opens. With every background feature off, PC Butler does not stay running at all.
- The board's footer shows what runs in the background. Settings, What's new and Help & about are on the board too.

## 1.22.45

- Phone app (Android 1.2.11): fixed the app closing by itself the moment it was opened. The 1.2.10 build was missing the parts Android starts the app with; it is now always built from scratch. Download it again from Help & about, Get the phone app.

## 1.22.44

- Documentation brought up to date: new screenshots of every page shown in the README, in English and Arabic, including Scan LAN and the Get the phone app window; the README now describes Search, the command palette, Scan LAN, the sidebar groups and the Android phone app, and the phone app's privacy policy covers the clipboard features.

## 1.22.43

- Phone app (Android 1.2.10): the Google Play version leaves out "Send what I copy by itself", because Google Play does not allow its Accessibility service for this. Everything else is the same there, including the floating button that sends what's copied with one tap. The phone app downloaded from PC Butler (Help & about, Get the phone app) still has it.

## 1.22.42

- Sidebar: Internet and Scan LAN moved out of Speed into a new group, Network. Speed now holds Booster and Benchmark.

## 1.22.41

- Get the phone app without the Play Store: Help & about has a new "Get the phone app" button. It shows a QR code to scan with the phone's camera, and the same link to copy or open. The link always gives the latest Android app.

## 1.22.40

- New page, Scan LAN (in Speed, under Internet): it lists every device on your network (the same Wi-Fi or cable) with its IP and MAC address, its name, the maker of its network adapter and whether it is online now, with its ping time. Phones and PCs that ignore pings are found too, as every address is also asked for its MAC address. Each device can be copied (its IP, its MAC or all its details), connected to (its web page, its shared folders, Remote Desktop, SSH or VNC when it offers them, or Courier to send it files), given a name of your own, which is remembered, and opened in Info for everything known about it. Devices seen before stay in the list as offline, with when they were last seen. The page scans by itself the first time it is opened.

## 1.22.39

- Phone app (Android 1.2.9), Clipboard: the page opens at once and stays smooth. It used to freeze because it built a card for every saved text at once, showed each text in full (a text copied on a PC can be up to 1 MB), read and wrote the saved list on the screen's own thread, and rebuilt itself again for every time the page had been opened before. Now the list is read in the background, the newest 30 show first with "Show more" for the rest, a long text shows its start (copying or sending it still takes all of it), and the 200 newest unpinned texts are kept (pinned ones always stay).

## 1.22.38

- Search indexing comes back on for sure: 1.22.37 asked PC Butler's administrator helper to do it, and on some PCs the helper did not answer in time. It is now switched back on directly, with one Windows permission prompt (none on PCs set not to ask). It is tried once more on PCs where 1.22.35 to 1.22.37 did not manage.

## 1.22.37

- Search indexing really comes back on now: 1.22.35 could miss a tune-up note written by an older version, so it did nothing. PC Butler now checks the Windows Search service itself, and when it is off because of an old Extreme tune-up it switches it back on at start (Windows may show its permission prompt for the helper once). Store apps such as Terminal, Photos and Copilot start again.

## 1.22.36

- Phone app (Android 1.2.8), Clipboard: a floating button. Switch on "Floating button" and PC Butler's logo floats over every app while Courier is on (Android asks once to let it show over other apps). Tap it and what you copied goes to the PC's clipboard; drag it anywhere and it settles at the side. Also new, "Send what I copy by itself": switch on "PC Butler: send what I copy" in Android's Accessibility settings and whatever you copy in any app goes to the connected PC at once, even with PC Butler closed, and Courier starts with the phone. Android 10 and later let only the app on the screen read the clipboard, so for a split second PC Butler takes the focus to read it: the keyboard of the app you are in may close.

## 1.22.35

- Store apps failing to start ("Windows cannot find '…wt.exe'", and Terminal, Photos or Copilot not opening): when an Extreme tune-up from before 1.22.15 still has Windows Search indexing switched off, PC Butler now switches it back on by itself at start, without asking, and leaves the rest of the tune-up as it is. Windows may show its permission prompt once for the helper.

## 1.22.33

- Courier connects quickly and reliably, on the PC and on the phone (Android 1.2.7). A PC or phone on the same Wi-Fi or network is now found directly in about a second, instead of only through the internet, which many routers would not let through (it then hung on Connecting). A PC that had been asked to connect a few times by the same phone ignored it for half an hour; it now answers every time. A connection that dropped (Wi-Fi switched, phone asleep) is noticed in about 25 seconds instead of up to a minute, so the list no longer shows it connected while it is not. Sending to a PC that stopped answering now fails within seconds with "the other PC stopped answering" instead of hanging, and an ID nobody answers under says so after 40 seconds instead of searching for over a minute.

## 1.22.32

- Command palette: press Alt + Space in any program to open one box for everything. Type a few letters (in English or Arabic) to jump to any page or Settings tab, or to run an action: Sort now, Boost, the performance overlay, the drop zone, Scan for junk, Resume yesterday, Check for updates, Quit. The files that match show underneath, from the same instant index as Win + F. Type "file " to search only files, "=" to work out a sum (also sizes and speeds: "5 GB in MB", "4 GB at 100 Mbps" says how long it takes), and "?" to see these. The commands you use most come first, and each shows its shortcut. It is built the first time you open it and then only hidden, so it costs nothing until then and comes up at once after. Win + F opens the same window for files, as before, now faster after the first time. The shortcut can be changed on Settings, Hotkeys.

## 1.22.31

- Resume yesterday is automatic: when it is on, the apps, folders and files you had open before the PC was shut down open again by themselves, shortly after you sign in. No click needed. The tray panel's Resume yesterday tile still switches it on and off.

## 1.22.30

- Store apps failing to start ("Windows cannot find '…wt.exe'", and Terminal, Photos, Copilot or PowerToys' right-click items not opening): Extreme from before 1.22.15 had switched off Windows Search indexing, and with it off Windows can fail to start Store apps. If a preset still has it off, PC Butler now asks once, at start, to switch Search indexing back on, and leaves the rest of the tune-up as it is. The "Search indexing off" switch in Booster, Advanced now warns about this too. Boost itself never closed or reopened any app.

## 1.22.29

- Phone app (Android 1.2.6), Courier: every file you send or receive has "Open", "Share…" and "Show in folder" under it, and tapping it brings up the same choices plus "Copy full path". "Show in folder" opens the folder in the phone's Files app. Earlier transfers, also from before the app was last opened, are listed under "Earlier" with the same buttons, so their files can still be opened and shared.

## 1.22.28

- Courier: the full right-click menu now also works for files sent or received before 1.22.27. When a transfer has no saved place (or the file was moved), PC Butler looks for a file with the same name and size in the Courier folder, your Desktop, Downloads, Documents, Pictures, Videos and Music, and everywhere Search has indexed, and offers Open, Show in folder and the rest when it finds it.

## 1.22.27

- Courier: right-clicking a file in the Transfers list now offers everything you can do with it: Open, Open with…, Show in folder, Copy (the file, ready to paste), Copy full path, Copy name, Send to another connected PC, Delete (to Recycle Bin) and Remove from list, plus Pause or Cancel while it moves and Clear history. This works for files you sent as well as files you received, also in the list of earlier transfers.

## 1.22.26

- Courier: right-click works on both lists. Right-click a transfer for Open and Show in folder (for a received file), Pause or Cancel (while it moves) and Clear history. Right-click a PC for Send files, Send folder, Send clipboard, Connect, Disconnect, Rename, Ask before taking files and Remove. The row you right-click is the one the menu acts on.

## 1.22.25

- Courier: a file you receive can be opened right away. On the PC, the Transfers list has "Open" and "Show in folder" (also on double-click and right-click), and the corner notice and the Courier widget show the same two buttons when a file arrives. On the phone, a received file has "Open" and "Share…" under it; several files received together can be shared at once.

## 1.22.24

- The phone app, PC Butler for Android 1.2.4, is sent to Google Play for its closed test, built from the latest code.

## 1.22.23

- Sidebar: opening a group no longer folds the others away, so you can keep Files, Clean up and Speed (or any of them) open at the same time. Click a group again to fold it.

## 1.22.22

- The sidebar is shorter: related pages are in groups that fold open right in the sidebar. Click a group to show its pages under it, and click it again to fold it away (one group is open at a time). Files has Search, Sorter, Duplicates and Storage. Clean up has Cleaner, Programs and Shredder. Speed has Booster, Benchmark and Internet. Share & protect has Courier, Clipboard and Vault. History stays on its own below the groups.

## 1.22.21

- The tray icon's panel is a little smaller: tighter tiles, text and spacing, so it takes less of the screen.
- The tray panel has a "Resume yesterday" tile: switch on (or off) reopening the apps, folders and files you had open before the PC was shut down, without going to Settings. When there is something to reopen after a restart, the "Resume yesterday" button is there too, as before.

## 1.22.20

- What's new is short now: every update is listed with a short summary of each change (two or three lines at most), and "Show details" under each update opens its full notes.
- The drop zone looks as it did before 1.22.17 again: the little butler is gone, and everything the drop zone does works as before.
- Move drives: move a big folder or game (or a file) from one drive to another to free space, while Windows and your apps still find it where they expect it. It is copied to the drive you choose (into a "PC Butler moved" folder), every file is checked, a link is left in its old place, and only then is the original removed. If anything goes wrong, nothing changes. Something in use (a game that is running) is not moved until it is closed, and Windows' own folders are never moved. Start it from the right-click menu in Search, from Storage, or from File Explorer's PC Butler menu ("Move drives…"). A folder always gets a link; a single file only when Windows' Developer Mode is on, otherwise it is moved without one.
- History: every move to another drive is saved there with the status "Moved drives", and Undo brings it back to exactly where it was and removes the link (with a progress window, as big folders take a while).
- History: a status filter beside the search box shows only one kind of change: Moved, Moved drives, Undone, Deleted, Restored or Erased. Click the Status column's heading to sort by status. Right-click a row for Undo.
- Storage: choose several files at once. "Large & old files" has a tick box on every row, with Select all and Select none, and the buttons "Move drives…" and "Move selected to Recycle Bin" act on everything ticked. In the space map, Ctrl+click chooses several folders or files, and "Move drives…" moves them together.

## 1.22.19

- Internet: the "Internet usage" section starts folded, showing only its title. Click the title to open it; click it again to fold it away. The tracker keeps counting either way.
- Internet: the section is simpler. It shows only the apps using the internet right now; the period choice and the lists by app and by day are gone. A "Show history" button at the bottom shows how much was downloaded and uploaded today, this week or this month, with the switch to turn tracking off and Clear.
- Internet: the list of apps using the internet right now stays steady. Each app shows its share of the traffic as a bar and a percentage, and its speed averaged over the last 10 seconds; an app stays listed until it has been quiet for a minute, and the order changes only every few seconds instead of jumping around every second.
- Internet: an app made of several programs is one row. SteelSeries GG, for example, runs its engine, Sonar and more, which showed as separate rows; now they are added together under "SteelSeries" (programs are grouped by their maker, Windows' own programs keep their names). Apps that have ended share one "Ended apps" row instead of one row each.
- Internet: counting which apps use the internet is optional and in your hands. "Which apps use it" has a Start button (Windows asks for administrator rights) and, while counting, a Stop button; it stays off until you press Start.

## 1.22.18

- A new, softer typeface: PC Butler now uses Nunito, with Almarai for Arabic. Text is drawn smoothly instead of being snapped to the screen's pixels, and everything is a little bigger (body text is about 16 px instead of 14), so it is easier to read.

## 1.22.17

- The drop zone is now a little butler. He stands on your desktop in his tailcoat and bow tie and reacts to the PC: he takes a nap (eyes shut, Zzz) when nobody has touched the mouse or keyboard for 3 minutes, sweats and goes red when the processor or graphics card reaches 80 °C (or, without a temperature reading, when the processor stays above 85 % busy), raises his arms to catch files you drag over him, and smiles with a little hop when he has them. Everything the drop zone did still works: drop files on him to sort, vault, send, shred or recycle them, drag him to move him, right-click to hide him.
- Resume yesterday (Settings, off until you switch it on): every minute PC Butler notes which apps, folders and files are open. After Windows restarts, a notification offers to open them all again with one click, and the tray icon's panel has a "Resume yesterday" button too. Apps that are already running are left alone; files that an app had open (as it was started with them) open again in that app. Only names and paths are noted, on this PC.
- Internet: a usage tracker. It counts how much the PC downloads and uploads each day over every network adapter, with no administrator rights, and shows today, yesterday, the last 7, 30 or 90 days or this month, the speed right now, and a list by day. With the helper running it also shows which apps are using the internet right now and how much each app used in the period.

## 1.22.16

- The phone app, PC Butler for Android 1.2.3, is sent to Google Play for its closed test. It brings the clipboard sharing, the Tools sheet (Search, Cleaner, Apps, Benchmark, Clipboard, History), the new look and the fixes since 1.0.1 to the Play version.

## 1.22.15

- Booster, Advanced: Extreme no longer switches off Windows Search indexing. With it off, the Photos app could fail to start the first time after a restart, so opening a picture showed "Windows cannot find '…\picture.jpg'" until Photos was repaired. "Search indexing off" is still in the list, now in no preset, for those who want it. If you applied Extreme before, press Apply on Extreme once more to switch indexing back on.

## 1.22.14

- Programs, Updates: a program is no longer offered another maker's program of the same name. winget pairs programs with packages by name when it knows nothing better, so a "Duplicate File Finder" by one publisher was shown VovSoft's Duplicate File Finder 2.1 as its update. Each update is now checked against the installed program's publisher and left out when they differ.
- Programs, Updates: programs whose version winget can only guess (shown as "< 174.2", like Ubisoft Connect or Visual Studio Build Tools) are listed now; before, they were skipped.
- Programs, Essential: Visual C++ Redistributable shows as installed again. Since version 14.50 Windows names it "Microsoft Visual C++ v14 Redistributable", which the tab did not recognise.

## 1.22.13

- Search remembers what you searched for: your recent searches (the last 30) show under the search box on the Search page, and stay after PC Butler restarts. Click one to search again, right-click it to take it out, or press Clear. A search goes in when you open a result, press Enter, or leave it unchanged for a moment.

## 1.22.12

- Clipboard sharing between the phone and the PC, for real now: with Courier connected, text copied on the PC lands on the phone's clipboard (and in its Clipboard page), ready to paste. On the phone, "Send what's copied to PC" (or the Send to PC button on a saved text) puts the text straight on the PC's clipboard, ready for Ctrl+V, instead of sending a text file. What was copied on the phone also goes to the PC by itself when you come back to PC Butler. A "Share the clipboard" switch on the Courier page (and "Share with my PCs" on the phone) turns it off; text that password managers mark as private is never sent.
- The PC's Courier page has a Send clipboard button for the selected PC or phone.
- On the phone, text shared to PC Butler from another app (Share > PC Butler) goes onto the PC's clipboard; before, it was dropped.
- Fixed on the phone: after opening a tool, its tab could keep showing that tool (the Courier tab showed Search); switching tabs now shows the tab's own page.
- Fixed on the phone: Duplicates kept saying "Comparing … file(s)…" under the results after the search had finished.

## 1.22.11

- Search: when broken entries are taken out of the saved index, the drives are indexed again in the background, so the files that were under them can be found again.

## 1.22.10

- Fixed: PC Butler could freeze for good on the Search page, or when going from it to Search settings. A broken entry in the saved index (a folder that led back to itself) made the list work out a path millions of folders long. Such entries are now taken out when the index loads, and a path never goes deeper than Windows allows.

## 1.22.9

- Fixed: on the phone, the Cleaner could freeze PC Butler ("not responding") after Scan files. The scan now runs in the background and shows how many folders it has looked at, and long lists show 40 files at a time with "Show more" (Search too).

## 1.22.8

- Clipboard: a locked item's password can now be as short as one character (it needed at least 4).

## 1.22.7

- Clipboard: a Lock button next to Pin on the Clipboard page. It locks the chosen item with a password (hidden and kept encrypted), unlocks a locked one, or locks an unlocked one again. This was only in the right-click menu before.

## 1.22.6

- Fixed: the Search page could freeze the window ("Not Responding") with millions of files indexed. The list waited for the index while it was being saved, sorted or updated; now it never waits (a line fills in a moment later), the index is copied quickly and written to disk without holding up searches, and a search with millions of results is not run again every second while files change.

## 1.22.5

- Fixed: clicking the tray icon while its panel was closing could stop PC Butler with "Cannot set Visibility to Visible or call Show, ShowDialog, Close... while a Window is closing". The panel now ignores a second close while it is already closing.

## 1.22.4

- PC Butler on the phone has a new look, from a design made in Lovable: darker colors with a mint accent, rounded cards and pill buttons, new icons, and a "PC Butler" bar on every page with its own header and buttons.
- Courier on the phone: the phone's ID sits in one big card with a copy button; a PC's ID is typed in one box with a paste button next to Connect; the settings (received files, how new PCs get in, stop) open in a sheet from the gear button; a PC's actions open in a sheet.
- Sorter on the phone: the count and Sort now on top, folders as chips, and a preview grouped by type that opens and closes.
- Duplicates on the phone: pick how files match with chips; in each group tap the copy to keep and the others are marked Delete; a bar at the bottom shows the space freed and deletes the extras.
- Storage on the phone: the free space shown big, a Scan button in the header, folders with bars, and a delete button on each large old file.
- Vault on the phone: new create and unlock screens with a password eye, three tiles to add files, add a folder or make one, a ⋮ sheet for each file, a bar at the bottom while selecting, and lock settings in a sheet.
- New on the phone: a Tools button on top of every page opens all of PC Butler's tools. Search finds files by name or type in your folders. Cleaner finds installers, files of 100 MB or more and old downloads to remove, and clears PC Butler's own cache. Apps lists your apps with their size, to open, see in Android's app info or uninstall. Benchmark measures the processor and storage for real. Clipboard keeps text to copy again or send to a PC through Courier. History shows what PC Butler did.

## 1.22.3

- Fixed: PC Butler could close with "A new guard page for the stack cannot be created". Search worked out a file's full path one folder level at a time in a way that ran out of room on very deep folders; it now walks the folders in a loop, and a folder is never moved inside itself in the index.

## 1.22.2

- Clipboard page: a new "Replace Windows' clipboard history" switch. On, Win+V opens PC Butler's list instead of Windows' own; off, Win+V goes back to Windows and PC Butler's list opens with Ctrl+Alt+V.
- When a shortcut is taken, the message now says by whom when it can: Win+V is named as Windows' clipboard history. For other programs Windows does not say which one, and the message says so.
- Fixed: recording a shortcut with the Win key (such as Win+F12) on the Hotkeys tab or the Clipboard page now keeps the Win key.

## 1.22.1

- Fixed: the overlay could say "helper is off" while the helper was running, and frames per second stayed empty.
- The tray panel shows only the background features now, each tile with its full name. Sort now, Pause and Report are gone from it: sorting is on the Sorter page, Pause in the window's status bar.
- Sorter: a Review moved files button opens the list of what automatic sorting moved, to approve it or undo it.
- Courier IDs are six digits now, like 205 937: the last six of the nine digits shown before, so the same PC keeps the same ID. A nine-digit ID typed or saved earlier still works.
- On the PC, the ID box takes digits only, typed or pasted (Arabic digits too), with Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+A and Backspace as usual. On the phone, the ID is typed on a keypad of the app's own, with Paste; a keyboard plugged in or the PC's keyboard in the emulator types into it too (digits, Backspace, Enter, Esc, Ctrl+C, Ctrl+V, Ctrl+X, Ctrl+A).
- The Vault is a file manager now, on the PC and on the phone: it takes whole folders with what is in them, and keeps folders of its own that you open, make, rename, move and delete, with files moved between them. On the PC, files and folders can be dragged onto a folder, or dropped in from File Explorer, and the search finds files in every folder. A folder taken out comes back as a normal folder with the same shape.
- Vault: choose how long it stays open without use before it locks (1 to 60 minutes, or never), and whether it locks when PC Butler is closed (on the phone, when the app leaves the screen).
- PC Butler on the phone: Add files… in the Vault works again (the vault no longer locks while Android's file picker is open), and a file opened from the vault is no longer removed while it is being shown.
- PC Butler on the phone: in Arabic the app reads from right to left; Duplicates and Storage share one list of folders; the Recycle Bin says when the space is freed and empties itself after 30 days; Sorter's Undo also removes the folders it left empty; putting a big file back no longer freezes the screen; buttons with nothing to act on are hidden.
- Courier: when a PC wants to connect, or to send files, a pop-up asks right away, on the PC and on the phone, with the code to compare and Allow or Refuse. Closing it leaves the question on the Courier page, where it can still be answered.

## 1.22.0

- New Search page: every file and folder on your drives, found as you type. Space means and, | means or, ! means not, < > groups, quotes keep spaces, * and ? are wildcards, a \ searches the path, and path:, file:, folder:, ext:jpg;png, case: and diacritics: work as in other file search tools.
- Arabic names are found without their tashkeel, and أ إ آ ا, ى ي and ة ه count as the same letter (both can be switched off).
- Win + F opens a search box over whatever program is in front: Enter opens, Ctrl+Enter opens the folder. The shortcut can be changed on the Hotkeys tab.
- Results: sort by name, path, size or date modified; open, open the folder, copy the path or name, rename, or move files to the Recycle Bin (History can bring them back).
- Settings > Search: which drives and folders are indexed, what is left out, and how much memory the index uses. The index is saved, so search is ready at once when PC Butler starts, and changes are followed while it runs.
- Courier is one page and one way of working now: no more choosing between sharing and connecting. Every PC and phone has its own ID, always the same (it comes from the device's own key, made once and kept), and can be reached by it while Courier runs. Type another PC's ID to connect to it.
- The list of your PCs is always there, also while Courier is off: every PC you connected to, and every PC that connected to you. Connect, disconnect, rename or remove each one there. A connected PC stays connected, after a restart too, until you disconnect it; you can be connected to several at once, and files go straight between two PCs.
- Disconnect ends the connection on both PCs at once, and neither connects back by itself. Remove kicks a PC out: it is disconnected and no longer trusted, and has to ask, and be allowed, again. A PC or phone that stops Courier shows as disconnected on the others at once, not a minute later.
- Files that arrive from another PC show a Windows notification, which stays in the notification centre so nothing that came while you were away is missed; a click on it shows the files. On the phone they get a notification of their own.
- Courier: every file sent or received shows a notification in the corner of the screen with its progress bar, the time it has taken and the time left, and Pause (then Resume) and Cancel. It shows while the Courier widget is hidden or switched off, and says how the transfer ended for a few seconds.
- PC Butler on the phone: Courier's notification shows the file on its way with its progress bar, time taken and time left, and has Pause or Resume, Cancel and Disconnect buttons. The Courier tab has a Pause button and the times under each transfer too. A pause on one side holds the transfer on both.
- Each PC chooses what happens when a new PC connects to it: it asks you to allow it, or it lets in the PCs that give the password you set. The phone asks too, with Allow and Refuse.
- Sorter: a category can delete its files instead of moving them (Settings, edit the category, "Delete these files instead of moving them"). They go to the Recycle Bin once they are old enough, the list says so before anything happens, and History can bring them back.
- Clipboard: lock an item with a password of its own (right-click it). A locked item shows nothing of what it holds and is kept encrypted; pasting it asks for the password. Unlock it to paste it again and again without the password, and lock it again when you are done.
- Benchmark: PC Butler records what each app uses of the processor, the graphics card, the memory and the disk, and its internet use while the helper runs, per day for 90 days. The report shows today, yesterday, or the last 7, 30 or 90 days, and can be saved as a spreadsheet.
- Programs: AndroidDC installs, and updates, with Install: PC Butler downloads it from its own GitHub repository and sets it up, without opening its page.
- Programs, Updates: an update is matched to the program of that very name, so its menu's Run, Open file location and Uninstall no longer pick another program whose name starts the same.
- File Explorer's PC Butler menu comes in groups with a line between them: sorting and sharing, then the Vault, then Shred on its own.
- The tray icon's panel has a tile for everything PC Butler runs in the background (automatic sorting, clipboard history, the performance overlay, Courier, Boost, the drop zone, usage alerts, starting with Windows), lit when it is on. A click switches it on or off right there instead of opening the program, and the same switch in the window follows.
- Install this version on every PC and phone that use Courier together.

## 1.21.6

- PC Butler no longer writes to the disk every second. The helper's temperatures and frame counts reach the program through memory instead of the sensors.json and fps.json files, and settings are only written when they change.
- The log (pcbutler.log) stays under a megabyte: the older part moves to pcbutler.old.log. Deleting files adds one line, not one per file, and Courier no longer notes every repeated knock and renewal.

## 1.21.5

- Clipboard: Win+V now opens PC Butler's clipboard history instead of Windows' own, and it is the default shortcut (if you kept the old Ctrl+Alt+V, it moves to Win+V). Any other shortcut can still be set on the Clipboard page or in Settings > Hotkeys.
- Share with Courier from File Explorer: right-click files or folders, choose PC Butler > Share with Courier, and they wait on the Courier page, ready to send (sent at once when one PC is connected).

## 1.21.4

- Settings > Hotkeys: the clipboard history's shortcut can be changed there too, like the others.

## 1.21.3

- Fixed: switching the overlay off could, rarely, close PC Butler.

## 1.21.2

- Frames per second now work without the helper on accounts Windows allows to count frames (members of its "Performance Log Users" group): PC Butler counts them itself, with no permission prompt. Other accounts still use the helper.
- Benchmark: a switch that starts the helper by itself when a game comes up, so frames per second are counted without visiting the page first. Windows asks for your permission once each time PC Butler runs.
- The overlay says why there is no frame rate: "helper is off" when nothing is counting, instead of a dash.
- A game session is no longer cut short by a look at another window: it ends when the game is closed.

## 1.21.1

- Courier has its own encrypted connection code now, the same on Windows and in the PC Butler phone app, so a PC and a phone work together: install this version on every PC that talks to a phone.
- Files shared to PC Butler from another app on the phone are sent by themselves, to the PC that is connected (or as soon as one is).

## 1.21.0

- Right-click menus across PC Butler look better: an icon on each line, a tick on what is on, and submenus that open to the side.
- Clipboard tags work from the right-click menu: tick a tag in its submenu, or type a new one at the foot of the list (several at once, separated by commas).
- Clipboard: deleting an item that is pinned or tagged asks first.

## 1.20.1

- The tray icon opens its new panel with a right-click too; the old menu is gone. A double-click still opens the window.

## 1.20.0

- The tray icon opens a panel, like Windows' quick settings: what the sorter is doing, the processor and memory, tiles for Sort now, Pause, the report, Clipboard, the drop zone and Courier (lit when on), the update when there is one, and Open and Exit. A double-click opens the window; a right-click keeps a short menu.
- The window opens much faster: each page is built the first time it is opened, slow checks (the firewall, Windows Sandbox) run in the background, and closing the window only hides it, so opening it again from the tray is instant. The Vault still locks when the window is closed.
- The program itself starts faster: its code is compiled when it is built, not on your PC each time.

## 1.19.1

- Clipboard: right-click an item, in the list the shortcut opens or on the Clipboard page, for paste, copy, search with Google (a copied picture is searched with Google Lens), open its link or its file's folder, pin and delete.
- Clipboard tags: give items tags such as "work" or "address". Tags show under each item; searching finds them, and "#work" shows only what is tagged so.
- The Clipboard page has two tabs, History and Settings, instead of one long page.
- A clipboard history file that can't be read is set aside as history.broken.json instead of being written over.

## 1.19.0

- Arrange the performance overlay yourself, on the Benchmark page: put its readings in any order, show them in a column or on one line, change its size, slide it away from the corner, and choose the highlight, text and background colours and how solid the background is. Reset the look puts it back as it came.
- The overlay's own look is gentler: the program's font and colours, soft light text and a mostly see-through background.

## 1.18.1

- The performance overlay can show more: video memory (VRAM) in use, memory (RAM) in gigabytes as well as percent, frame time, the graphics card's fan, network speed and a clock. Each has its own tick box on the Benchmark page.
- Home: the processor's temperature has its own line, like the graphics card's, and shows on the Processor card. It needs the PawnIO driver and the helper, or LibreHardwareMonitor running.

## 1.18.0

- Benchmark, a new page: a performance overlay that shows frames per second, processor, graphics card, memory and temperatures in a corner of the screen. PC Butler notices a game when it fills the screen and shows the overlay by itself; it can also stay on all the time. It is off until you switch it on.
- Frames per second are counted by the administrator helper, by listening to Windows' own "frame shown" events. Nothing is added to the game, so anti-cheat systems are not touched.
- Game sessions: for each game the overlay measured, the average and highest frame rate, the slowest 1%, and the hottest temperatures.
- Processor temperature for Intel and AMD: with the free PawnIO driver installed (the Benchmark page has the link), the helper reads the processor's own temperature for the overlay and the Home page.
- Settings has a Hotkeys tab: shortcuts that work in any program, to open PC Butler, sort now, start or stop Boost for the program in front, show or hide the overlay or the drop zone, and open Courier.
- Booster: the Advanced tab is now the last one.

## 1.17.0

- Booster has an Advanced tab: lasting changes that make the whole PC lighter, in four presets (Low, Medium, High, Extreme) or a choice of your own. They cover Game Mode, background game recording, tips and promoted apps, the power plan, transparency and animations, and (with administrator rights) telemetry, SysMain, search indexing and a few rarely used services.
- Undo all changes: what each setting was is written down before it is changed, and one button puts everything back.
- Settings: a switch that stops Windows updates until you switch it off again (administrator rights). Security fixes stop too, so use it with care.
- Settings: rename the PC (administrator rights and a restart).
- Internet: the PC's local and public IP address, each with a Copy button.
- Courier: every transfer shows the time elapsed and the time left, and can be paused and resumed from either PC.
- Courier IDs are digits only now: nine digits, like 418 205 937. Every PC gets a new ID, and both PCs need this version to find each other.

## 1.16.0

- Courier is quicker and simpler. The first time, choose "Share from this PC" or type the other PC's ID and press Connect; after that Courier starts with PC Butler and stays connected, with no clicks.
- Shorter IDs: six characters, like K7M-2QX, with a Copy button. They can be typed in any case, and look-alike letters (O, I, L) are read as digits.
- Connecting is much faster: about 10 seconds the first time instead of up to a minute, and a second or two to a PC connected before.
- The Courier widget: a small window that appears while PCs are connected. Drop files on it to send them (it asks which PC when there are several), answer a pairing right there, and watch each file go with a progress bar and its speed, sending or receiving.
- Files from a paired PC are taken without asking; this can be switched back to asking, per PC.
- IDs from earlier versions change to the new short ones: a client that was paired finds its host again by itself.

## 1.15.1

- One copy only: a double-click on the tray icon, or starting the program again, never opens a second window, and a copy started as administrator never runs beside another.

## 1.15.0

- Courier is now a host and its clients. One PC is the host; every other PC, on any network, connects to it by its ID and stays connected (it finds the host again by itself). Files go between the host and each client, and from one client to another through the host, which keeps no copy.
- Courier works across the internet only: nothing is opened to the local network any more.
- The host asks its router to forward a port (UPnP or NAT-PMP), so clients get straight through, even from mobile data.
- IPv6: the host is also reachable over IPv6, which on many connections needs no port at all.

## 1.14.0

- Portal is now called Courier.
- Courier over the internet: every PC has a 12-digit ID. Switch on "Reachable over the internet" on one PC, type its ID on the other, and the two connect directly, with no server in between.
- IDs are looked up in the public directory that torrent programs use; files never pass through it. Not every pair of networks can link directly (mobile data often can't).

## 1.13.0

- Portal: send files and whole folders between two PCs running PC Butler, straight over your own network. Nothing goes through the internet.
- Pair two PCs once by comparing a six-digit code on both screens. Everything sent is encrypted.
- Progress, speed and Cancel on both PCs; a transfer that loses its connection carries on where it stopped.
- The drop zone can send what you drop on it to another PC.

## 1.12.2

- Licence: PC Butler is now proprietary software (all rights reserved). It stays free to download and use. Versions up to 1.12.1 remain under the GPL v3 they were released with.

## 1.12.1

- Launch: the launch screen comes up first, and everything else starts behind it. While it shows, the Cleaner scans and the Programs page reads the installed programs and checks for updates, so the results are waiting.
- Clipboard: picking an item now pastes it into the program you were in (before, it was only copied).
- Programs: every list has tick boxes, and a right-click menu for each program: Run, Open file location, Update and Uninstall when it is installed; Install or open its page when it is not. Essential and Recommended apps list the installed ones first.

## 1.12.0

- Clipboard: a new page and a clipboard manager. Turn it on to keep what you copy (text, files and pictures, up to 500 items by default, or any limit you set), search it, pin items, copy them back or delete them. A shortcut (Ctrl+Alt+V by default, changeable) opens the list in any program: pick an item and it is pasted there. Items that password managers mark as private are skipped.
- Home: the "Last restart" card is now called Uptime.
- Settings: a Windows Sandbox switch turns Windows' throwaway, safe copy of Windows on or off (administrator rights and a restart), with a button to open it. It needs Windows Pro, Enterprise or Education.
- Programs: the Essential apps and Recommended apps lists are rearranged. Essential: Chrome, WinRAR, Visual C++ Redistributable, .NET Desktop Runtime 8, Discord, Steam, Git, MPC-HC, Visual Studio Code, TeraCopy and WizTree. Recommended adds GitHub Desktop and MSI Afterburner.
- Recommended apps: added EchoSub, EchoSub Lens and ATS CV Studio (installed from their latest GitHub release, checked against its checksum), AndroidDC (opens its page) and Prayer Times Reminder (from the Microsoft Store).

## 1.11.1

- Recommended apps: added WinRAR, Google Chrome, Git (with Git Bash), Media Player Classic (MPC-HC) and WizTree. The list now starts with WinRAR, Visual Studio Code, Discord, Chrome, Steam, Git, MPC-HC, TeraCopy and WizTree.

## 1.11.0

- Programs: two new tabs, Essential apps and Recommended apps. Each lists well-known free apps, shows which are already installed, and installs the ones you select through winget.

## 1.10.2

- Settings: the language choice is now at the top of the page.

## 1.10.1

- Settings: "Start PC Butler when Windows starts" and "Sort automatically" are now two separate switches. Before, one button did both. The installer offers them separately too.
- The program, window and Task Manager icons also show the logo without the dark square.
- The tray icon and the "PC Butler" entry in File Explorer's right-click menu show the logo on a transparent background, without the dark square.

## 1.10.0

- New look: the new PC Butler logo, a refreshed colour palette and the Manrope typeface.
- Home page: ring gauges for the processor, graphics card, memory and time since the last restart, a free-space bar, and two panels for storage and the neatness score.
- Sidebar and top bar: the logo beside the name, the open page marked with a dot, and a simpler top bar.

## 1.9.1

- Right-click in File Explorer: a "PC Butler" submenu with Sort into its category folder, Lock in the Vault and Shred, for one or many files and folders at once.
- Storage: an All drives tab shows how full each drive is; click one to measure it.
- Booster and Help & about: tidier pages, each setting a row with its switch on the side.

## 1.9.0

- Shredder: deep delete. Files are overwritten with random data and then deleted, so recovery tools find nothing. It has its own page and cannot be undone.
- Drop zone: a small tile that stays on top. Drag files or folders onto it to sort them, lock them in the Vault, shred them or recycle them. Hide it from its right-click menu, the tray menu, or Help & about.
- Right-click in File Explorer: "Process with PC Butler" now also offers Lock it in the Vault and Shred it.
- Windows 11: a switch in Settings chooses between the classic full right-click menu and the short one.
- Settings: the File Explorer, drop zone and automatic-sorting switches are now on the Settings page, and Save settings is at the bottom.

## 1.8.0

- Right-click a file or folder in File Explorer and choose "Process with PC Butler": sort it, sort a folder's files, or recycle a file. On Windows 11 it is under "Show more options". It can be switched off in Help & about.
- What's new: after an update, a window lists what changed. It is also under Help & about.

## 1.7.0

- Graphics-card temperature for every card (AMD, Intel, NVIDIA), with no administrator rights.
- Processor temperature and fan speeds are shown when LibreHardwareMonitor is running.
- The window always opens maximized.
- Speed-test results are kept, with a Clear history button.
- Programs: a Drive column, a filter by drive, and double-click opens the program.

## 1.6.0

- Programs page: every installed program in one list.
- Uninstall, then choose which leftovers to remove (folders, shortcuts, its registry key).
- Updates through winget.
- Internet page: a speed test for download, upload and response time.
- History: a Clear history button.

## 1.5.0

- Boost can pause three Windows services (Print Spooler, Telemetry, SysMain) through the optional administrator helper, and resumes them afterwards.

## 1.4.0

- Boost: one program runs at high priority while background programs step back, on the high-performance power plan.
- Everything is put back when Boost stops, even after a crash.
- Boost can switch on by itself while programs you list are running.
- Optional memory trimming for background programs.

## 1.3.0

- Home page: processor, memory and graphics-card use, free space, last restart.
- Neatness score out of 100, with the reasons it lost points.
- The tray icon shows processor and memory use and warns when they stay nearly full.
- Optional helper with administrator rights for the motherboard's temperature and fan sensors.

## 1.2.0

- Sorting and cleaning can run daily or weekly at a time you set.
- Cleaner: privacy categories (recent-files list, program logs).

## 1.1.0

- Storage page: a map of what fills a folder, and a list of large files not used for a long time.

## 1.0.3

- Every list can be sorted by clicking a column heading.

## 1.0.2

- Vault: a recovery key file lets you set a new password if you forget it (Vault page, Recovery key…).
- The tray icon's menu has the program's dark look and shows whether automatic sorting is on.

## 1.0.1

- Arabic flips the whole window to right-to-left.

## 1.0.0

- First release: Downloads Sorter rebuilt in C# as PC Butler.
