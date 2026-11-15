# Third-party data and libraries

Nirapotta is licensed under the GNU GPL v3.0 (see LICENSE). It also ships data and
uses libraries from others under their own licences:

| What | Where | Licence | Source |
|---|---|---|---|
| Stalkerware indicators (package names, certificate SHA-1, domains) | `data/stalkerware-iocs.json`, bundled in the Android app | CC BY 4.0 | Echap, https://github.com/AssoEchap/stalkerware-indicators (commit and date recorded in the file) |
| Malware SHA-256 hashes and malware-hosting domains (threat feed) | `feed.json` release asset, downloaded by the Windows service | abuse.ch terms of use (free under fair use; commercial use may need a subscription; check before release) | abuse.ch MalwareBazaar https://bazaar.abuse.ch/ and URLhaus https://urlhaus.abuse.ch/ |
| cryptography (feed tool only, not shipped) | `tools/feed.py` | Apache 2.0 / BSD | https://cryptography.io/ |
| AndroidX, Jetpack Compose, DataStore | Android app | Apache 2.0 | https://developer.android.com/jetpack/androidx |
| .NET runtime and libraries | Windows app and service | MIT | https://github.com/dotnet |
| WPF-UI | Windows app | MIT | https://github.com/lepoco/wpfui |
| Microsoft.Data.Sqlite, System.Management | Windows service | MIT | https://github.com/dotnet |

The Echap data is used unchanged except for selecting fields and lower-casing
certificate fingerprints (`tools/import_echap.py`). The Android app shows the
attribution under the app list.
