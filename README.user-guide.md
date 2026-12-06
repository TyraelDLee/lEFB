# lEFB - Remote EFB for PMDG 737, 777 and iniBuilds A380

Control the captain's or first officer's EFB from an iPad, Android tablet or second computer in **Microsoft Flight Simulator 2024**. Open it in your browser or use the optional Android app.

lEFB uses data-driven synchronization to keep latency and overhead low. Your device renders the interface locally without streaming video. The interface is fully optimized for touchscreens and supports a wide range of gestures, including swiping, dragging and pinching to zoom.

## Five Extra Apps for Your EFB

All five apps also work directly in the cockpit without a second device.

- **Dispatch** - Plan flights with your saved SimBrief airframes, compare routes and generate a briefing. An optional AirLabs key lets you pick real flights and favour installed airports.
- **GSX Remote** - Request ground services and manage pushback from the tablet.
- **BeyondATC** - Follow radio conversations, select actions and change frequencies.
- **IniJetway** - Assign individual jetways to aircraft doors at compatible iniBuilds airports.
- **Landing Analysis** - Review touchdown G, landing rate, pitch, speed and wind across your last 100 landings.

## Compatibility and Requirements

**MSFS 2024 only.** Install at least one supported aircraft before running Setup.

- PMDG 737-600, -700, -800, -900 or -900ER
- PMDG 777-200ER, -200LR, -300ER or 777F
- iniBuilds A380 **(experimental)**

**Dispatch** requires the official **SimBrief EFB App** for MSFS 2024. Install it separately, then open it on the built-in MSFS EFB and sign in with your Navigraph account.

GSX Remote and BeyondATC require their respective software. Navigraph features require a suitable subscription.

## Installation and Connection

1. Close MSFS 2024, extract the complete Windows ZIP and run **lEFBSetup.exe**.
2. Check the detected folders and select **Install / Update**.
3. Start MSFS, load your aircraft and power on the EFB. The bridge starts automatically.
4. On the same local network, open the address from Setup's **Log** tab in your browser. In the Android app (Android 10+), enter the PC's IP address and port separately. The default port is **8385**.

Find the apps in the **PMDG home screen dock** or scroll below **Settings** on the right of the **A380 dashboard**. On your remote device, tap the floating button for shortcuts or hold it to return Home.

## Known Limitations

- Remote control requires a running cockpit EFB. Use a trusted network as there is no pairing code.
- **PMDG** - Turn on the cockpit EFB screen before connecting from your device. To have the screen turn on automatically, open **General Preferences** on the PMDG EFB and set **Start with Screen On** to **YES**.
- A380 support depends on the aircraft version. Its remote enroute map may show MSFS imagery or an airport diagram.
- For the remote PMDG Navigraph map, sign in under **lEFB Setup → Navigraph**. Charts use the cockpit EFB's sign-in.
