# Traxxer

Traxxer is an Android walk (and future, ride) tracker. 
It records your route while you walk (including with
the screen off, via a foreground service), and shows time, distance, speed, elevation and the way back to the start on
a map. Finished walks are saved, named automatically from nearby places, and can be browsed, renamed, resumed, deleted
or exported.

<img src="Github/aislop.png" alt="Vibe-coded 100% AI Slop" width="100">

## Install APK on Device

# [Latest release APK](https://github.com/steven777400/traxxer/releases/latest/download/net.kolls.traxxer.apk)

- **Why side loading?**  The App Store requires fitness tracking apps to register as organizations, which in turn requires an actual business registration. This is just a fun, free app that I made primarily for myself.  I'm not going to register an LLC to distribute it. The APK is signed with a key on file with Google, so Google can verify its integrity, in compliance with the new app side-loading requirements for certified devices.  You will still need to enable sideloading apps in Chrome settings.
- **Privacy** [PlayStore/privacy.md](PlayStore/privacy.md): Review the privacy policy.  No personal information collected.  Location data is sent to OpenStreetMap in the form of local tile requests.  Tracks do not leave your device unless you share them.

## Features

- **Tracking:** waits for an accurate fix before starting, keeps recording in the background, and filters out GPS
  spikes, jitter and inaccurate fixes.
- **Live stats:** elapsed time, distance, current and average speed, elevation (with a min/max graph), and distance and
  estimated time back to the start.
- **Stops and U-turns:** detects places where you stayed still and marks them on the map, along with U-turns.
- **Return to start:** shows the shortest way back along the paths you have already walked, with an estimated arrival
  time. Tracking can also stop automatically when you return to the start, with a vibration and notification.
  <br>
  <img src="Github/scr_return.png" alt="Screenshot of a return time and distance estimation" width="200">  
- **Map modes:** north-up or track-up (with a compass ring), a location arrow that follows the device compass, and a
  distance scale bar. The map switches to a dark style in dark mode.
- **Saved walks:** history list grouped by date or location, a calendar view, and route thumbnails. Saved walks can be
  renamed, resumed, deleted, or exported.
  <br>
  <img src="Github/scr_history.png" alt="Screenshot of history" width="200">  
- **Automatic names:** walks are named from their route shape and nearby parks, trails, water and streets, for example
  "Lakeside Park Loop" or "Elm Street → Main Street". Offline walks get a date-based name and are renamed when
  you're back online.
- **Export:** share a walk as a GPX 1.1 file (with time and elevation per point), or as an image with the map, elevation
  graph and stats.
- **Calendar:** show a monthly summary of activity, including total and average per day.
  <br>
  <img src="Github/scr_calendar.png" alt="Screenshot of calendar" width="200">  

## Platform

Traxxer is built for Android only (`net11.0-android`, minimum Android API level 33 (suggested by AI as the minimum practical level), as set in
`Traxxer2/Traxxer2.csproj`). 

Map tiles come from OpenStreetMap. Automatic naming also uses the OpenStreetMap Overpass API and the device's geocoder,
so those features need a connection.

## Projects

| Project | Contains |
|---|---|
| `Traxxer2.Core` | All platform-free logic: tracking, filters, persistence, naming, history, export geometry, formatting and view models. |
| `Traxxer2` | The .NET MAUI Android app: platform services, the Mapsui map, the image renderer, pages, controls and the foreground service. |
| `Traxxer2.Core.Tests` | MSTest and NSubstitute unit tests for `Traxxer2.Core`. |

## Building and testing

Open `Traxxer2.slnx` in Visual Studio 2026 with the .NET MAUI and Android workloads installed, then build and deploy the
`Traxxer2` project to an Android device or emulator.

To run the unit tests:

```
dotnet test Traxxer2.Core.Tests
```

## Documentation

- [ARCHITECTURE.md](ARCHITECTURE.md): project layout, how a walk flows through the code, and how to extend the app.
- [TODO.md](TODO.md): outstanding work and completed features.

