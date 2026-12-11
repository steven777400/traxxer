# Traxxer2 TODO

Outstanding work, grouped by area. Tick items off (`- [x]`) as they are completed.
Items are based on the current state of the code; adjust priorities as needed.

## Core features

- [x] Persist finished walks (one JSON file per walk, retry once then notify/alert on failure)
- [x] Add elevation data to the walk and display (from GPS): a smoothed elevation-vs-distance graph with min/max (and current, while tracking) in feet, between the map and the stats row for both the live walk and saved walks (`ElevationProfile`, `ElevationGraphView`). Altitude is shown as the device reports it; on Android that can be height above the WGS84 ellipsoid rather than sea level, so absolute values may be offset while the ups and downs are right.
- [x] Walk history list (past walks with date, duration, distance), shown directly in the hamburger drawer rather than on a separate page (`MenuViewModel.History`); tapping a walk closes the drawer and shows it on the map
- [x] Walk detail page showing the recorded route on the map
- [x] Display current speed during tracking (`SpeedEstimator`: GPS-reported speed, falling back to recent fixes; `--` when standing still or no recent fix)
- [x] When tracking finishes, switch to the walk detail page automatically, so the user can see the route and stats immediately (`MainViewModel` listens to `IWalkSavedSource.WalkSaved` and calls `ShowWalk`, so walks that are too short to save, or fail to save, are not shown; it does not navigate, so the walk is waiting on the main page if another page is on top)
- [x] Disable twist rotate map
- [x] Export a walk as GPX using Share API so it can be sent somewhere: the Share button beside the close X on a saved walk offers "Share GPX file" (GPX 1.1 with elevation and time per point, `GpxWriter`, `WalkExportService`)
- [x] Export walk as image with map and summary but no controls: drawn off screen from OpenStreetMap tiles plus title, date, elevation graph and stats (`WalkImageRenderer`); the Save image button stores it in Pictures/Traxxer2 (`AndroidPhotoLibrary`), and Share offers "Share image".
- [x] Rename saved walks inline by tapping the title while viewing a walk (renaming sets `NameIsAutomatic = false` and `NamePending = false`, so `WalkNamingService` never overwrites the user's name)
- [x] Delete a saved walk from its individual detail view with a confirmation and trash icon (`MainViewModel` deletes the walk and `JsonWalkRepository` removes the file and invalidates the index)
- [ ] Calorie burn estimation (see CalorieEstimation.md for details), including show on history list and calendar view, and export in GPX metadata
- [ ] Bike vs walk mode (different distance filters, different calorie burn formula)
- [x] Track-up compass mode while tracking: a button above the recenter button switches between north-up and track-up. Track-up rotates the map so the GPS direction of travel (`TrackBearingEstimator`, which keeps the last bearing when slow or barely moving) is up, follows the user, and shows the map only inside a circular compass ring with N/NE/E/... labels (`CompassRingView`). The location arrow still follows the device compass. Every walk starts north-up.
- [x] Speedometer in compass mode
- [x] display list of previous walks with date, duration, distance
- [x] merge similar previous walks - defined not strictly by route but by location area - into one record group
- [x] History list: group by Date (collapsible year/month/day; newest year and month start expanded) or by Location (walks sharing a name or overlapping areas, nearest the map center first) (`WalkDateGrouper`, `WalkLocationGrouper`, `WalkArea`, `HistoryViewModel.Items`). Each walk's start point and bounding box are cached in `index.json`, now version 3.
- [x] when standing still or loitering in a limited area, count no motion and mark a point on the map indicated a stop there, persist this with the walk: staying within 10 m of one place for 120 s (`TrackingOptions.StopRadiusMeters`, `StopMinDuration`) counts as a stop, including walking in tight circles or GPS drift (`StopDetector`). The distance and track points gathered since arriving are taken back, further fixes only move the position marker, and the speed shows `--` and the track-up bearing stays put until the user leaves. A stop (`WalkStop`: place, start time, duration) is kept on `TrackingSession.Stops` and `WalkSummary.Stops`, saved as an optional `stops` list in the walk file (older files load with none), drawn as a pause icon on the live map and on saved walks (`IMapService.SetStops`), in the exported image, and written as GPX waypoints. Elapsed time and average speed still include the stopped time. A stop that begins within 30 m of the one that just ended and at most 15 s after it (`TrackingOptions.StopMergeDistanceMeters`, `StopMergeMaxGap`) continues that stop instead of being another one, so someone shuffling about a spot out of its 10 m radius gets one long stop, not several neighbouring ones: it keeps the first stop's start, its duration runs on, its place is the average of the two weighted by duration, and the wandering in between is taken back from the track too (`StopDetector.ContinuesPreviousStop`).
- [x] Smooth out knots of GPS jitter left when the user dawdles for less than a stop (or a stray fix keeps a stop from being recognized): when the end of the track winds 60 m or more without leaving a 10 m radius (`TrackingOptions.KnotRadiusMeters`, `KnotMinPathMeters`; 0 turns it off), far more than any real path through such an area (an out-and-back turn is at most about 40 m), it is taken back to the point where the user arrived, and further fixes only move the position marker until two in a row lie outside the radius (`KnotDetector`). No stop is marked. A knot never reaches back past the start, the point a walk was resumed at, or the point a stop began at. The scribble still shows live until 60 m of it has built up.
- [x] Saved walks near me option, to show a list of walks that are near the current location
- [ ] When GPS signal is lost, such as going through a tunnel, when its reacquired, assume the entire distance traveled during that time was in a straight line between the last known location and the new location, and add that distance to the total distance traveled.
- [ ] Edit/trim mode to remove unwanted segments of a walk (e.g., if the user forgot to stop tracking when they got home)
- [x] Estimate distance back to start point and display on map, with a "return to start" button that will show the route back to the starting point, following the shortest path based on the path already taken. e.g. if the user walked in a loop several times, it should show the shortest way along the loop back, not just reverse the track: a toggle above the track-up button while tracking (`MainViewModel.ToggleReturnToStartCommand`). Turning it on switches a track-up map to north-up, stops the map following the user and zooms once to fit the way back and the user; it stays on until turned off or the walk ends. The way back is drawn as an amber line with a white outline over the track (`IMapService.SetReturnRoute`), and an extra stats row shows the distance and the estimated time back. `ReturnRouteFinder` treats the track as a network of paths joined where segments cross, touch or overlap, and also where two parts of the track pass within `TrackingOptions.ReturnRouteJoinMeters` (10 m) of each other without touching, since GPS jitter means two laps of the same path rarely meet exactly (such a join costs the gap between the two spots, and parts only a short walk apart along the track are not joined, so a walk that never revisits a place is followed exactly). It runs Dijkstra from the latest track point to the start, so a loop walked several times goes back the short way round and the route may turn onto a stretch in a direction the user never took. It always starts at the latest track point, not the user's exact position. The time (`ReturnTimeEstimator`) is the distance at the average moving speed of the walk (stops excluded) once there is a minute of moving time, otherwise at 3 mph (`TrackingOptions.ReturnFallbackSpeedMetersPerSecond`, `ReturnMinMovingTime`).
- [x] Calendar view that shows total miles and calories burned per day, week, month, and year, with the ability to drill down into each day to see the individual walks
- [x] History list: Calendar option beside Date and Location — a monthly calendar (weeks start per device culture) with each day's total distance, shaded relative to the month's busiest day; previous/next buttons and month/year pickers (years with walks plus the current year); tapping a day switches to Date with only that day's year/month/day expanded and scrolls to it (`WalkCalendarBuilder`, `CalendarViewModel`, `HistoryViewModel.OpenDayCommand`). Calories and week/month/year totals are still outstanding in the item above.
- [x] Name saved walks automatically from nearby map features (`Traxxer2.Core/Naming`): a walk is saved with a placeholder such as "Morning walk, Wed 15 Jan" (`FallbackWalkNamer`, marked `NamePending`), then `WalkNamingService` asks `CompositeWalkNamer` for a name built from the route shape (`RouteShapeClassifier`: loop / out & back / point to point), named parks, trails and water from OpenStreetMap Overpass (`PoiWalkNamer`) and otherwise streets and areas from the platform geocoder (`GeocodingWalkNamer`), e.g. "Lakeside Park Loop" or "Elm Street → Main Street". Walks named while offline are retried when the connection returns and at startup. Walks saved before this change keep showing their date.
- [x] When the walk ends, or a saved walk is selected, zoom the map to show the entire walk.
- [x] If the two flag icons would overlap at the current zoom, the checkered flag hangs upside down from the end point instead, so both stay on their exact points
- [x] Zoom to current walk button, for both history and current walk, that fits the entire route on the map with a margin. While tracking it also re-enables location lock.
- [x] In dark mode the X to exit historical walk is very hard to see.  Move it to the upper right, and make it high contrast round button like the recenter button, with a X on a circle background.
- [x] When tracking, the current location indicator should be in the shape of an arrow pointing in the direction the user is facing based on the device compass, rather than a simple blue dot.  If the device does not have a compass, then use the blue dot. (`ICompassService` / `MauiCompassService` read the compass only while tracking; `MainViewModel` calls `IMapService.ShowHeading` / `ClearHeading`, which switch Mapsui's `MyLocationLayer` between its direction arrow and the dot. The dot shows until the first heading arrives, and always without a compass.)
- [x] When not tracking, don't show the bottom bar with the speed distance etc
- [x] In the history list, show a small route thumbnail (64x64, route line only) on each row, and re-lay out the row so the walk name and date get the full width: the name and date sit on their own lines, with the distance and duration stacked on the left of a bottom row and the thumbnail on the right (`RoutePreview`, `RoutePreviewView`, `WalkHistoryRow`). The simplified route (at most 40 points) is cached in `index.json`, whose version is now 2, so older indexes are rebuilt from the walk files, which backfills existing walks. Walks without a usable route (fewer than two points, or under 10 m) show no thumbnail.
- [x] When tapped on a stop or U-turn map marker, show the elapsed time and cumulative distance to that point, plus an "Open in maps" action for the system map app. Stops also show their duration (`IMapService.MarkerTapped`, `MapsuiMapService`, `MapPointDetail`, and the marker card on `MainPage`).
- [ ] Heat map of how many walks in each area
- [x] When walk completed, after the history page is closed, the walk still shows on the map.  Clear it automatically so it doesn't show at all after the history closed.
- [x] Distance legend.  A small scale in the bottom left of the map that shows a line with a distance label, e.g. "100 m" or "0.1 mi", that updates as the map zooms in and out.  Put it on while tracking, on history, and on the exported image.  The scale should be based on the current map projection and zoom level, not just a fixed pixel length. (`MapScaleBar` computes the bar length and round distance label from Web Mercator ground meters per pixel using `cos(latitude)`; `MapsuiMapService` reports scale changes to `MainViewModel`, `ScaleBarView`/`ScaleBarDrawable` draw it in the bottom-left above the attribution while tracking or viewing a saved walk, and `WalkImageRenderer` draws it in the bottom-left of exported map images using `ExportMapView.MetersPerPixel`.)
- [x] Auto stop track when return to start. Include a small toggle on the tracking screen to turn this off for the current walk.  If the track is stopped automatically, buzz the phone vibration and show a notification that the walk has been stopped and the user can resume it if they want to continue. (`ReturnToStartDetector` arms after two consecutive fixes at least `TrackingOptions.AutoStopDepartureMeters` (50 m) from the start and triggers after two consecutive fixes within `TrackingOptions.AutoStopArrivalRadiusMeters` (20 m); `TrackingService.AutoStopOnReturn` resets to on for each walk/resume and is bound to a compact "Auto-stop at start" switch on `MainPage` while tracking; `ITrackingService.AutoStopped` triggers a 500 ms buzz via `IVibrationService`/`AndroidVibrationService` using `VibrationAttributes.UsageAlarm` and posts `WalkMessages.AutoStopped` via `IUserNotificationService` with an in-app alert fallback.)
- [x] When using return path, add the actual time of estimated arrival,  in addition to the elapsed time estimated (`MainViewModel.ReturnArrivalText` adds the estimated return duration to the current time from `TimeProvider`, converts to the local time zone, and formats it to the nearest minute via `DurationFormatter.FormatArrivalTime`; shown beside "To start" and "Est. time" in the return stats row on `MainPage`.)
- [x] When using return path, put the estimated time on the notification (`TrackingSession.GetReturnRoute`/`EstimateReturn` cache the return route by version and compute the `ReturnEstimate` using the session clock; `ITrackingService.IsReturnToStartActive` tracks when return-to-start is active and triggers `IBackgroundTrackingService.Refresh()` immediately on toggle; `TrackingForegroundService` formats the ongoing notification via `TrackingStatusFormatter.FormatCompact` (single line when collapsed) and `TrackingStatusFormatter.Format` in `BigTextStyle` (second line `Return 17 min (9:42 AM)` when expanded).)
- [ ] Add a star at current location.  Include the ability to "return" to that star from an option in its popup.

## Settings
- [ ] Settings page with groups (e.g., Tracking, Display, Export) and options and a reset-to-defaults button
- [ ] Setting for auto stop track when return to start. If on, include a small toggle on the tracking screen to turn this off for the current walk.
- [ ] Setting for auto stop walk if speed exceeds a certain threshold (e.g., 15 mph) for a certain duration (e.g., 30 seconds), to prevent accidental tracking of car rides. Include a small toggle on the tracking screen to turn this on and off.
- [ ] Configurable goal for total calories per day, and color the calendar days based on this goal (e.g., red if below, green if above)
- [ ] Let the user choose the distance unit (`TrackingStatusFormatter.DisplayUnit` is a compile-time constant)
- [ ] Elevation follow-ups: show elevation in meters when the distance unit is kilometers (it is always feet today, see `ElevationFormatter`), 
- [ ] Expose `TrackingOptions` (accuracy / minimum movement) in a settings page

## Platform support

### Android

- [ ] Test the foreground service and notification on Android 13+ with notification permission denied
- [ ] Test behavior with the screen off / app backgrounded for a long walk (battery optimization, OEM task killers)
- [x] Is it possible for the Android manifest version number and name to autoincrement with each build?  If so, implement that.
- [x] While tracking, show the notification tile (time and distance) on the lock screen, not just in the notification shade (`TrackingForegroundService`: the `walk_tracking_v2` channel uses default importance, public lock-screen visibility and no sound/vibration; Android hides low-importance "silent" notifications on the lock screen)
- [ ] Elevation: consider correcting Android's ellipsoid height to mean sea level

## UI / UX

- [x] Hamburger menu (upper-left overlay drawer): icon-only Settings and About buttons beside the app title, with the saved-walk history list directly below (no separate History entry or page; the list loads the first time the drawer opens). To add a header action, append it to `AppMenuCatalog` and register its route (placeholder entries open the "Coming soon" page)
- [ ] Make the recenter button background and entire app theme-aware (colors/contrast/dark mode)
- [x] Dark map in dark mode: when the app theme is dark, `MapsuiMapService` swaps the OpenStreetMap base layer for `DarkTileSource`, which inverts each tile's brightness and keeps its hues (SkiaSharp color matrix, same as CSS `invert(100%) hue-rotate(180deg)`), and swaps back when the theme changes. The exported walk image stays light.
- [x] Resume walk: opening a saved walk shows a "Resume" button (`MainViewModel.ResumeWalkCommand`, enabled only while idle with a walk open) that continues it from the current location via `ITrackingService.ResumeAsync` / `TrackingSession.Resume`. The walk keeps its `Id`, start time, name, stops, distance and duration, and the new track is appended, so stopping saves it over the old entry. The gap between the old last point and the resume fix counts for no distance or time and is drawn as a thinner dashed gray line (on the map and in the exported image, once per stop-and-resume; the gaps are kept as `WalkSummary.ResumeIndexes` / `WalkRecord.ResumeIndexes`, and `GpxWriter` starts a new `<trkseg>` after each), and the earlier points are never taken back by stop or spike detection. The distance and elapsed time shown when a map marker is tapped and the elevation chart's distance axis skip the gaps too (`ElevationProfile.From` takes the resume indexes and smooths each walked stretch on its own, so the elevation steps at a gap). An automatic name is queued to be chosen again when the resumed walk is stopped (`WalkNamingService` re-runs it); a name the user typed is kept. If starting fails, the saved walk is shown again.
- [ ] Calendar view truncate to one decimal place?
- [x] Remove the debug text from the map
- [ ] Review accessibility (semantic descriptions, font scaling, contrast)
- [ ] Replace template app icon, splash screen and brand color (`#512BD4`)
- [ ] Can we build a "changes" popup that shows commit messages between the last run version and the current version?  If there's no commit messages, don't show.
- [x] About page that includes link to privacy policy, version number, and contact email address (`AboutPage` / `AboutPageViewModel`, opened from the menu via `AppRoutes.About`: brief app description, AI-generated notice, version and build timestamp, and links to GitHub, privacy policy, and contact email via `ILauncher`)
- [x] When first start, start button is grayed out.  Should say initializing then show button
- [x] On history (and exported image), show below the elevation graph: vertical difference (max minus min), total up, and total down (`↕`, `↑`, `↓`, skipping resume gaps for up/down)
- [x] While tracking, when in compass mode, over the elevation graph in bigger font, show the current elevation and an icon for the recent trend, e.g. up or down or steady (`ElevationProfile.RecentTrend` compares the latest smoothed elevation against 50 m earlier in the current walked stretch with a ±2 m steady band; `CompassElevationView`/`CompassElevationDrawable` overlay the current elevation in feet and a drawn `↗`/`↘`/`→` arrow in translucent outlined text matching `CompassSpeedView` over `ElevationGraphView`, hiding its small "Now" pill while in compass mode)
- [x] On image export, map font is very small compared to the equivalent on screen even through the extent is the same.
- [x] Long track names wrap on the history page (good), but truncate on the export image (bad).  Should wrap on the image too.
- [x] The resume button should be a small icon button next to the trash can delete icon button
- [ ] The walk complete notification should include total time and distance.

## Testing and quality

- [ ] Create tests based on sample GPX tracks
- [ ] Initial elevation reading sometimes significantly off, next and future readings correct.
- [ ] If data/cellular signal is lost, ensure the app still works even though map tiles may not load, and the app should still be able to record the walk and save it for later viewing when the data signal is restored.
- [ ] Review if the spike detection is ok.  If not, consider an alternative approach which looks at the percent by which AB and BC exceed AC , and if that percent exceeds a threshold, then consider it a spike.  This would be more robust to GPS noise and would not require a fixed distance threshold.
- [ ] A crash handler to report bugs automatically.  This might be handled by Google Analytics and Firebase Crashlytics.
- [ ] There are a few issues noted at the bottom of architecture.md, clean them up
- [ ] Using Github releases, since not play store, need our own update detector to prompt the user (once) when a new version is available.

## Release preparation

- [ ] Set the final `ApplicationTitle`, `ApplicationDisplayVersion` and `ApplicationVersion`
- [ ] Remove unused template assets (`dotnet_bot.png`, `Resources\Raw\AboutAssets.txt`, unused fonts)
- [x] Add a privacy policy (the app collects location data)
- [ ] Consent page for privacy on first load, with a link to the privacy policy and a checkbox to accept it before using the app
- [ ] Configure Android signing (keystore) and Release build settings
- [ ] Prepare store listings (screenshots, description)
- [ ] Configure Android icon and splash screen for release (currently using template assets)
- [x] Tile Usage Policy: tile requests use HTTPS, a versioned Traxxer2 User-Agent with `traxxer@kolls.net` as contact, and a shared disk cache that retains original tile PNGs for at least 7 days across the live map, dark mode and image exports. Native-app Referer is not applicable. The compass overlay redraws visible OpenStreetMap attribution outside the map circle.

## Housekeeping

- [ ] Add a `README.md` (what the app does, how to build and run, architecture overview)
- [ ] Add a `LICENSE`
- [ ] Add a solution-level `.editorconfig` to lock in code style

