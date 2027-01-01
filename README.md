# Battery Widget (C#)
<img width="1600" height="900" alt="ffeac4d3-bf39-46b4-b786-902343a2802b" src="https://github.com/user-attachments/assets/802874be-3dc9-45bc-91ea-22f102745992" />
<img width="1630" height="657" alt="67598a59-4d53-4ade-8b89-0e7ea5bfd138" src="https://github.com/user-attachments/assets/0553be02-d40b-4c6f-b4b5-5710d4562544" />
<img width="1500" height="360" alt="0892d2c2-9091-4ef2-ba07-da5c5e479d19" src="https://github.com/user-attachments/assets/84124508-2433-49d3-ac86-b16bc62ac5cd" />
<img width="1034" height="640" alt="d1526732-b062-4618-8977-1274db7d949c" src="https://github.com/user-attachments/assets/8c98bbcd-32e5-4e36-be2f-b04f176b2259" />




One portable file: `BatteryWidget.exe`. Runs on Windows 10 and 11 as it is – no installation, no other software.
Settings are kept next to the exe (`BatteryWidget.json`, `SystemMonitor.json`); the first start imports the settings of the
earlier (Python) version.

- **Battery widget** – mice, keyboards and headsets read directly: Logitech (HID++, incl. G535/G733/G935/PRO X headsets),
  Razer, ASUS ROG, MonsGeek/Akko/Epomaker, ATK/VXE, HyperX Cloud II / III / III S / Alpha / Flight / II Core,
  SteelSeries Arctis 1/7/9/Pro Wireless and Arctis Nova 5/7/7+/Pro Wireless, Corsair Void/Virtuoso/HS headsets,
  Keychron mice, MCHOSE mice, any device using the standard HID battery report, and Bluetooth devices Windows knows the level of.
  G HUB and HeadsetControl are used if they happen to be there, but are never needed.
- **System monitor** (off until you turn it on: right-click → *Other widgets*) – CPU/GPU temperature, clock, load and power, fans, memory, drives and network (built-in
  LibreHardwareMonitor 0.9.6, MPL-2.0). CPU and motherboard sensors need administrator rights (right-click →
  *Program and updates → Run as administrator*) and the free PawnIO driver once (*Choose what to show…* → *Install PawnIO…*).
  Only the hardware behind the values you chose is read, and drives at most twice a minute, so a sleeping drive isn't woken for nothing.
  On the taskbar everything you chose is shown; fewer: right-click → *Show on the taskbar*.
- **Weather** (off until you turn it on) – now, today and tomorrow; click the icon or the temperature for the next 24 hours and 7 days.
  Location: automatic (Windows' location service, else the IP address) or right-click → *Location → Set location…*.
  °C/°F, wind in m/s, km/h or mph. Forecast from Open-Meteo (free, no account).
- **Screen-off timer** – the screen button; a pop-up confirms the new time.
- **Recycle bin** – shows whether it is full. Click to open it, right-click for *Empty* and *Open*, drop files on it to throw them away.
  Six icons, *Lock position* and the other settings: right-click → *Menu*.
- **Streaming** – a button that opens your own streaming page (hosted on Li'Server) to share the screen with friends. It is red
  while you stream. When somebody writes there, the message pops up in the corner and you can answer. Set-up: the page's address,
  your name and the browser; after that a click goes live. Downloaded from a Li'Server (its */releases/batterywidget/* page, or *Settings* on
  the streaming page), the button is there from the start and the address is filled in: Windows notes where a file came from, and the widget
  reads that note once. It also takes the address of a streaming page that you have just copied. *Lock position* and the look: right-click → *Menu*. Off: right-click → *Menu* → *Hide this widget*.
  *Stream to YouTube* in its menu opens the studio of that page, for its owner: chosen windows, each with its own sound, to your own
  channel. With *Follow my windows* there, the widget tells the studio which of the chosen windows is in front, and nothing else.
  When you press the button it asks which browser to use, if you have more than one; *Always use the one I pick*, or right-click →
  *Menu → Browser*, makes it stay. Chrome and Edge stream best: Firefox can't use the graphics card for it.
  A right-click on the button starts or stops the stream; everything else is under *Menu*. *Stop stream* works for a page that was opened with the button:
  its note to the page is signed, so nobody else in the room can stop you.
  The browser's bar "… is sharing your screen" is taken away for that page, so that it isn't in the picture; off: right-click → *Menu* → *Remove the browser's sharing bar*.
- **In-game overlay** (off until you turn it on: right-click → *Other widgets → In-game overlay → Show it in games*) – temperature, load, clock and watts of the processor
  and the graphics card, memory and frames per second over a game, and only there. Six designs, each with the
  same settings: lines, values, place, size, colors, plate, and your own names for the lines. It is a window of its own on top of the game:
  nothing goes into the game, and clicks go through it.
  Six places, or anywhere: *Move it with the mouse…* puts a frame around it; drag it, right-click it for its style, colors and size, then press *Done*. It can be on another screen too. It stays when you click
  outside the game, as long as the game can be seen there; off: *Games → Keep it when I click outside the game*. Frames per second (counted by Windows' event tracing) and the processor's temperature
  need administrator rights. Games that use the old exclusive full screen can hide it: choose *borderless* there.
- **Overclock** (right-click → *Tools → Overclock…*, NVIDIA cards) – core and memory clock, power limit, temperature limit and fan, with presets.
  New settings go back by themselves after 20 seconds unless you press *Keep*; after a crash nothing is set at the start; nothing is stored in
  the card. Needs administrator rights. Voltage isn't touched. Close other overclocking programs first.
  With the address of a Li'Server streaming page, presets can be shared: everybody with the same card sees them under *On the server* and can put
  their own there (*Save as…*). Only the preset's name, its numbers, the card's model and the name you choose are sent.
- **Cloud settings** (right-click → *Tools → Cloud settings…*, with the address of a Li'Server streaming page) – whole sets of settings that everybody can load:
  put yours there under your name, or pick somebody else's from the list, with a picture of each. Your own settings are kept until you press *Keep these*: *Go back to mine* puts them
  back. The system monitor looks for the same kind of sensors on your PC and says what isn't there. An overclock can go along; it is never set without a question that
  names the graphics card it was made for and yours, and then it is tried for 20 seconds as always. What goes along: which widgets are on, their look and size, what the system
  monitor shows, the overlay, and the name you choose. Not your devices, your place, the address of your stream or where the widgets lie.
- **Taskbar looks** – right-click → *Look → Style*: rings, a line under the icon, battery, filled icon, two rows, segments, lowest first,
  capsules or upright gauges.

## Menus
Right-click a widget. Every widget's menu has the same order: what you can do with it, what it shows, *Look*, *Position*, *Lock position* and *Hide this widget*;
then the same four lines everywhere: *Other widgets* (a tick: it is on, and its whole menu is in there; no tick: a click switches it on), *Tools* (*Cloud settings…*, *Overclock…*,
*Always on top*), *Program and updates*, and *Quit*. The recycle bin and the streaming button have only their one or two actions there, and the rest under *Menu*.
The tray icon lists all the widgets.

## Device apps
Click a device in the battery widget to open its maker's app: Logitech G HUB (Logi Options+ for MX devices), Razer Synapse,
SteelSeries GG, Corsair iCUE, ASUS Armoury Crate, HyperX NGENUITY, MCHOSE M HUB, MonsGeek/Akko, Keychron Launcher (web),
Windows Bluetooth settings for Bluetooth devices. Standard install folders first, then installed apps (desktop and Store)
by name; if nothing fits, a window lets you pick an app or browse for a program – remembered for that device and its maker.
Right-click a device → *Open …* / *Choose app for …*.

## Device apps
Click a device to open its maker's app: G HUB (Logi Options+ for MX devices), Razer Synapse, SteelSeries GG, Corsair iCUE,
ASUS Armoury Crate, HyperX NGENUITY, MCHOSE M HUB, MonsGeek/Akko, the Keychron web launcher, or Windows' Bluetooth settings.
The usual install folder is checked first, then every installed app (Store apps too); if none is found you pick one, and the
choice is remembered for that device and its maker. Right-click a device → *Choose app…* to change it.

## Desktop
- One theme for all widgets (Look → Theme → *Same theme for all widgets* to switch it off and style each one on its own).
- Drag anywhere on a widget; right-click anywhere on it for its menu. Widgets snap together (and to the screen edge)
  and then move as one; **Alt + drag** moves a single widget away. **Shift + drag** reorders the values inside one.
- Look → *Blend with the wallpaper (frosted glass)*: the wallpaper behind the widget, blurred and tinted.
- Position → *Part of the wallpaper (behind desktop icons)*: the widget lives in the wallpaper layer, so desktop icons
  and the selection box go over it; it still answers clicks, drags and right-clicks.

## Updates
Every copy checks quietly at start whether this repository has a newer release, and offers **Update now / Later /
Skip this version**. Update now downloads BatteryWidget.exe, checks its SHA-256, swaps the file and restarts.

**Publishing a new version** (no compiler needed – GitHub builds it):
1. Upload the changed files to this repository.
2. *Releases → Draft a new release* → *Choose a tag* → type a higher version, e.g. `v3.6.2` → *Create new tag* →
   write what's new → **Publish release**.
3. GitHub Actions builds `BatteryWidget.exe` (version from the tag, update source = this repository), checks the sensor
   library's checksum and attaches the exe and its `.sha256` to the release (about 2 minutes, see the *Actions* tab).

The repository must be **public** so the apps can read its releases.

Not supported yet: Corsair wireless mice/keyboards, Sony INZONE, Audeze, Roccat headsets.

Build by hand (Linux/Mono): `python3 tools/get_lhm.py && python3 res/make_res.py res/icon.ico res/app.res 3.6.1 && ./build.sh out/BatteryWidget.exe`

## Code signing policy
See [CODE_SIGNING.md](CODE_SIGNING.md) – including the privacy policy.
