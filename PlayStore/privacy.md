
# Privacy Policy for Traxxer

**Effective Date:** December 11, 2026

This Privacy Policy describes how **Steven Kollmansberger** ("we," "our," or "us") collects, uses, and shares information when you use the **Traxxer** mobile application (the "App").

## 1. Information We Collect and How We Use It

Traxxer is designed with data minimization in mind. We do not require you to create an account, and we do not intentionally collect personally identifiable information such as your name, email address, or phone number. However, the App processes the following types of data to provide its core functionality:

* **Precise Location Data:** Traxxer accesses your device’s precise GPS location (foreground/background location, depending on your permissions) to display your position on a map, track your routes, and retrieve relevant map imagery.
* **Usage and Device Analytics:** We may use Google Analytics for Firebase to collect anonymized or pseudonymized diagnostic and usage data. This includes device type, operating system version, app crashes, session duration, and general interaction events (such as button clicks or screen views) to help us monitor stability and improve the App.
* Note: Not using Analytics yet, but might later, so I'm leaving those sections in!

## 2. Third-Party Services and Data Sharing

We do not sell your personal data. However, to operate the App, certain data is transmitted to the following third-party service providers:

* **OpenStreetMap (OSM):** To render map tiles for your current area, Traxxer sends requests containing your precise geographic coordinates and your device's IP address to OpenStreetMap tile servers. Your use of map data is subject to the [OpenStreetMap Privacy Policy](https://osmfoundation.org/wiki/Privacy_Policy).
* **Android Geocoding Service:** When you are online after saving a walk, Traxxer may send representative coordinates from that walk to Android's built-in reverse geocoding service (typically provided by Google Play Services) to suggest a nearby street or area name for the walk. If you are offline, no lookup is performed until internet access returns, and you can rename any walk manually.
* **Google Analytics (Firebase):** Usage metrics and device identifiers (such as the Android Advertising ID or Firebase Installation ID) are transmitted to and processed by Google to provide us with aggregated analytics. You can review how Google handles this data in the [Google Privacy Policy](https://policies.google.com/privacy).

## 3. Data Storage and Retention

* **Local Storage:** Any routes, tracks, or preferences you record in Traxxer are stored locally on your device. We do not maintain external servers to store your personal tracking history.
* **Third-Party Retention:** Data transmitted to OpenStreetMap (such as server access logs containing IP addresses and tile coordinates) and Google Analytics is retained according to their respective data retention policies.

## 4. Android Permissions

Traxxer requests only the Android permissions needed for its features. Runtime permissions prompt you for approval before use; install-time permissions are granted automatically by Android when the App is installed.

* **Precise Location (`android.permission.ACCESS_FINE_LOCATION`)** — *Runtime permission (required for tracking):* Used to display your current position on the map, record your walk route (path, distance, speed, and elevation), detect stops and automatic return-to-start, and look up nearby street or place names to automatically name saved walks. Traxxer requests only "While using the app" location access and only records your location while a walk is actively running.
* **Approximate Location (`android.permission.ACCESS_COARSE_LOCATION`)** — *Runtime permission (paired with Precise Location):* Required by Android whenever an app requests `ACCESS_FINE_LOCATION` so you can choose approximate location in Android's permission prompt. It can also center the map on your general area before a precise GPS fix is acquired, though precise location is needed for accurate route tracking.
* **Foreground Service (`android.permission.FOREGROUND_SERVICE`)** — *Install-time permission:* Allows Traxxer to run a visible foreground service while a walk is actively being recorded so Android does not pause or close tracking when the screen turns off or you switch to another app. The service stops automatically when your walk ends.
* **Location Foreground Service (`android.permission.FOREGROUND_SERVICE_LOCATION`)** — *Install-time permission (required on Android 14+):* Declares to Android that Traxxer's active-walk foreground service accesses location data, allowing continuous GPS tracking with the screen off or in the background without requesting permanent "Allow all the time" background location permission (`ACCESS_BACKGROUND_LOCATION`).
* **Notifications (`android.permission.POST_NOTIFICATIONS`)** — *Runtime permission on Android 13+ (optional):* Used to show the ongoing status notification while a walk is being tracked (elapsed time, distance, and return-to-start estimate when enabled) and to post walk alerts (for example, when a walk stops automatically upon returning to the start, or if tracking stops unexpectedly or a walk cannot be saved). If denied, tracking still works, though system notifications will not appear.
* **Internet (`android.permission.INTERNET`)** — *Install-time permission:* Used to download OpenStreetMap map tiles (`tile.openstreetmap.org`) over HTTPS for the live map and exported walk images (tiles are cached locally on your device), to look up nearby street or area names via Android's built-in reverse geocoding service for automatic walk naming, and to open external links you tap on the About page (GitHub, this Privacy Policy, or email). GPS walk recording itself works offline.
* **View Network Connections (`android.permission.ACCESS_NETWORK_STATE`)** — *Install-time permission:* Used to check whether the device currently has internet access and detect when connectivity returns so Traxxer can automatically name walks that were recorded while offline, without making unnecessary network requests while offline.
* **Control Vibration (`android.permission.VIBRATE`)** — *Install-time permission:* Used to give a brief vibration when a walk is automatically stopped upon returning to your starting point, so you notice even when your phone is in your pocket or the screen is off.

Traxxer does **not** request permanent background location (`ACCESS_BACKGROUND_LOCATION`), camera, microphone, contacts, or broad file/storage permissions (exported walk images are saved through Android's MediaStore). Note that standard AndroidX / .NET MAUI framework libraries bundled with the App may include additional manifest declarations in the packaged APK (such as `USE_BIOMETRIC` and `USE_FINGERPRINT`) that Traxxer does not call or use.

## 5. Your Choices and Permissions

* **Location Permissions:** You can grant or revoke Traxxer’s access to your device's location at any time through your Android device settings. Please note that revoking precise location permissions will prevent the map and route-tracking features from functioning properly.
* **Notification Permissions:** You can enable or disable Traxxer's notifications (including separate channels for ongoing walk tracking and walk alerts) at any time through your Android device settings.
* **Deleting Local Data:** Because your route data is stored locally on your device, you can delete it at any time by clearing the App's storage in your Android settings or by uninstalling the App.
* **Analytics Opt-Out:** You can limit analytics tracking by resetting or deleting your Advertising ID in your Android device's Privacy settings.

## 6. Children’s Privacy

Traxxer is not directed to children under the age of 13 (or the applicable age of digital consent in your jurisdiction). We do not knowingly collect personal information from children. If you believe a child has provided us with personal data, please contact us so we can take appropriate action.

## 7. Changes to This Privacy Policy

We may update this Privacy Policy from time to time to reflect changes in the App's features or legal requirements. Any updates will be posted at this URL with a revised "Effective Date."

## 8. Contact Us

If you have questions or requests regarding this Privacy Policy or your data, please contact us at:

* **Developer:** Steven Kollmansberger
* **Email:** traxxer@kolls.net
