# Third-party data and libraries

Nirapotta is licensed under the GNU GPL v3.0 (see LICENSE). It also ships data and
uses libraries from others under their own licences:

| What | Where | Licence | Source |
|---|---|---|---|
| Stalkerware indicators (package names, certificate SHA-1, domains) | `data/stalkerware-iocs.json`, bundled in the Android app | CC BY 4.0 | Echap, https://github.com/AssoEchap/stalkerware-indicators (commit and date recorded in the file) |
| AndroidX, Jetpack Compose, DataStore | Android app | Apache 2.0 | https://developer.android.com/jetpack/androidx |
| .NET runtime and libraries | Windows app and service | MIT | https://github.com/dotnet |
| WPF-UI | Windows app | MIT | https://github.com/lepoco/wpfui |
| Microsoft.Data.Sqlite, System.Management | Windows service | MIT | https://github.com/dotnet |

The Echap data is used unchanged except for selecting fields and lower-casing
certificate fingerprints (`tools/import_echap.py`). The Android app shows the
attribution under the app list.
