# Traxxer2 architecture

Traxxer2 is an Android walk tracker. It confirms an accurate GPS fix, records the route while you walk (with the screen
off too, through a foreground service), and shows time, distance, speed, elevation and the way back to the start on a
map. Finished walks are saved, named automatically from nearby places, browsed in a history drawer or a calendar, and
can be renamed, resumed, deleted or exported as GPX or an image. The code is split into layers so the logic can be unit
tested without a device and so new features have an obvious place to go.

## Projects

| Project | Target | Contains | References |
|---|---|---|---|
| `Traxxer2.Core` | `net11.0` | All logic: tracking, filters and track clean-up, persistence, naming, history grouping, export geometry, formatting, messages, view models, abstractions | MAUI Essentials (types and injected interfaces only), CommunityToolkit.Mvvm |
| `Traxxer2` | MAUI, `net11.0-android` only | Platform adapters, Mapsui map service, off-screen image renderer, pages and drawn controls, Android foreground service, composition root | `Traxxer2.Core`, Mapsui.Maui (brings SkiaSharp and BruTile) |
| `Traxxer2.Core.Tests` | `net11.0` | MSTest + NSubstitute unit tests, fakes, test data | `Traxxer2.Core` only |

The app builds for Android only. The `Platforms/iOS`, `Platforms/MacCatalyst` and `Platforms/Windows` folders are
template leftovers that are not compiled, and some app code (e.g. `MainPage`) uses Android APIs directly. The
`Microsoft.Maui.Essentials` version in `Traxxer2.Core.csproj` must match the MAUI version the app resolves.

The dependency rule: **Core never references the MAUI app, MAUI Controls, Mapsui or any UI control.** From MAUI
Essentials it uses plain value types (`Location`, `GeolocationError`, `Placemark`, `NetworkAccess`), exception types,
and the `IGeocoding`, `IConnectivity`, `IAppInfo`, `ILauncher` and `IPreferences` interfaces, which are injected (never
their static `Default`/`Current`). The app depends on Core, never the reverse. See [Known deviations](#known-deviations)
for the one place Core breaks this rule.

```
Traxxer2 (MAUI, Android)                           Traxxer2.Core

MainPage  --------------- binds to ---------->     MainViewModel (also IWalkDetailPresenter)
  MenuOverlay ----------- binds to ---------->     MenuViewModel --> HistoryViewModel --> CalendarViewModel
CalendarPage ------------ binds to ---------->     CalendarPageViewModel
AboutPage --------------- binds to ---------->     AboutPageViewModel
ComingSoonPage (placeholder for menu entries that are not built yet)

Services/                                          Abstractions/
  MauiLocationService              implements ->   ILocationService   <-- TrackingService
  MauiPermissionService            implements ->   IPermissionService
  MauiDialogService                implements ->   IDialogService
  MauiScreenWakeService            implements ->   IScreenWakeService
  MauiCompassService               implements ->   ICompassService
  DispatcherUiTicker               implements ->   IUiTicker
  MapsuiMapService                 implements ->   IMapService
  ShellNavigationService           implements ->   INavigationService
  WalkExportService                implements ->   IWalkExportService
  WalkImageRenderer                implements ->   IWalkImageRenderer
Platforms/Android/
  AndroidBackgroundTrackingService implements ->   IBackgroundTrackingService (runs TrackingForegroundService)
  AndroidUserNotificationService   implements ->   IUserNotificationService
  AndroidVibrationService          implements ->   IVibrationService
  AndroidPhotoLibrary              implements ->   IPhotoLibrary

MauiProgram also registers Core's JsonWalkRepository as IWalkRepository.
```

## Core layout

| Folder | Responsibility |
|---|---|
| `Abstractions/` | Interfaces for everything platform-specific: location, permissions, dialogs, map, compass, screen wake, UI timer, navigation, background tracking, notifications, vibration, photo library, walk export and image rendering. Also `IWalkDetailPresenter`, which lets other view models open a saved walk on the main page. |
| `Tracking/` | `TrackingService` (start/resume/stop orchestration and auto-stop), `TrackingSession` (state of one walk), `TrackingOptions`, `WalkSummary`, `WalkStop`. Track clean-up and analysis, all platform-free: `SpikeDetector`, `StopDetector`, `KnotDetector`, `ReturnToStartDetector`, `UTurnDetector`, `ReturnRouteFinder` and `ReturnTimeEstimator`, `SpeedEstimator`, `TrackBearingEstimator`, `ElevationProfile`, `TrackSections` (splits a track at resume gaps), `WalkArea`, `RoutePreview`, `WalkListEntry`. `LocalPlane` (internal) does flat-meters geometry for a walk. |
| `Tracking/Filters/` | `ILocationFilter` implementations (`TimestampOrderFilter`, `AccuracyFilter`, `MinMovementFilter`) and `LocationFilterPipeline`. |
| `Persistence/` | `IWalkRepository` and `JsonWalkRepository` (one JSON file per walk plus a cached `index.json`), the on-disk records (`WalkRecord`, `WalkIndexRecord`, source-generated `WalkJsonContext`), and `WalkPersistenceService`, which saves every finished walk and announces it through `IWalkSavedSource`. |
| `Naming/` | Automatic walk names. `WalkNamingService` replaces pending placeholder names (reusing a user-chosen name when `RouteSimilarity` matches an earlier walk's distance and walked path), saves user renames and announces both through `IWalkNamedSource`. `RouteSimilarity` also groups saved walks by route/location for the history list. `CompositeWalkNamer` (the `IWalkNamer`) combines the route shape (`RouteShapeClassifier`: loop, out & back, point to point) with reverse-geocoded streets and areas (`GeocodingWalkNamer`, sampled by `RouteSampler`). `FallbackWalkNamer` makes the offline placeholder, e.g. "Morning walk, Wed 15 Jan". |
| `History/` | Grouping saved walks for the history list and the calendar: `WalkDateGrouper`, `WalkCalendarBuilder`, `WalkCalendarSummary`. |
| `Export/` | The platform-free parts of export: `GpxWriter` (GPX 1.1), `ExportMapView` (viewport and tile zoom for the exported image), `TextWrapper`. |
| `Mapping/` | Map geometry shared by the live map and the exported image: `MapScaleBar`, `FlagPlacement`, `MapMarker`. |
| `Formatting/` | `DistanceFormatter`, `DurationFormatter`, `SpeedFormatter`, `ElevationFormatter` (always feet), `WalkHistoryFormatter`, `TrackingStatusFormatter` (also defines the app-wide `DisplayUnit` constant). |
| `Messaging/` | Central user-facing text as `UserMessage` title/body pairs: `LocationErrorMessages`, `WalkMessages`, `HistoryMessages`, `NotificationMessages`, `AboutMessages`, `UpdateMessages`. |
| `Updates/` | GitHub Releases update detector: `GitHubLatestReleaseClient` (non-redirecting `HEAD` to `/releases/latest`), `ReleaseTagParser`, `AppUpdateOptions`, `LatestRelease`, and `AppUpdateService` (throttled via `IPreferences`, prompts once per immutable tag and opens the GitHub release page through `ILauncher`). |
| `Menu/` | `AppMenuCatalog` and `AppMenuItem`: the action buttons at the top of the hamburger drawer. |
| `Navigation/` | `AppRoutes`: the route names understood by `INavigationService`. |
| `ViewModels/` | `MainViewModel` (map page: live walk and saved-walk detail), `MenuViewModel` (drawer), `HistoryViewModel` (grouped saved-walk list; owns `CalendarViewModel`), `CalendarPageViewModel`, `AboutPageViewModel`, and display types (`WalkDetailSummary`, `WalkHistoryRow`, `HistoryListItem`, `MapPointDetail`). |
| `DependencyInjection/` | `AddTraxxerCore()` registration extension. |

### How a walk flows

1. `MainPage` appears (or the window resumes) and calls `MainViewModel.OnPageVisibleAsync()`, which runs
   `InitializeAsync()` (request location permission, get a location, show and zoom the map; the Start button reads
   "Initializing..." until this succeeds) and then starts idle GPS pre-warming (`ITrackingService.StartWarmupAsync`).
   Leaving the page or backgrounding the app calls `OnPageHidden()` (`StopWarmup`), which stops idle listening without
   affecting an active walk.
2. The user taps Start. `MainViewModel` asks for notification permission (a denial only warns once), then
   `TrackingService.StartAsync()` replaces the session, moves to `Locating`, accepts a fresh accurate pre-warmed or
   cached fix within `TrackingOptions.StartFixMaxAge` if one is already available, ensures continuous listening is
   running (reusing the warmup listener when active), and otherwise waits on the `LocationChanged` stream for the first
   accurate fix (up to `ConfirmedLocationTimeout`). Once confirmed, it raises `StartLocationConfirmed`, keeps the screen
   on, starts `IBackgroundTrackingService` (the Android foreground service with its ongoing notification) and moves to
   `Tracking`.
3. Each `ILocationService.LocationChanged` goes through `TrackingSession.Process`, which runs the filter pipeline and
   returns a `LocationDecision`: `Reject`, `UpdatePositionOnly` or `AddToTrack`. Accepted fixes then feed the session's
   detectors: the previous point is dropped if it was a GPS spike; staying in a small area long enough becomes a
   `WalkStop`; a knot of GPS jitter is taken back without a stop (both take back the track gathered meanwhile, and fixes
   only move the marker until the user leaves); and a return to the start is noticed. The service raises
   `PositionUpdated`, and `TrackUpdated` whenever a point was added or `Session.Version` changed.
4. `MainViewModel` reacts by driving `IMapService` (track, stops, U-turns, return route, heading, track-up rotation)
   and refreshing time, distance, speed, elevation and the distance and time back to the start; a 1-second `IUiTicker`
   keeps the clock moving between fixes. U-turns and the return route are only recomputed when `Session.Version` changes.
5. The walk ends on Stop, on a listening failure, or automatically on returning to the start (while
   `AutoStopOnReturn` is on, which each walk starts with). `WalkFinished` is raised with a `WalkSummary`; an automatic
   stop also raises `AutoStopped`, and the view model vibrates and posts a notification. Leaving the page does **not**
   end a walk: the foreground service keeps recording in the background.
6. `WalkPersistenceService` saves the walk (unless it is shorter than `WalkPersistenceOptions.MinDistanceMeters`),
   giving a new walk a placeholder name marked `NamePending`. A failed save is retried once and then reported through a
   notification, or an alert when no notification can be shown. A stored walk is announced through `WalkSaved`:
   `MainViewModel` shows it and `HistoryViewModel` adds or updates it in the list.
7. `WalkNamingService` hears `WalkSaved`, asks `IWalkNamer` for a place-based name, stores it and raises `WalkNamed`.
   Walks that could not be named (e.g. offline) are retried when connectivity returns and at every app start. A name the
   user typed (`NameIsAutomatic` false) is never replaced.

### Saved walks

Opening a walk from the history drawer goes through `IWalkDetailPresenter.ShowWalk` (implemented by `MainViewModel`),
which swaps the live panel for the walk's summary and draws it on the map. From there it can be renamed
(`IWalkNamedSource.RenameAsync`), deleted (`IWalkRepository.DeleteAsync`, which raises `WalkDeleted`), exported
(`IWalkExportService`) or resumed. `ITrackingService.ResumeAsync` continues the same walk under the same `Id`, so saving
it replaces the stored file. The gap between the old last point and the resume point is recorded in
`WalkSummary.ResumeIndexes`, counts for no time or distance, is drawn dashed, and starts a new GPX `<trkseg>`.

The calendar page shows the `CalendarViewModel` kept by `HistoryViewModel`; tapping a day goes back to the main page
and opens the drawer on that day's walks.

### Threading

- View models, `ITrackingService` and `TrackingSession` must be used from the UI thread. `MauiLocationService`
  marshals platform callbacks to the UI thread, so Core never needs to.
- `JsonWalkRepository` always does file I/O and JSON work on the thread pool, so it is safe to await from the UI thread.
- `WalkPersistenceService` continues on the thread that finished the walk, so `WalkSaved` arrives on the UI thread. Do
  not add `ConfigureAwait(false)` on that path.
- `WalkNamingService` raises `WalkNamed` on the `SynchronizationContext` it was created on. `MauiProgram` creates it on
  the UI thread and runs its startup pass (`RetryPendingAsync`) on the thread pool.

### Time

Anything time-dependent (elapsed time, confirmation deadline, retry delays, speed window, stop duration) uses an
injected `TimeProvider`. Tests substitute `FakeTimeProvider`, so timing behavior is deterministic and instant. Track
point timestamps are converted to `TimeProvider.LocalTimeZone`, so a saved walk keeps the wall-clock offset where it was
recorded, and history dates use that offset.

### Persistence format

- Each walk is `{id}.json` under `FileSystem.AppDataDirectory/walks`, written to a temporary file and then moved into
  place.
- `WalkRecord` is the on-disk contract (`CurrentVersion` 1), kept separate from `WalkSummary`. Fields added since then
  (stops, resume indexes, names) are optional so older files still load; an incompatible change needs a new version and
  a migration.
- `index.json` (`WalkIndexRecord`, `CurrentVersion` 4) caches what the history list needs (summary, `RoutePreview`,
  `WalkArea`) so listing never parses tracks. It is only a cache: it is rebuilt from the walk files when missing,
  unreadable, out of step with them, or of another version.

## The MAUI app

`MauiProgram.RegisterServices` is the composition root. It calls `AddTraxxerCore()`, then registers the MAUI Essentials
entry points the adapters and Core need (`IGeolocation`, `IDeviceDisplay`, `IGeocoding`, `IConnectivity`, `IAppInfo`,
`ILauncher`), one adapter per Core abstraction, `JsonWalkRepository`, the OpenStreetMap tile cache, a shared `HttpClient`
with the OSM User-Agent, and the pages (transient). After building, `CreateMauiApp` gives Mapsui the tile cache and
resolves `WalkPersistenceService` and `WalkNamingService` up front: singletons are lazy, and both must be listening
before any walk ends, even one that ends in the background before a page is shown.

Adapters are thin and contain no decisions; they translate to and from MAUI, Mapsui and Android APIs. Notification,
vibration and background-mode adapters must never throw (Core still guards calls to them).

- **Navigation**: `AppShell` hosts `MainPage` and registers a Shell route for every page in `AppRoutes` (`calendar`,
  `about`, `coming-soon`). `ShellNavigationService` calls `Shell.GoToAsync`.
- **`MainPage`** is intentionally thin: it binds to `MainViewModel`, gives `MenuOverlay` the `MenuViewModel`, attaches
  its `MapControl` to `MapsuiMapService`, and forwards page/window visibility (`OnAppearing`/`OnDisappearing` and
  `Window.Resumed`/`Stopped` for initialization and GPS pre-warming), walk-title editing focus and the back button
  (which closes the drawer, then the saved walk on show). It also holds an Android touch handler for the map-point card.
- **`MapsuiMapService`** is a no-op until `Attach(map)`. It owns the map layers, the flag and marker icons (`FlagIcons`,
  SVGs embedded from `Resources/Flags`), raises marker taps and scale changes, and switches the OSM layer to
  `DarkTileSource` while the app theme is dark.
- **Map tiles**: `OsmTilePolicy` (versioned User-Agent with a contact address) and `OsmTileDiskCache` (at least seven
  days, under `FileSystem.CacheDirectory/osm-tiles`) follow the OSM Tile Usage Policy. The same cache serves the live
  map and exported images.
- **Export**: `WalkImageRenderer` draws a PNG off screen with SkiaSharp (tiles, route, flags, markers and scale bar,
  then a band with the title, date, elevation graph and stats), reusing Core's `ExportMapView`, `FlagPlacement`,
  `MapScaleBar`, `TextWrapper`, `TrackSections` and `UTurnDetector`. `WalkExportService` writes the GPX or image to the
  cache directory and opens the share sheet, or saves the image through `IPhotoLibrary` (Pictures/Traxxer2).
- **`Controls/`**: drawn views (a `GraphicsView` plus an `IDrawable` each) for the track-up compass ring and speed, the
  elevation graph, route thumbnails and the scale bar, plus `MenuOverlay`, `CloseButton` and
  `HistoryItemTemplateSelector`.
- **`Platforms/Android/`**: `TrackingForegroundService` (a location-type foreground service that holds no walk state;
  it reads `ITrackingService` from the DI container to refresh its notification and stops itself once tracking has
  ended) and the Android adapters. They use the `Traxxer2.Services` namespace. `NoOpBackgroundTrackingService` and
  `NoOpUserNotificationService` in `Services/` are fallbacks for a future non-Android target and are not registered.
- **Build**: every build bumps `ApplicationVersion` (minutes since 2025-01-01) and `ApplicationDisplayVersion` (build
  date), and stamps the build time into the assembly for `BuildInfo`. Debug builds target `android-x64` (the
  emulator); switch the `RuntimeIdentifier` to `android-arm64` to debug on a phone.

## Testing

```
dotnet test Traxxer2.Core.Tests
```

Tests mirror Core: `Tracking/`, `Tracking/Filters/`, `Persistence/`, `Naming/`, `History/`, `Export/`, `Mapping/`,
`Formatting/`, `Messaging/`, `Menu/`, `Navigation/`, `ViewModels/`, `DependencyInjection/`. They run in parallel at
method level (`MSTestSettings.cs`), so tests must not share mutable state. `JsonWalkRepositoryTests` use a fresh
temporary directory per test.

Shared test support:

- `Fakes/FakeLocationService`: scriptable location source (queued fixes, exceptions, manual event raising).
- `Fakes/FakeTrackingService`: scriptable `ITrackingService` for view-model tests.
- `Fakes/FakeUiTicker`: manual timer; call `RaiseTick()`.
- `Fakes/FakeWalkSavedSource`: raise `WalkSaved` by hand.
- `TestData/LocationBuilder`: builds `Location` values, e.g. `origin.MetersNorthOf(20)`.
- `TestData/WalkBuilder`: builds a `WalkSummary` with sensible defaults.
- `TestData/FakeTimeProviderExtensions`: advances the fake clock until an async operation completes.
- `Naming/RouteBuilder`: straight, out-and-back and square routes for the naming tests.

Other interfaces (`IDialogService`, `IMapService`, `IPermissionService`, `IWalkRepository`, `IWalkNamer`,
`IGeocoding`, `IConnectivity`, the notification and vibration services, and so on) are substituted with NSubstitute.

`Traxxer2.Core.Tests/GPX/` is git-ignored and holds local sample tracks for investigation; no test reads it yet.

The MAUI project is not unit tested: it is deliberately kept to adapters, drawing and wiring, and anything worth
testing (such as export geometry) is pushed into Core.

## Extending the app

| To add... | Do this |
|---|---|
| A location filter (e.g. speed or jitter filter) | Implement `ILocationFilter`, register it with `services.AddSingleton<ILocationFilter, MyFilter>()`. Filters run in registration order and the most restrictive decision wins. Add tests next to `Tracking/Filters`. |
| Track clean-up or analysis (like stops, knots or U-turns) | Add a platform-free class in `Tracking/` with its thresholds in `TrackingOptions`. If it changes the live track, call it from `TrackingSession` and bump `Version` when the track changes; if it only derives information, call it from the view model or the export. |
| Tunable thresholds / settings | Pass a configured `TrackingOptions` to `AddTraxxerCore(options)`, or register `WalkPersistenceOptions` before calling it. There is no settings store yet (the menu's Settings entry is a placeholder); add a settings abstraction in Core when building it. The distance unit is the `TrackingStatusFormatter.DisplayUnit` constant. |
| More data on saved walks | Add an `init` property with a default to `WalkSummary` and an optional field to `WalkRecord`, so older files still load. If the history list needs it, also add it to `WalkListEntry` and `WalkIndexEntryRecord` and bump `WalkIndexRecord.CurrentVersion` so existing indexes are rebuilt. |
| Something that reacts to finished walks | Subscribe to `IWalkSavedSource.WalkSaved` (walks that were stored) rather than `ITrackingService.WalkFinished`, unless walks too short to save matter too. If it must never miss a walk, resolve it at startup in `MauiProgram` like `WalkNamingService`. |
| Another export format | Write it in `Core/Export` (like `GpxWriter`), add a method to `IWalkExportService`, and do the file and share handling in `WalkExportService`. |
| A menu action or another page | Add a constant to `AppRoutes` and an entry to `AppMenuCatalog` (or point a placeholder entry at the new route). Add a view model in `Core/ViewModels` and register it in `AddTraxxerCore`, add the page in the app, register it in `MauiProgram`, and register its route in `AppShell`. |
| Another platform (e.g. iOS) | Add its target framework to `Traxxer2.csproj`, guard Android-only code (`MainPage`, `Platforms/Android` adapters), and register that platform's adapters; the NoOp services cover background tracking and notifications to begin with. |
| A new platform capability | Define an interface in `Core/Abstractions`, implement it in `Traxxer2/Services` (or `Platforms/Android`), register it in `MauiProgram`, and use a fake or NSubstitute in tests. An optional capability can be an optional constructor parameter, as `MainViewModel` does for the compass, export and vibration. |

### Conventions

- New logic goes in Core with tests; the app only gets adapters, XAML, drawing and wiring.
- Do not reference MAUI controls, `Application`, `MainThread` or Mapsui from Core. Inject MAUI Essentials interfaces
  rather than using their static `Default`/`Current`.
- Show user-facing messages through the `Messaging/` classes rather than inline strings.
- Use `TimeProvider`, not `DateTime.UtcNow`, `Stopwatch` or `Task.Delay` without a provider.
- Long-lived singletons that subscribe to events unsubscribe in `Dispose`.

### Known deviations

- `MainViewModel.OpenMapPointAsync` calls MAUI Essentials' static `Map.TryOpenAsync` and shows inline alert text. When
  that code is next touched, move it behind an abstraction and move the text into `Messaging/`.
- `MainViewModel.OnUnloaded()` is no longer called by the page, because walks deliberately keep recording in the
  background.
- The CompositeWalkNamer comment refers to a PoiWalkNamer that no longer exists, and TODO.md still mentions Overpass/PoiWalkNamer.
- A comment on AddTraxxerCore mentions HttpClient for map lookups, but Core doesn't use it.
- CompositeWalkNamerTests still has an unused FakeHttpHandler parameter.
- A stray file is checked in: Traxxer2.Core/Mapping/FlagPlacement.cs.new.
