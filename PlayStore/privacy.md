
# Privacy Policy for Traxxer

**Effective Date:** November 24, 2026

This Privacy Policy describes how **Steven Kollmansberger** ("we," "our," or "us") collects, uses, and shares information when you use the **Traxxer** mobile application (the "App").

## 1. Information We Collect and How We Use It

Traxxer is designed with data minimization in mind. We do not require you to create an account, and we do not intentionally collect personally identifiable information such as your name, email address, or phone number. However, the App processes the following types of data to provide its core functionality:

* **Precise Location Data:** Traxxer accesses your device’s precise GPS location (foreground/background location, depending on your permissions) to display your position on a map, track your routes, and retrieve relevant map imagery.
* **Usage and Device Analytics:** We use Google Analytics for Firebase to collect anonymized or pseudonymized diagnostic and usage data. This includes device type, operating system version, app crashes, session duration, and general interaction events (such as button clicks or screen views) to help us monitor stability and improve the App.

## 2. Third-Party Services and Data Sharing

We do not sell your personal data. However, to operate the App, certain data is transmitted to the following third-party service providers:

* **OpenStreetMap (OSM):** To render map tiles for your current area, Traxxer sends requests containing your precise geographic coordinates and your device's IP address to OpenStreetMap tile servers. Your use of map data is subject to the [OpenStreetMap Privacy Policy](https://osmfoundation.org/wiki/Privacy_Policy).
* **Google Analytics (Firebase):** Usage metrics and device identifiers (such as the Android Advertising ID or Firebase Installation ID) are transmitted to and processed by Google to provide us with aggregated analytics. You can review how Google handles this data in the [Google Privacy Policy](https://policies.google.com/privacy).

## 3. Data Storage and Retention

* **Local Storage:** Any routes, tracks, or preferences you record in Traxxer are stored locally on your device. We do not maintain external servers to store your personal tracking history.
* **Third-Party Retention:** Data transmitted to OpenStreetMap (such as server access logs containing IP addresses and tile coordinates) and Google Analytics is retained according to their respective data retention policies.

## 4. Your Choices and Permissions

* **Location Permissions:** You can grant or revoke Traxxer’s access to your device's location at any time through your Android device settings. Please note that revoking precise location permissions will prevent the map and route-tracking features from functioning properly.
* **Deleting Local Data:** Because your route data is stored locally on your device, you can delete it at any time by clearing the App's storage in your Android settings or by uninstalling the App.
* **Analytics Opt-Out:** You can limit analytics tracking by resetting or deleting your Advertising ID in your Android device's Privacy settings.

## 5. Children’s Privacy

Traxxer is not directed to children under the age of 13 (or the applicable age of digital consent in your jurisdiction). We do not knowingly collect personal information from children. If you believe a child has provided us with personal data, please contact us so we can take appropriate action.

## 6. Changes to This Privacy Policy

We may update this Privacy Policy from time to time to reflect changes in the App's features or legal requirements. Any updates will be posted at this URL with a revised "Effective Date."

## 7. Contact Us

If you have questions or requests regarding this Privacy Policy or your data, please contact us at:

* **Developer:** Steven Kollmansberger
* **Email:** traxxer@kolls.net

---

### Quick Reminders for Your Play Console Submission:

* **Data Safety Form Alignment:** Make sure your answers in the Google Play Console **Data Safety** section match this policy:
* Declare **Location (Precise location)** as *Collected* and *Shared* (with OpenStreetMap) for *App functionality*. Note whether it is processed ephemerally (if you aren't saving coordinates on a remote server).
* Declare **App activity** and **Device or other IDs** as *Collected* (for *Analytics*) once you integrate the Google Analytics SDK.


* **Foreground Service Disclosure:** If Traxxer uses a foreground service notification to track walks/rides while the screen is off, ensure your Play Console **App Content** declarations accurately explain why location access is needed while the app is not actively on screen.
* **OSM Tile Usage Policy:** Keep in mind that OpenStreetMap's public tile servers (`tile.openstreetmap.org`) enforce a strict [Tile Usage Policy](https://operations.osmfoundation.org/policies/tiles/) requiring a custom `User-Agent` header in your HTTP requests and proper map attribution (`© OpenStreetMap contributors`) visible inside your app UI.