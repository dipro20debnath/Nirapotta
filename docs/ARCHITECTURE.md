# আর্কিটেকচার

## Android মডিউল

```mermaid
flowchart TD
  app[":app<br/>Activity, স্ক্রিন, নেভিগেশন"] --> ds[":core:designsystem<br/>থিম, টোকেন, শিল্ড"]
  app --> model[":core:model<br/>ScoreBand ও ডোমেইন টাইপ<br/>(শুধু Kotlin, Android নয়)"]
  ds --> model
  app --> scanner[":core:scanner<br/>অ্যাপ ইনভেন্টরি, ইনস্টলার সোর্স, সার্ট হ্যাশ"]
  app --> rules[":core:rules<br/>রিস্ক ইঞ্জিন: data/rules/android.json → স্কোর"]
  app --> data[":core:data<br/>সেটিং ও সম্মতি (DataStore)<br/>হ্যাশ-চেইনড ইভেন্ট লগ"]
  data --> model
  scanner -.-> model
  rules -.-> model
```

| মডিউল | ধরন | কেন আলাদা |
|---|---|---|
| `:core:model` | Kotlin JVM | Android ছাড়া চলে, তাই রুল আর স্কোরের টেস্ট মিলিসেকেন্ডে হয় |
| `:core:designsystem` | Android library | রঙ/মাপ `design-tokens.json` থেকে জেনারেট হয়; সব স্ক্রিন এক চেহারা পায় |
| `:core:scanner` | Android library | PackageManager থেকে অ্যাপ তালিকা, উৎস (`getInstallSourceInfo`), সাইনিং সার্টের SHA-256; উৎসের শ্রেণিবিভাগ (`InstallSource.classify`) `:core:model`-এ, JVM-এ টেস্ট হয় |
| `:core:rules` | Kotlin JVM | নিয়ম ফাইল পড়ে (kotlinx.serialization) প্রতিটি অ্যাপে নিয়ম মেলায়, ০–১০০ স্কোর বানায়; আসল নিয়ম ফাইল দিয়েই টেস্ট হয় |
| `:core:data` | Android library | ফোনের ভেতরে সংরক্ষণ: দিন ৩ থেকে ভাষা, সহজ মোড, সম্মতি; দিন ১২ থেকে হ্যাশ-চেইনড ইভেন্ট লগ (docs/EVENT_LOG.md) |
| `:app` | Android app | শুধু UI জোড়া লাগায়; ব্যবসায়িক যুক্তি এখানে নয় |

ড্যাশ লাইনের মডিউলগুলো যেদিন প্রথম আসল কোড পাবে, সেদিন তৈরি হবে। ফাঁকা মডিউল আগে থেকে রাখা হয় না।

## Windows

```mermaid
flowchart LR
  subgraph User["ব্যবহারকারীর সেশন"]
    APP["Nirapotta.App (WPF)<br/>ServiceClient + ServerVerifier"]
  end
  subgraph System["LocalSystem"]
    SVC["Nirapotta.Service<br/>Worker → PipeHost"]
    DB[("%ProgramData%\Nirapotta\nirapotta.db<br/>শুধু SYSTEM + Administrators")]
  end
  APP <-->|"Named Pipe: Nirapotta.Service.v1<br/>৪ বাইট দৈর্ঘ্য + JSON, ≤৬৪ KB"| SVC
  SVC --> DB
  CORE["Nirapotta.Core<br/>প্রোটোকল, ডিসপ্যাচার, EventStore"]
  APP -.-> CORE
  SVC -.-> CORE
```

| প্রজেক্ট | টার্গেট | দায়িত্ব |
|---|---|---|
| `Nirapotta.Core` | net10.0 | পাইপ প্রোটোকল, কমান্ড allow-list, `RequestDispatcher`, `PipeHost`, `ServiceClient`, `EventStore` (SQLite)। কোনো Windows API নেই, তাই Linux CI-তে পুরোটা টেস্ট হয় |
| `Nirapotta.Service` | net10.0-windows | Windows সার্ভিস; পাইপের ACL (`SecurePipeFactory`), ডেটা ফোল্ডারের ACL (`DataDirectory`) |
| `Nirapotta.App` | net10.0-windows10.0.19041.0 | WPF + WPF-UI; পাইপের অপর প্রান্ত আসল সার্ভিস কি না যাচাই (`ServerVerifier`) |
| `Nirapotta.Core.Tests` | net10.0 | xUnit; আসল named pipe দিয়ে end-to-end টেস্টসহ |

### পাইপ প্রোটোকল v1

প্রতি সংযোগে একটি অনুরোধ, একটি উত্তর।

```
অনুরোধ:  {"version":1,"command":"get-status"}
উত্তর:   {"ok":true,"status":{"serviceVersion":"0.1.0","startedAt":"…","eventCount":3}}
ভুল:     {"ok":false,"error":"unknown-command"}
```

| কমান্ড | কাজ |
|---|---|
| `ping` | সার্ভিস জীবিত কি না |
| `get-status` | সংস্করণ, শুরুর সময়, ইভেন্ট সংখ্যা |
| `get-security-checks` | আটটি সিস্টেম চেক, স্টার্টআপ অডিট (Run কী, Startup ফোল্ডার, `\Microsoft\`-এর বাইরের নির্ধারিত কাজ, স্বয়ংক্রিয় সার্ভিস) আর স্কোর; প্রতি স্ক্যানে একটি `scan.completed` ইভেন্ট রেকর্ড হয়। ১৫ সেকেন্ডে শেষ না হলে উত্তর `error: "scan-running"`; আবার একই কমান্ড দিলে সেই স্ক্যানেরই ফল আসে (সিদ্ধান্ত ০৪৬) |

নতুন কমান্ড যোগ করার নিয়ম: `Commands.All`-এ যোগ, `docs/THREAT_MODEL.md`-এর E1 সারি পড়ে নিশ্চিত হও যে কমান্ডটি ক্লায়েন্টের দেওয়া পাথ, কমান্ড লাইন বা রেজিস্ট্রি কী চালায় না, আর একটি টেস্ট।

## ডিজাইন টোকেন

`design/design-tokens.json` → `python3 tools/design_tokens.py` →
- `android/core/designsystem/.../Tokens.kt`
- `windows/src/Nirapotta.App/Themes/Tokens.Light.xaml`, `Tokens.Dark.xaml`

জেনারেটর প্রতিটি টেক্সট/পটভূমি জোড়ার WCAG কনট্রাস্ট মাপে; ৪.৫:১-এর কম হলে ব্যর্থ হয়। CI (`design-tokens.yml`) নিশ্চিত করে যে জেনারেট করা ফাইলগুলো JSON-এর সাথে মেলে।

## নিয়ম ফাইল (`data/rules/`)

```json
{ "id": "AND-004", "severity": "critical",
  "match": { "source": ["Sideloaded", "Unknown"], "granted": ["Accessibility"] },
  "title": { "bn": "…", "en": "…" }, "why": { "bn": "…", "en": "…" }, "fix": { "bn": "…", "en": "…" } }
```

| প্ল্যাটফর্ম | মেলানোর শর্ত |
|---|---|
| Android | `ioc` (stalkerware/watchware), `iocBy` (certificate/package), `source`, `granted`, `requested`, `system` |
| Windows (স্টার্টআপ) | `location`, `imageIn` (temp, downloads, userprofile, …), `exe`, `argsMatch` (regex), `missing`, `unquotedSpace` |
| Windows (চেক) | `check` + `status`; লেখা আসে অ্যাপের চেক-লেখা থেকে |

স্কোরের সূত্র: [DECISIONS.md ০১২](DECISIONS.md)।
