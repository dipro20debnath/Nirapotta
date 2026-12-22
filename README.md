<img src="docs/img/logo.svg" width="96" alt="নিরাপত্তার লোগো: দুই হাতে আগলে রাখা প্রদীপ">

# Nirapotta (নিরাপত্তা) — AEGIS GUARD Lite

বাংলাদেশি ব্যবহারকারীদের জন্য লোকাল-ফার্স্ট নিরাপত্তা অ্যাপ (Android + Windows)। সব যাচাই ডিভাইসেই হয়।

| ফোল্ডার | কী আছে | বিল্ড |
|---|---|---|
| `android/` | Kotlin + Jetpack Compose অ্যাপ (minSdk 29, targetSdk 36) | `cd android && ./gradlew testDebugUnitTest lintDebug assembleDebug` |
| `windows/` | .NET 10: `Nirapotta.Core`, `Nirapotta.Service` (Windows সার্ভিস), `Nirapotta.App` (WPF + WPF-UI), টেস্ট, `installer/` | `cd windows && dotnet build -c Release && dotnet test -c Release` |
| `design/`, `tools/` | ডিজাইন টোকেন, লোগো ও জেনারেটর | `python3 tools/design_tokens.py --check`, `python3 tools/logo.py --check` |
| `dashboard/` | ৩০ দিনের কর্মপ্রবাহ ড্যাশবোর্ড | — |
| `docs/` | প্ল্যান, থ্রেট মডেল, প্রযুক্তিগত সিদ্ধান্ত | — |

## নিজে চালিয়ে দেখো

ব্যবহারকারীদের জন্য সহজ বাংলা নির্দেশিকা (ইনস্টল, প্রতিটা পাতা, সতর্কতা পেলে কী করবেন): **[docs/USER_GUIDE.md](docs/USER_GUIDE.md)**

GitHub Actions থেকে Android APK আর Windows ইনস্টলার নামিয়ে ফোন/কম্পিউটারে চালানোর ধাপ: **[docs/RUNNING.md](docs/RUNNING.md)**

লঞ্চের বাকি ধাপ, কে করবে আর সবচেয়ে আগে কবে: **[docs/LAUNCH.md](docs/LAUNCH.md)**

## নথি

- [৩০ দিনের প্ল্যান ও বাস্তবতা যাচাই](docs/AEGIS_GUARD_MVP_PLAN.md)
- [থ্রেট মডেল (STRIDE) ও পারমিশন রেজিস্টার](docs/THREAT_MODEL.md)
- [প্রযুক্তিগত সিদ্ধান্ত](docs/DECISIONS.md)
- [আর্কিটেকচার: মডিউল ও পাইপ প্রোটোকল](docs/ARCHITECTURE.md)
- [Wireframe ও স্ক্রিন প্রবাহ](docs/WIREFRAMES.md)
- [প্রাইভেসি পলিসি (খসড়া)](docs/PRIVACY_POLICY.md)
- [সতর্কবার্তা লেখার নিয়ম](docs/ALERT_COPY.md)

## কর্মপ্রবাহ ড্যাশবোর্ড

- লাইভ ড্যাশবোর্ড: https://claude.ai/artifact/AgXwRPQcyJyaKUKr2cLxWw (প্রাইভেট, Share মেনু থেকে টিমকে দাও)
- সোর্স: [dashboard/index.html](dashboard/index.html)
- ৩০ দিনের কাজের ডেটা: [dashboard/seed/plan.json](dashboard/seed/plan.json)

## লাইসেন্স

GNU General Public License v3.0। পুরো লেখা: [LICENSE](LICENSE)। অন্যদের ডেটা ও লাইব্রেরির কৃতিত্ব: [NOTICE.md](NOTICE.md) (স্টকারওয়্যার তালিকা: Echap, CC BY 4.0)।
