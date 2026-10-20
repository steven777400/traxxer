# Traxxer2 architecture

Traxxer2 is a walk tracker: it confirms an accurate GPS fix, records the route while you walk, and shows elapsed
time and distance on a map. The code is split into layers so the logic can be unit tested without a device and so
new features have an obvious place to go.

## Projects

| Project | Target | Contains | References |
|---|---|---|---|
| `Traxxer2.Core` | `net10.0` | Tracking logic, filters, formatting, messages, `MainViewModel`, abstractions | MAUI Essentials (types only), CommunityToolkit.Mvvm |
| `Traxxer2` | MAUI (Android, iOS, Mac Catalyst, Windows) | Platform adapters, Mapsui map service, pages, composition root | `Traxxer2.Core`, Mapsui.Maui |
| `Traxxer2.Core.Tests` | `net10.0` | MSTest + NSubstitute unit tests, fakes, test data | `Traxxer2.Core` only |

The dependency rule: **Core never references the MAUI app, Mapsui or any UI control.** It uses MAUI Essentials only
for plain value types (`Location`, `GeolocationError`) and exception types. The app depends on Core, never the
reverse.

```
Traxxer2 (MAUI)                         Traxxer2.Core
  MainPage  ---- binds to ------------>   MainViewModel
  Services/                                  |  uses
	MauiLocationService  implements ->    ILocationService   <-- TrackingService
	MauiPermissionService implements ->   IPermissionService
	MauiDialogService     implements ->   IDialogService
	MauiScreenWakeService implements ->   IScreenWakeService
	DispatcherUiTicker    implements ->   IUiTicker
	MapsuiMapService      implements ->   IMapService
```

## Core layout

| Folder | Responsibility |
|---|---|
| `Abstractions/` | Interfaces for everything platform-specific (location, permissions, dialogs, map, screen wake, UI timer). |
| `Tracking/` | `TrackingService` (start/stop orchestration), `TrackingSession` (state of one walk), `TrackingOptions`, `WalkSummary`. |
| `Tracking/Filters/` | `ILocationFilter` implementations and `LocationFilterPipeline`. |
| `Formatting/` | `DistanceFormatter`, `DurationFormatter`. |
| `Messaging/` | `LocationErrorMessages`: the single source of user-facing alert text. |
| `ViewModels/` | `MainViewModel`. |
| `DependencyInjection/` | `AddTraxxerCore()` registration extension. |

### How a walk flows

1. `MainPage` appears and calls `MainViewModel.InitializeAsync()`: request permission, get a location, show and zoom the map.
2. The user taps Start. `TrackingService.StartAsync()` moves to `Locating`, retries until a fix is accurate enough
   (or times out), raises `StartLocationConfirmed`, starts listening, then moves to `Tracking`.
3. Each `ILocationService.LocationChanged` goes through `TrackingSession.Process`, which runs the filter pipeline and
   returns a `LocationDecision`: `Reject`, `UpdatePositionOnly` or `AddToTrack`. The service raises `PositionUpdated`
   and/or `TrackUpdated` accordingly.
4. `MainViewModel` reacts to those events by driving `IMapService` and refreshing the elapsed/distance text; a 1-second
   `IUiTicker` keeps the clock moving between fixes.
5. Stop (or a listening failure, or the page unloading) ends the session and raises `WalkFinished` with a `WalkSummary`.

### Time

Anything time-dependent (elapsed time, confirmation deadline, retry delay) uses an injected `TimeProvider`. Tests
substitute `FakeTimeProvider`, so timing behavior is deterministic and instant.

## The MAUI app

`MauiProgram.RegisterServices` is the composition root. It calls `AddTraxxerCore()` and registers one adapter per
Core abstraction. Adapters are thin and contain no decisions; they translate to and from MAUI/Mapsui APIs.

- `MauiLocationService` marshals platform location callbacks to the UI thread, so Core never needs to.
- `MapsuiMapService` is a no-op until `Attach(map)` is called; `MainPage` does that with its `MapControl`.
- `MainPage.xaml.cs` is intentionally tiny: set the binding context, attach the map, forward `OnAppearing` and `Unloaded`.

## Testing

```
dotnet test Traxxer2.Core.Tests
```

Tests are organised to mirror Core: `Tracking/`, `Tracking/Filters/`, `Formatting/`, `Messaging/`, `ViewModels/`,
`DependencyInjection/`.

Shared test support:

- `Fakes/FakeLocationService`: scriptable location source (queued fixes, exceptions, manual event raising).
- `Fakes/FakeTrackingService`: scriptable `ITrackingService` for view-model tests.
- `Fakes/FakeUiTicker`: manual timer; call `RaiseTick()`.
- `TestData/LocationBuilder`: builds `Location` values, e.g. `origin.MetersNorthOf(20)`.
- `TestData/FakeTimeProviderExtensions`: advances the fake clock until an async operation completes.

Interfaces without bespoke fakes (`IDialogService`, `IMapService`, `IPermissionService`, `IScreenWakeService`) are
substituted with NSubstitute.

The MAUI project is not unit tested: it is deliberately kept to adapters and wiring.

## Extending the app

| To add... | Do this |
|---|---|
| A location filter (e.g. speed or jitter filter) | Implement `ILocationFilter`, register it with `services.AddSingleton<ILocationFilter, MyFilter>()`. Filters run in registration order and the most restrictive decision wins. Add tests next to `Tracking/Filters`. |
| Tunable thresholds / settings | Pass a configured `TrackingOptions` to `AddTraxxerCore(options)`. Later, load it from a settings store. |
| Walk history or persistence | Subscribe to `ITrackingService.WalkFinished` and save the `WalkSummary` behind a new `IWalkRepository` abstraction. |
| GPX export or import | Build it from `WalkSummary.Points` behind its own abstraction in Core; only file picking/saving goes in the app. |
| Distance units (km/mi) | `DistanceFormatter` already supports both; make `MainViewModel`'s unit come from a settings abstraction. |
| Another page | Add a view model in `Core/ViewModels`, a page in the app, register both, and add a navigation abstraction in Core. |
| Background tracking | Implement another `ILocationService` (platform foreground service) and swap the registration. |
| A new platform capability | Define an interface in `Core/Abstractions`, implement it in `Traxxer2/Services`, register it in `MauiProgram`, and use a fake or NSubstitute in tests. |

### Conventions

- New logic goes in Core with tests; the app only gets adapters, XAML and wiring.
- Do not reference MAUI controls, `Application`, `MainThread` or Mapsui from Core.
- Show user-facing messages via `LocationErrorMessages` (or an equivalent central class) rather than inline strings.
- Use `TimeProvider`, not `DateTime.UtcNow`, `Stopwatch` or `Task.Delay` without a provider.
