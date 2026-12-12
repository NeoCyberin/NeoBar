# Widgets

Widgets sit at the top of the panel; click one to open its window. Order them with ▲ ▼ or drag; the eye in the list hides a widget from the panel (it can still be shown on the desktop).

| Widget | What it does |
|---|---|
| **Time & date** | Clock, calendar, public holidays (from date.nager.at), world holidays and international days (UN days, Chinese New Year, Passover, Hanukkah, Ramadan, Eid - marked without notifications), your own dates, alarms, timers, stopwatch, desktop clocks (digital, analog, calendar) - shown in the window as live previews, and each analog marking style (none, 12·3·6·9, 1–12, 1–12 and 13–24) has its own preview. Clock accuracy can be checked against a time server. |
| **Maps** | Roads (OpenStreetMap) or satellite, place search, a ruler with distance and approximate travel time, a road route (car, bike, on foot), notable places nearby from Wikipedia articles. See *Maps* below. |
| **Weather** | Current weather, hourly and weekly forecast, weather themes, European/American units. |
| **System monitor** | CPU, GPU, RAM with graphs (and the integrated GPU, if any); *Specs*; *Devices* - devices and drivers (see [[Tools]]); *Tasks* - processes and services; *Analysis* - recording the load of an app (or a group with its children) or the whole-system history for the day. Temperatures can be shown in the tray as separate icons (Settings → System): CPU, GPU (edge, hotspot, memory), integrated GPU, drives - each in its own color. |
| **Network** | Download/upload speed, ping, adapters, Wi-Fi, firewall switch. Diagnostics: ping, traceroute, ports; DNS check (a DNS server IP in the field - does it work and is it faster than yours; a site name - how different DNS servers see it; empty - do your DNS servers work); local network scan. |
| **Storage** | Drives with free space; health (SMART), speed, maintenance and formatting; *Cleanup* - Windows junk; *Recovery* - deleted files and folders from a drive or USB stick. |
| **Battery** | Charge and power state (shown only on devices with a battery). |
| **Notes** | Notes on the desktop; they can be locked in place and saved to a file (.txt or .rtf - header menu). Next to the lock there are two buttons: *Hide* (the eye; the note stays in the *Hidden* tab of the notes window, off the desktop) and *To trash* (restorable for 30 days, then deleted). Links (http/https) are highlighted: Ctrl+click opens them while editing, a plain click on a locked note on the desktop. |
| **Palette** | Eyedropper, colour models (HEX and others), swatches, one click copies HEX. |
| **Dice** | d4-d20, several dice at once, your own names for the sides, history. On the panel - a die of the chosen shape (flat outline) with the result. |
| **QR code** | Text, link, Wi-Fi, contact, e-mail, SMS, phone, location; error correction level; logo in the centre; save as PNG or SVG. |
| **Security** | Checks files, processes, autostart, services and settings; the *Encryption* tab - hashes, text and file encryption. See [[Tools]]. |

## Maps

- **Layers**: *Roads* - OpenStreetMap; *Satellite* - cloudless Sentinel-2 imagery (EOX, about 10 m per pixel). A more detailed satellite layer (down to single buildings) is Esri World Imagery with your own free ArcGIS key (the key button next to *Satellite*; the key is kept in the profile's `arcgis.key` file, Esri tiles are not saved to disk). The road map is *By time* by default: dark after sunset at the place from the weather settings (the same for the location picker in settings), light during the day; the button on the right switches *By time* / *Light* / *Dark*.
- **Moving**: drag, the wheel or `+` `−` to zoom, double-click to zoom in, arrow keys to pan, the house button - to the place from the weather settings.
- **Search**: a city, address, place name or coordinates (`50.45, 30.52`); from 3 letters towns and cities are suggested, Enter searches everything (streets, houses, places).
- **Ruler**: a click adds a point (up to 25), right-click or Backspace removes the last one, Esc clears. Below - the straight-line distance and approximate time on foot, by bike and by car (from the distance, offline). *Road route* builds a real route for the chosen mode and shows its length and time.
- **Notable places**: landmarks, museums, parks and more that have Wikipedia articles in NeoBar's language - in the visible area from zoom 11. Click a marker for a description, *Wikipedia*, *From home to here* or *Add point*.
- Right-click on the map: copy coordinates, measure from here, from home to here, center.
- **Network and privacy**: only what is visible is loaded, and only while the window is open; search, routing and Wikipedia requests happen on your action and at most once a second; everything is cached in the `cache` folder (tiles up to 300 MB, the oldest are removed). Services: OpenStreetMap, EOX, Photon (komoot), FOSSGIS (routing.openstreetmap.de), Wikipedia - their credits are always shown at the bottom of the map.

## Widgets on the desktop

Most widgets can be put on the desktop (the screen button in the widget's window). Drag a widget to move it, the corner to resize it: the size has limits, so the small captions always stay readable. The lock pins it in place (clicks go through to the desktop); the slider sets transparency. Large captions (time, temperature, totals) use the theme's notes font - Settings → Appearance → *Notes font in desktop widgets* turns this off. Widgets and notes move freely, stick near a screen edge or a neighbouring widget, and settle on a grid when released (Settings → Panel → *Snap widgets to a grid*; hold Alt to drag freely). Desktop icons that end up under a widget or note are moved to the nearest free spot of the icon grid (Settings → Panel → *Icons not under widgets*; doesn't work while Windows' *Auto arrange icons* is on).

## Process analysis (System monitor → Analysis)

Pick a process in *Tasks* and press **Analysis**. A window in the middle asks how often to sample (0.5-10 s) and where to save the log, then **Start recording**. While recording you see a live graph; afterwards a player: drag along the graph or press play (speed is a slider, ×1 - ×600), and the table shows the value at that moment and the minimum, maximum, average and 95th percentile for every metric. The player row tells you what you are looking at: a red **Live** button with a blinking dot - recording is running and the graph moves; a plain button with a red ring and "viewing the recording" - you scrubbed back (click to go back live); when not recording - *Recording finished* or *Saved log*.

Metrics (each has a tooltip explaining it in plain words):

| Metric | Meaning |
|---|---|
| **CPU** | share of the whole processor (all cores) used by the process |
| **GPU** | graphics card load from this process, as in Task Manager |
| **Video memory** | graphics card memory used by the process |
| **RAM** | memory the process occupies right now |
| **Committed** | memory the process reserved just for itself (including the page file); steady growth means a memory leak |
| **Read / Write** | data per second the process reads and writes (disks, network, devices) |
| **Handles** | open files, registry keys, threads; steady growth means a leak |
| **GDI / USER** | drawing objects and windows; Windows allows up to 10,000 per process |

Every sample is written to a CSV log right away (it opens in Excel), and a summary goes next to it as a .txt file. Recording continues when the monitor window is closed and stops by itself when the process exits. *Open log…* plays back an earlier recording; the ‹ › arrows step through logs in the same folder, the bin deletes the shown log with its summary (to the Windows Recycle Bin), and the cross removes the results from the window (the files stay).

Hover the graph to see the exact value and time. Minimum and maximum are marked when the line really changes (a zero minimum is not marked). Old logs are deleted automatically by the common setting **Settings → Diagnostics → Log retention**; the same page has *Open* and *Clear* for all analysis recordings.

**Process groups.** The *Together with child processes* switch in the new-recording window sums the process and everything it started (browser tabs, launcher and game); new children are added automatically, and recording continues while any process of the group is alive. Critical alerts during recording are marked on the graph with a red line (hover to see what happened) and go into the .txt summary.

## System watch (Settings → System)

Every 5 seconds NeoBar watches the sensors (cheap - the same shared polling the widgets use):

- **Critical alerts** - CPU or GPU overheating (limits are configurable, 95 and 90 °C by default), video memory above the limit (95% by default), RAM above 95% (listing the largest users), one process using too much memory (half of all by default). The condition must last ~15 s, and the same alert comes at most once per 10 min. Each goes into the **alert log** (`logs\alerts.log`), the history, and as a mark into a running process analysis.
- **Daily history** - every minute the highest temperature and average load of CPU, GPU, memory and video memory; kept in `history.csv` next to the program. Shown in **System monitor → Analysis → Daily history** together with events: NeoBar alerts and Windows log findings (graphics driver hangs, memory shortages, sudden shutdowns). The system check uses it to explain failures: whether the GPU was hot when the driver hung, whether the load was at its limit before a sudden shutdown.
- **After-game report** - for games longer than 2 minutes: FPS (average, 1% low, lowest - when the overlay is on for that game), temperatures and load, alerts during the game. Written when the game process exits (minimizing doesn't end the session; time spent minimized is listed separately). Arrives as a notification; the full report goes to `Documents\NeoBar\Games`.
- **Sensor update rate** - *Update sensors every* (0.5-5 s) for panel and desktop widgets, tray temperatures and the System monitor; *When the screen is off* - a slower rate while the screen is off or the PC is locked (10 s by default). The game overlay has its own rate.

## Location and weather (Settings → Location & weather)

NeoBar can detect your location with the Windows location service or, if that is off or gives nothing, by IP address (city-level accuracy; an IP shows the provider's city). Without GPS, Windows finds the location from nearby Wi-Fi networks, so a desktop PC with wired internet and no Wi-Fi usually gets no location from it - that is normal; Settings → Diagnostics explains which case you have. Without permission you set the city by hand: type 3+ letters, or click on the map (OpenStreetMap). The time zone can follow the location. Downloaded data (weather, holidays, map tiles, icons) is cached; without internet the saved data is shown.

Back: [[Home]]
