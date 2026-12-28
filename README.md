# DCS-ATC Warbirds (1944 USAAF Edition)

**Standalone All-in-One WWII Radio & ATC Package for DCS World**  
*Powered by **Iceman1991's DCS-ATC** (now [**DCS Theatre Control**](https://github.com/Iceman1991/DCS-ATC-Release)) — huge credit & thanks to Iceman1991!*

> **Note:** Looking for modern jet ATC or Iceman1991's official built-in Warbirds mode? Check out [**DCS Theatre Control**](https://github.com/Iceman1991/DCS-ATC-Release).  
> **DCS-ATC Warbirds (1944 USAAF Edition)** is a dedicated, actively maintained **WWII-first standalone build** (Normandy 2.0, The Channel, Marianas WWII) with menu-free **Crew Chief**, **Request Vector Home**, **Target Smoke & Target/Arrival Homing Flares**, full **`Two / Three / Four / Flight`** wingman radio sync on Channel C, **Warclock 1944** dynamic campaign integration, and the **5-Page 1944 Illustrated Pilot's Handbook** ([Warbirds_Pilot_Manual_1944.html](Warbirds_Pilot_Manual_1944.html)).

<p align="center">
  <img src="manual-art/manual_cover_pilot.jpg" alt="1944 USAAF Pilot pressing SCR-522 radio buttons" width="460">
</p>

An authentic **1944 WWII USAAF radio & ATC suite** for **Normandy 2.0**, **The Channel**, and **Marianas WWII** — bringing 4-button SCR-522 Crystal-Sync, an ultra-lean 6-slice WWII radial wheel, authentic USAAF phraseology, 2-step/1-step Inbound & Landing with live local pattern traffic, ground-radar Fighter Control (GCI), runway caravan Very pistol flares (including automatic short-final confirming flares and on-demand homing/target flares), menu-free Crew Chief & Wingman orders, vacuum-tube radio audio, and vintage illustrated cockpit kneeboards.

- **All-in-One 1-Click Setup:** Never used DCS-ATC before? Just download the latest ZIP and double-click **`Install.bat`** — it installs everything automatically into its own folder (`%LOCALAPPDATA%\Programs\DCS-ATC-Warbirds`), disables upstream update nags, and creates Desktop shortcuts (**DCS-ATC Warbirds** & **DCS-ATC Warbirds Settings**).
- **100% Modern-Jet & Side-by-Side Safe:** Activates automatically only on WWII maps or in WWII warbirds, and installs cleanly alongside official *DCS Theatre Control*.
- **100% Multiplayer IC-Safe:** Never modifies core DCS World installation files.
- **Includes the 5-Page 1944 Illustrated Pilot's Handbook:** Open [Warbirds_Pilot_Manual_1944.html](Warbirds_Pilot_Manual_1944.html) in any browser (and click **Print / Save as PDF**).

---

## Cockpit Kneeboard Preview (`RShift + K`)

| Section 1 — SCR-522 & Wheel | Section 2 — Sequence of Flight | Section 3 — Voice & GCI Brevity |
| :---: | :---: | :---: |
| <img src="warbirds-kneeboard/ATC-1-Radio.png" width="240"> | <img src="warbirds-kneeboard/ATC-2-Flight.png" width="240"> | <img src="warbirds-kneeboard/ATC-3-Voice.png" width="240"> |

---

## Prerequisites

1. **DCS World** (with Normandy 2.0, The Channel, or Marianas WWII + any WWII warbird)
2. **DCS-SimpleRadio Standalone (SRS)** — [Download](https://github.com/ciribob/DCS-SimpleRadioStandalone/releases)

*That's it!* You do **not** need to install stock DCS-ATC beforehand — **`Install.bat`** automatically downloads and configures the verified **`DCS-ATC v0.23.6-alpha`** engine (by **Iceman1991**) into its own folder (`%LOCALAPPDATA%\Programs\DCS-ATC-Warbirds`), sets up your WWII audio, charts, kneeboards, and Desktop shortcuts, and keeps upstream updates disabled so nothing breaks. *(For offline installs, you can also drop a local `DCS-ATC*Setup*.exe` next to `Install.bat`.)*

---

## One-Click Install / Update / Uninstall

1. Download the latest **`DCS-ATC-Warbirds-vX.X.X.zip`** from **Releases** and unzip it anywhere.
2. Double-click **`Install.bat`** *(or right-click **`Install-WarbirdsMod.ps1`** → **Run with PowerShell**)*.
   - **First-time users:** Press Enter at the prompt to automatically install the verified `v0.23.6-alpha` engine into `%LOCALAPPDATA%\Programs\DCS-ATC-Warbirds`, then Warbirds configures automatically.
   - **Existing Warbirds users:** Updates your installation in place in 3 seconds.
3. Launch **`DCS-ATC Warbirds`** from your Desktop (or simply start DCS World — it auto-launches!), connect SRS, and climb into your warbird!

> **To uninstall:** Double-click **`Uninstall.bat`** *(or run `.\Install-WarbirdsMod.ps1 -Uninstall`)*.

---

## What It Adds

- **1944 SCR-522 Crystal-Sync (Zero Mission Editor Needed):** Automatically reads your warbird's cockpit **A / B / C / D** buttons on spawn and gives each crystal exclusive ownership (shifting conflicting stock map frequencies automatically) — no SRS frequency dialing and no Mission Editor spoilers.
- **Ultra-Lean 6-Slice Radial Wheel (Native DCS-ATC Renderer):** Uses stock DCS-ATC's crisp native VR & desktop radial wheel (zero flash, familiar for modern-jet pilots) reorganized into 6 clean WWII slices: all airfield ops live in one smart **`Tower`** slice (**4 Ground / 5 Airborne**, auto-filtered by phase), plus **`Crew Chief`** (6), **`Flight / Wingman`** (7), **`Fighter Control`** (6, including on-demand **Ground Target Reports**), **`Mayday / Emergency`** (3), and **`General`** (7, including a full-map A–Z Arrival Picker and spoken/banner **`Show Radio Crystals`**).
- **2-Step or 1-Step Inbound & Landing with Live Pattern Traffic & Confirming Flares:**
  - Call **`Inbound`** further out (> 4 NM) for heading, distance, active runway, pattern hand & altitude (`1,100 ft`), wind in MPH, inHg altimeter, and **live local airfield pattern traffic** within 6 NM (*"Pattern is clear"* or *"Caution, one aircraft in the pattern, 2 miles north of the field"*).
  - When close/in sight, call **`Request Permission to Land`** for a crisp clearance and **2 green Very flares** — or skip straight to **`Request Permission to Land`** for everything in one shot!
  - Flying the full **left-hand break**? The runway caravan automatically fires a **confirming pair of green Very flares on short final** (≤ 1.8 NM & ≤ 950 ft AGL) as you roll out onto final!
- **Authentic 1944 USAAF Comms:** **`Clear of Traffic`** on departure, **`Clear of Runway, Taxi to Parking`** after landing, altimeter in **inHg**, winds & speeds in **MPH**, zero modern ILS/transponder/squawk/radar-vector handoffs, and locked non-overlapping pilot & controller voices.
- **Synchronous Mayday Auto-Redirect:** Say **"Mayday"** on **any channel (A, B, C, or D)** to instantly lock **Channel B** onto the nearest friendly airfield, pop **3 Red Very flares + Orange Smoke** on the field, and hear heading & distance right away.
- **250 NM 1944 Coastal GCI Radar Chain, Ground Recon & Homing Flares:** Automatic ground-radar net on **Channel C** tracking airborne hostile aircraft above ~300 ft AGL (no AWACS or EWR units needed), plus on-demand **Ground Target Reports**, **Target Smoke / Target Flares**, **Arrival Homing Flares** (anytime, even when not inbound), **Request Vector Home** (navigation to your Arrival airfield), and **Clear Comms / Radio Silence**.
- **Shared 1944 Combat Channel (Ch C) & Full `Two / Three / Four / Flight` Wingman Sync:** Your AI wingmen automatically follow your radio onto **Channel C** (or **Channel D**) so you hear their real DCS responses (*"Two, roger"*, *"Three, unable"*) without flipping buttons mid-fight.
- **1944 SCR-522 Tube-Radio Audio:** Carbon-mic bandpass, gentle tube warmth, and carrier flutter (strictly single-threaded at `BelowNormal` priority so audio never spikes CPU).
- **3 Illustrated 1944 Kneeboard Cards:** Automatically synced to your DCS kneeboard while removing jumbled/modern stock `ATC-*` pages.

---

## The 4-Button Radio Split (SCR-522 Crystal-Sync)

Forgot what's on each channel mid-flight? Key SRS PTT and say **"Check crystals"** *(Wheel: `General → Show Radio Crystals`)*.

| Cockpit Button | What It Talks To | How It Works |
| :--- | :--- | :--- |
| **Channel A** | **Takeoff / Home Tower** | **Automatic** on spawn. Dedicated strictly to Takeoff Tower & departure calls. |
| **Channel B** | **Arrival / Landing Tower** | **Say:** *"Channel B Azeville"* *(Wheel: `General → Set Arrival (Ch B)` for all map airfields)*. **Auto-locks to nearest friendly field on Mayday!** |
| **Channel C** | **Fighter Control (GCI) + Wingmen** | **Automatic** 250 NM ground radar (tracks airborne hostile planes). Also accepts *"Two / Flight"* wingman voice calls mid-fight! |
| **Channel D** | **Dedicated Flight / Wingmen** | Quiet flight voice channel strictly for *"Two, ..."* and *"Flight, ..."* orders — zero Tower or GCI interruption. |

---

## Your First Flight — Voice-First (Alternates & Wheel Path Below)

1. **Ramp & Takeoff (Channel A):**
   - **Say:** *"Channel B Azeville"* → *"Cardonville Tower, [Callsign], request startup"* → *"Request taxi"* → *"Ready for takeoff."* *(Watch for 2 green Very flares!)*
   - `Wheel:` `General → Set Arrival (Ch B)` | `Tower → Request Engine Start / Request Taxi / Ready for Takeoff`
2. **Climb-Out & Departure (Channel A):**
   - **Say:** *"Tower, [Callsign], clear of traffic."* *(Alternates: "clear of the field", "airborne", "leaving frequency", "leaving the zone", "runway clear")* → Tower signs you off to Fighter Control on **Channel C** and wishes you a safe flight.
   - `Wheel:` `Tower → Clear of Traffic`
3. **Combat, Fighter Control & Ground Recon (Channel C / D):**
   - **Say (Ch C):** *"Fighter Control, [Callsign], checking in"* *(turns on automatic threat warnings!)*, *"Request picture"*, *"Bogey dope"*, *"Ground target report"*, *"Request target smoke / flare"*, *"Request vector home"*, *"Request arrival flare"*, *"Clear comms / Resume comms."*
   - **Say (Ch C or D):** *"Two, cover me"*, *"Three, engage bandits"*, *"Four, attack ground"*, *"Flight, rejoin / finger four / return to base"* *(AI wingmen auto-sync to your active Ch C/D so you hear their real DCS replies!)*.
   - `Wheel:` `Fighter Control → Check In / Picture / Bandit Dope / Vector Home / Ground Target Report / Target Smoke & Flares / Arrival Flare / Clear Comms` | `Flight / Wingman`
4. **Inbound Check-In & Landing Clearance (Channel B):**
   - **Step A — Further Out (> 4 NM):** Press **Channel B** and **Say:** *"Azeville Tower, [Callsign], inbound."* *(Alternates: "returning to base", "coming home")* → Tower gives heading, distance, active runway, pattern altitude (`1,100 ft`), wind in MPH, inHg altimeter, and **live local pattern traffic** — *"Call for landing when in sight."* *(If already inside 4 NM, Tower clears you straight to land + 2 green flares!)*
   - **Step B — In Sight / Final:** **Say:** *"Azeville Tower, [Callsign], request permission to land."* *(Alternates: "request landing", "request to land", "field in sight", "runway in sight", "coming in for final/landing", "straight in")* → Crisp clearance + **2 green Very flares** immediately, PLUS an **automatic confirming green flare pair on short final** if you fly the left-hand break! *(Skip Step A anytime for a full 1-call clearance.)*
   - `Wheel:` `Tower → Inbound` | `Tower → Request Permission to Land`
5. **Rollout & Parking (Channel B):**
   - Touch down, exit the active runway, and **Say:** *"Tower, [Callsign], clear of the runway."* *(Alternates: "clear of the active", "off the runway", "runway clear")*
   - `Wheel:` `Tower → Clear of Runway, Taxi to Parking`
6. **Emergency Mayday (ANY Channel A, B, C, or D):**
   - **Say:** *"Mayday, Mayday, Mayday, engine failure!"* → Instantly locks **Channel B** to the nearest friendly airfield, fires **3 Red Very flares + Orange Smoke**, and reads heading & distance in your headset!
   - `Wheel:` `Mayday / Emergency → MAYDAY`

---

## Quick Troubleshooting

- **Voice not going through?** Open **SRS Client → Audio**, select your microphone explicitly (instead of Windows Default), and test with **Preview Audio** to confirm green mic bars. *(Keep `DebugLog: true` enabled in DCS-ATC Settings — hands-free Warbirds voice commands read it.)*
- **Flying huge furballs in VR?** The mod automatically runs DCS-ATC, Piper TTS, and FFmpeg at `BelowNormal` CPU priority; if you want even less background radio chatter in dense AI battles, you can optionally toggle **AI Chatter** or **F10 Drawings** off in DCS-ATC Settings.
- **Bind a HOTAS / button-box button to open the Radial Wheel:** Set `WheelJoystick` and `WheelButton` (1-based) in `%LOCALAPPDATA%\Programs\DCS-ATC\config.jsonc` (`DcsAtc.exe --buttons` prints your button numbers), then restart `DcsAtc.exe`.

---

## Building From Source

Requires the **.NET 8 SDK** on Windows:

```powershell
# Run privacy scan, compile DcsAtcWarbirds.dll (Release), and package release/DCS-ATC-Warbirds-v1.0.zip
.\Build-Release.ps1
```

---

## Credits & License

Built as an unofficial WWII addon for [**DCS-ATC**](https://github.com/Iceman1991/DCS-ATC-Release) by **Iceman1991**.  
See [CREDITS.md](CREDITS.md) for full acknowledgments and [LICENSE](LICENSE) (GNU GPL v3.0).
