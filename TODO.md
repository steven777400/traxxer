# Traxxer2 TODO

Outstanding work, grouped by area. Tick items off (`- [x]`) as they are completed.
Items are based on the current state of the code; adjust priorities as needed.

## Core features

- [x] Persist finished walks (one JSON file per walk, retry once then notify/alert on failure)
- [ ] Walk history page (list past walks with date, duration, distance)
- [ ] Walk detail page showing the recorded route on the map
- [ ] Export a walk as GPX (`WalkSummary` is designed for this)
- [ ] Delete / rename saved walks
- [ ] Recover an in-progress walk if the app process is killed (currently `MainViewModel.OnUnloaded` just stops tracking)
- [ ] Let the user choose the distance unit (`TrackingStatusFormatter.DisplayUnit` is a compile-time constant)
- [ ] Expose `TrackingOptions` (accuracy / minimum movement) in a settings page
- [ ] Calorie burn estimation
- [ ] Bike vs walk mode (different distance filters, different calorie burn formula)
- [ ] Bike mode display with circle compass, map rotation, and speedometer (like Google Maps navigation)
- [ ] display list of previous walks with date, duration, distance, and calories burned
- [ ] merge similar previous walks into one record
- [ ] when standing still, mark a point on the map indicated a stop there, persist this with the walk
- [ ] Saved walks near me option, to show a list of walks that are near the current location

## Platform support

### Android
- [ ] Review `SupportedOSPlatformVersion` (currently `36.0`, which limits installs to the newest Android release only)
- [ ] Test the foreground service and notification on Android 13+ with notification permission denied
- [ ] Test behavior with the screen off / app backgrounded for a long walk (battery optimization, OEM task killers)

## UI / UX

- [ ] Make the recenter button background theme-aware (currently hard-coded `White`)
- [ ] Add a confirmation before stopping a walk, or an undo option
- [ ] Add a pause / resume option
- [ ] Review accessibility (semantic descriptions, font scaling, contrast)
- [ ] Replace template app icon, splash screen and brand color (`#512BD4`)

## Testing and quality

- [ ] Add tests for new features as they are built (history, export, settings)
- [ ] Add a CI workflow to build and run `Traxxer2.Core.Tests` on every push

## Release preparation

- [ ] Change `ApplicationId` from `com.companyname.traxxer2`
- [ ] Set the final `ApplicationTitle`, `ApplicationDisplayVersion` and `ApplicationVersion`
- [ ] Remove unused template assets (`dotnet_bot.png`, `Resources\Raw\AboutAssets.txt`, unused fonts)
- [ ] Add a privacy policy (the app collects location data)
- [ ] Configure Android signing (keystore) and Release build settings
- [ ] Prepare store listings (screenshots, description)

## Housekeeping

- [ ] Add a `README.md` (what the app does, how to build and run, architecture overview)
- [ ] Add a `LICENSE`
- [ ] Add a solution-level `.gitignore` (only `Traxxer2\.gitignore` exists)
- [ ] Add a solution-level `.editorconfig` to lock in code style

## Done

- [x] Core tracking service with state machine (`TrackingService`, `TrackingSession`)
- [x] Location filtering pipeline (accuracy and minimum-movement filters)
- [x] Time and distance formatting
- [x] Permission handling for location and notifications
- [x] Map display and follow-my-location mode (Mapsui)
- [x] Android foreground service for background tracking
- [x] Unit tests for Core (`Traxxer2.Core.Tests`)
