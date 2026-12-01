# Panel and items

## Position and behaviour (Settings → Panel)

- **Screen edge:** left, right, top or bottom, on any monitor. Width of a left/right panel: 56-240 px.
- **Docked:** other windows adapt to the panel. **Auto-hide:** the panel lies over the windows and appears when the mouse reaches the edge. The *compact panel* option (sized to the content, centred, rounded) is for a top/bottom panel in auto-hide mode.
- **Game mode** turns on by itself when a game from the library is in the foreground: the panel and desktop widgets hide, panel sensors, ping, search and security watch pause, and NeoBar's memory is released for the game. Only the overlay, the frame limiter and system watch keep running. The *Fullscreen programs* option does the same for fullscreen video or a presentation.
- Start with Windows; run always as administrator (no UAC prompt at start); the welcome window and quick setup (*First launch*).

## Items (Settings → Items)

Programs, folders, sites, groups, separators and widgets. Add them with the buttons under the list, or **drag a shortcut, folder or link onto the panel**. *Shortcuts…* imports from your desktop, *System…* adds This PC, Recycle Bin, your user folders and Windows settings.

- **Order:** ▲ ▼ buttons or drag. Widgets always stay at the top of the panel.
- **Icon:** automatic (from file or folder), drawn in the theme's style, downloaded once from the site, or your own file (.ico, .png, .jpg, .bmp, .exe, .dll).
- **Groups:** a header with the items below it, either expanded or as a compact 2×2 tile with thumbnails; each group can have its own colour.
- **Search tags:** comma-separated words that help you find the item.
- **New programs:** when a program or game is installed (its shortcut appears in the Start menu), a notification offers to add it - click it and choose a group (Settings → Panel → *Offer new programs*). Uninstall, help and website shortcuts are skipped; while you're playing or away the offer waits.
- **Missing programs:** if a program or game was uninstalled, its item is dimmed and marked *not found*. Clicking it offers to remove it from the panel; *Remove missing (N)* in the list (or in the item's right-click menu) removes all of them at once. Nothing on the disk is touched; websites, network paths and unplugged drives are never treated as missing.

## Appearance (Settings → Appearance)

Icon size 24-96 px, labels below/above/hidden, hover effect (zoom, lift, glow), smooth animations, label font, theme. See [[Wallpapers and themes]].

## Search

A search box on the panel and a global hotkey (Settings → Search). The *Computer* tab finds all files and folders: an NTFS index when NeoBar runs as administrator, otherwise Windows Search. The NTFS index keeps itself up to date from the drive's change journal and frees its memory after 10 minutes without searching. NeoBar can also suggest programs and games that are not on the panel yet.

In the *Panel* tab the search box is also a calculator: `2+2*3`, `sqrt(2)`, `15% of 80`, and unit conversion: `10 km in mi`, `100 f to c`, `2 gb to mb`, `90 km/h to m/s`. Enter copies the result.

## Profiles

Each profile has its own items, settings, notes, game list and theme. A profile may be protected with a PIN (deleting it asks for the PIN). Settings → Data: export a profile to a `.nbpack` file, import it, or reset to defaults (the old copy is kept as `neobar.ini.old`).

Clicking the avatar opens the profile window. At the bottom is **Computer**: sleep, hibernate (if enabled in Windows), lock, sign out, restart and shut down. Sign out, restart and shut down only work on a second click within a few seconds - a stray click closes nothing. *Timer and more…* opens the **Power** window: what to do (shut down, restart, sleep, hibernate, sign out) and when - in 5 min…3 h or at a set time; a notification appears a minute before, and clicking it cancels the timer. It also has turning off the screen, switching user, restarting into UEFI (BIOS) or into advanced startup. Nothing is closed by force: Windows first asks you to close apps with unsaved work. The timer runs while NeoBar is open; if the time passed while the computer was asleep, the action is canceled rather than run right after waking up.

Back: [[Home]]
