# AEGIS GUARD (নিরাপত্তা): ফিচার, বাস্তবতা যাচাই, ডিজাইন ও ৩০ দিনের প্ল্যান

৩০ দিনে পুরো ১৫-মডিউলের AEGIS GUARD বানানো সম্ভব নয়। তবে Android ও Windows-এর একটি ভালো লোকাল MVP ৩০ দিনে বানানো যায়: অ্যাপ/পারমিশন রিস্ক অডিট, ভুয়া APK শনাক্তকরণ, স্ক্যাম লিংক চেকার, কনফিগ চেক, Windows-এ Defender/লগইন/USB/স্টার্টআপ অডিট, সিকিউরিটি স্কোর আর বাংলা অ্যানিমেটেড UI। তবে Google Play-তে পাবলিক রিলিজ হবে ৩৫–৪০ দিনে। পুরো স্পেক (NIDS, AI, ফরেনসিক, কমান্ড সেন্টার) ১–৩ জন ছাত্রের জন্য ৬–১২ মাসের কাজ। কিছু অংশ সাধারণ থার্ড-পার্টি অ্যাপে কখনোই পুরোপুরি সম্ভব নয়: অন্য অ্যাপের ক্যামেরা/মাইক ব্যবহার দেখা, SMS পড়া আর কার্নেল ড্রাইভার।

## TL;DR
- **সিদ্ধান্ত:** ৩০ দিনে "AEGIS GUARD Lite" বানাও। লক্ষ্য বাংলাদেশের আসল ঝুঁকি: ভুয়া bKash/Nagad/স্কলারশিপ APK, Accessibility-অপব্যবহারকারী অ্যাপ, স্ক্যাম লিংক, দুর্বল সেটিং। ওয়েব ড্যাশবোর্ড/ব্যাকএন্ড, AI, NIDS মাস ২–৬-এ নাও। ক্লাউডে ডেটা নিলে আইনি দায়, খরচ আর আক্রমণের ঝুঁকি বাড়ে।
- **প্ল্যাটফর্ম বাস্তবতা:** Play-তে QUERY_ALL_PACKAGES অ্যান্টিভাইরাস অ্যাপের জন্য অনুমোদিত, তবে ডিক্লারেশন লাগে। SMS/Call Log পারমিশন শুধু ডিফল্ট SMS/Phone হ্যান্ডলার পায়। অন্য অ্যাপের ক্যামেরা/মাইক দেখতে signature-level WATCH_APPOPS লাগে, যা পাওয়া যাবে না। Windows-এ সব কাজ ইউজার-মোডে হবে (Event Log, WMI, ETW)। Microsoft-এর CVP David Weston ২৬ জুন ২০২৫-এ জানান, জুলাই ২০২৫ থেকে MVI পার্টনাররা প্রাইভেট প্রিভিউতে এমন সমাধান বানানো শুরু করবে যা "run outside the Windows kernel"।
- **রিলিজ ও খরচ:** Play অ্যাকাউন্ট $২৫। Play Console Help অনুযায়ী ১৩ নভেম্বর ২০২৩-এর পরে খোলা পার্সোনাল অ্যাকাউন্টে অন্তত ১২ জন টেস্টারের টানা ১৪ দিনের ক্লোজড টেস্ট বাধ্যতামূলক। বাংলাদেশি ব্যক্তি Azure Artifact Signing পাবে না। সবচেয়ে সস্তা পথ Certum Open Source Code Signing in the Cloud। Certum-এর অফিসিয়াল শপে এর দাম €৪৯ (shop.certum.eu) / $৫৮ (certum.store)। ৩০ দিনের ন্যূনতম খরচ প্রায় $৮৩–১০০ (≈১০,০০০–১২,২০০ টাকা)।

---

## ১. সৎ সারসংক্ষেপ ও সম্ভাব্যতার রায়

তোমার স্পেক আসলে তিনটি আলাদা প্রোডাক্ট: মোবাইল অ্যান্টি-মালওয়্যার, Windows EDR আর SOC ড্যাশবোর্ড। বড় কোম্পানি এগুলো বহু বছর ধরে বানায়। ছাত্র হিসেবে সঠিক অংশটি বেছে নিখুঁতভাবে বানানোই আসল দক্ষতা।

| স্তর | বাস্তব সময় (১–৩ জন, ফুল-টাইম) |
|---|---|
| Android + Windows লোকাল MVP | ৩০ দিন |
| Play Store পাবলিক রিলিজ | ৩৫–৪৫ দিন |
| অপ্ট-ইন ক্লাউড + ড্যাশবোর্ড | মাস ২–৩ |
| নেটওয়ার্ক মনিটরিং, YARA, রুল ইঞ্জিন | মাস ৩–৫ |
| AI ব্যাখ্যা, ফরেনসিক, পলিসি | মাস ৪–৬ |
| এন্টারপ্রাইজ-গ্রেড EDR/NIDS | ১–৩ বছর+ (ইউজার-মোডে কিছু অংশ কখনোই সম্ভব নয়) |

**তিনটি সত্য:**
1. **Android স্যান্ডবক্স আসল দেয়াল।** অফিসিয়াল AppOpsManager ডকুমেন্টেশন বলে, WATCH_APPOPS না থাকলে AppOps পরিবর্তন শুধু নিজের UID-এর জন্য দেখা যায়। [android](https://developer.android.com/reference/android/app/AppOpsManager) [googlesource](https://android.googlesource.com/platform/frameworks/base/+/master/core/java/android/app/AppOpsManager.java)
2. **Google নিজেই অনেক কাজ করছে।** Play Protect, কল-চলাকালীন স্ক্যাম সুরক্ষা আর ডেভেলপার ভেরিফিকেশন আছে। [blog](https://blog.google/security/whats-new-in-android-security-privacy-2025/) [TechCrunch](https://techcrunch.com/2025/05/13/google-announces-new-security-features-for-android-for-protection-against-scam-and-theft) তোমার মূল্য সেখানে, যেখানে Google পৌঁছায় না: বাংলা ভাষা, bKash/Nagad-কেন্দ্রিক স্ক্যাম, সহজ মোড।
3. **বিশ্বাসই প্রোডাক্ট।** ওপেন-সোর্স কোড, ডিভাইসেই ডেটা রাখা, ভয় দেখিয়ে বিক্রি না করা: এগুলো ছাড়া সাধারণ মানুষ একটি অচেনা "সিকিউরিটি অ্যাপ" বিশ্বাস করবে না।

**বাংলাদেশের আসল হুমকি:**
- **SikkahBot:** Cyble Research and Intelligence Labs (CRIL)-এর ২৮ আগস্ট ২০২৫-এর বিশ্লেষণ অনুযায়ী SikkahBot "active since July 2024 and explicitly targeting students in Bangladesh"। বাংলাদেশ শিক্ষা বোর্ডের নামে ভুয়া স্কলারশিপ APK শর্ট-লিংকে ছড়ানো হচ্ছে। অ্যাপটি "bkash", "NAGAD", "MYGP" কিওয়ার্ড ও 16216/26969 নম্বরের SMS আটকায়। Accessibility অপব্যবহার করে bKash, Nagad, DBBL অ্যাপে PIN অটো-ফিল করে এবং USSD লেনদেন চালায়।
- **WhatsApp বিনিয়োগ প্রতারণা:** Dismislab-এর "From Facebook ads to WhatsApp groups" অনুসন্ধান পেয়েছে, অন্তত সাতটি Facebook পেজের বিজ্ঞাপন মানুষকে এমন WhatsApp গ্রুপে নিয়ে যায় যেগুলো City Brokerage Limited ও BRAC EPL Securities-এর নাম ব্যবহার করে। সেখান থেকে ভুয়া অ্যাপ/ওয়েবসাইটে পাঠিয়ে bKash/Nagad-এ টাকা জমা দেওয়ানো হয়।
- **MFS ছদ্মবেশ:** "অ্যাকাউন্ট ভেরিফাই করুন" ধরনের লিংক আর ভুয়া কাস্টমার কেয়ার কলে OTP/PIN চাওয়া। [moneybag](https://moneybag.com.bd/fraud-red-flags-in-bkash-transactions/) [lock](https://lock.pub/en/blog/bkash-nagad-fraud-prevention) [fraudguard](https://fraudguard.news/bkash-scam-hits-500-users-in-dhaka-heres-how-to-stay-safe/) [lawgratis](https://www.lawgratis.com/blog-detail/phishing-scams-targeting-citizens-in-bangladesh)

তাই MVP-র কেন্দ্রে চারটি প্রশ্ন: **কোন অ্যাপ Play-এর বাইরে থেকে এসেছে? কার Accessibility/SMS/Overlay/Device Admin ক্ষমতা আছে? কোন অ্যাপ bKash-এর মতো দেখতে কিন্তু সাইনিং সার্টিফিকেট আলাদা? লিংকটি বিপজ্জনক কি না?** চারটিই নন-রুট অ্যাপে সম্ভব, আর চারটিই SikkahBot-জাতীয় আক্রমণের সংকেত ধরে।

---

## ২. নতুন ফিচার: গ্যাপ বিশ্লেষণ

**বাজার থেকে শিক্ষা:**
- **Google:** Android 16-এ অচেনা নম্বরের সাথে কল চলাকালীন প্রথমবার সাইডলোড আর Accessibility দেওয়া ব্লক হয়। Android 6+-এ কল চলাকালীন Play Protect বন্ধ করাও আটকানো হয়। [newsbytesapp](https://www.newsbytesapp.com/news/science/google-enhances-android-security-against-phone-scams/story) [TechCrunch](https://techcrunch.com/2025/05/13/google-announces-new-security-features-for-android-for-protection-against-scam-and-theft) ব্যাংকিং অ্যাপের স্ক্রিন-শেয়ার সতর্কতা UK থেকে শুরু হয়ে US (Cash App, JPMorganChase) আর ভারতে (Google Pay, Paytm, Navi) পৌঁছেছে। [googleblog](https://security.googleblog.com/2025/12/android-expands-pilot-in-call-scam-protection-financial-apps.html) [Android Police](https://www.androidpolice.com/phone-by-google-scam-detection-enhancements/) [Bleeping Computer](https://www.bleepingcomputer.com/news/security/google-expands-android-scam-protection-feature-to-chase-cash-app-in-us/) [gulfnews](https://gulfnews.com/technology/media/google-ramps-up-ai-scam-protection-in-india-1.500355149) **বাংলাদেশ বা bKash/Nagad নেই।** TechCrunch-এর নভেম্বর ২০২৫-এর সংশোধিত প্রতিবেদন অনুযায়ী ভারতে Gemini Nano-ভিত্তিক অন-ডিভাইস স্ক্যাম কল ডিটেকশন শুধু Pixel 9+ ফোনে আর শুধু হিন্দি ও ইংরেজিতে চলে। বাংলা স্ক্যাম সনাক্তকরণ তাই আসল শূন্যস্থান।
- **MVT, Hypatia, TinyCheck, Echap stalkerware-indicators:** IOC-ভিত্তিক স্টকারওয়্যার শনাক্তকরণ (প্যাকেজ, সার্ট, ডোমেইন)। লাইসেন্স যাচাই করে অফলাইনে বান্ডল করো।
- **Exodus Privacy:** অ্যাপের ভেতরের ট্র্যাকার SDK শনাক্ত করে।
- **RethinkDNS/NetGuard:** VpnService-ভিত্তিক লোকাল ফায়ারওয়াল। [protectstar](https://www.protectstar.com/en/vpnservice-disclosure)
- **Wazuh/Sigma/LOLBAS:** ডিটেকশন লজিক কোডে নয়, YAML রুলে রাখো।
- **Defender:** Windows-এ তোমার অ্যাপ দ্বিতীয় অ্যান্টিভাইরাস হবে না। হবে "সিকিউরিটি হেলথ কোচ + অনুপ্রবেশ সতর্কতা"।

**ফিচার টেবিল** (মূল্য/সম্ভাব্যতা ৫ = সেরা; শ্রম ৫ = কঠিন)

| ফিচার | প্ল্যাটফর্ম | মূল্য | সম্ভাব্যতা | শ্রম | অগ্রাধিকার |
|---|---|---|---|---|---|
| ভুয়া MFS/ব্যাংক অ্যাপ ডিটেক্টর (নাম/আইকন মিল + সার্ট অমিল) | Android | ৫ | ৫ | ২ | **MVP** |
| সাইডলোড সতর্কতা (getInstallSourceInfo) | Android | ৫ | ৫ | ১ | **MVP** |
| বিপজ্জনক ক্ষমতা অডিট (Accessibility, Device Admin, Notification Listener, Overlay, SMS) | Android | ৫ | ৪ | ২ | **MVP** |
| নতুন অ্যাপ ইনস্টলে স্ক্যান | Android | ৫ | ৪ | ২ | **MVP** |
| স্ক্যাম লিংক চেকার (Share/পেস্ট) | উভয় | ৫ | ৫ | ২ | **MVP** |
| QR নিরাপত্তা স্ক্যানার (ML Kit) | Android | ৪ | ৫ | ১ | **MVP** |
| বাংলা স্ক্যাম মেসেজ চেকার (শেয়ার-ভিত্তিক, রুল) | Android | ৫ | ৪ | ৩ | **MVP** (ML পরে) |
| "সব ঠিক করো" গাইডেড চেকলিস্ট | উভয় | ৫ | ৫ | ২ | **MVP** |
| বাংলা/ইংরেজি UI + সহজ মোড | উভয় | ৫ | ৫ | ২ | **MVP** |
| মাইক্রো-লেসন ও স্কোর গেমিফিকেশন | উভয় | ৪ | ৫ | ১ | **MVP** |
| স্টকারওয়্যার IOC স্ক্যান | Android | ৫ | ৪ | ২ | **MVP** |
| লিক পাসওয়ার্ড চেক (HIBP) | উভয় | ৪ | ৫ | ১ | **MVP** |
| ব্যর্থ লগইন সতর্কতা (4625) | Windows | ৪ | ৫ | ২ | **MVP** |
| স্টার্টআপ/টাস্ক/সার্ভিস অডিট | Windows | ৪ | ৫ | ২ | **MVP** |
| প্রসেস + SHA-256 + সাইনার | Windows | ৩ | ৫ | ২ | **MVP** |
| USB সতর্কতা + HID সন্দেহ | Windows | ৩ | ৪ | ২ | **MVP** |
| Ransomware canary (শুধু সতর্কতা) | Windows | ৪ | ৪ | ২ | **MVP** |
| ট্র্যাকার শনাক্তকরণ | Android | ৩ | ৪ | ৩ | মাস ২ |
| পাবলিক Wi-Fi চেক | উভয় | ৩ | ৩ | ২ | মাস ২ |
| SIM পরিবর্তন সতর্কতা | Android | ৩ | ৩ | ২ | পরে |
| কল চলাকালীন MFS অ্যাপ সতর্কতা | Android | ৪ | ২ | ৩ | পরে (পরীক্ষামূলক) |
| VpnService DNS ফিল্টার | Android | ৪ | ৩ | ৪ | মাস ৩–৪ |
| Bluetooth ট্র্যাকার, অ্যান্টি-থেফট, অ্যাপ লক | Android | ২–৩ | ২ | ৩–৪ | বাদ, বিল্ট-ইন ফিচারে গাইড করো |

অ্যান্টি-থেফট আর অ্যাপ লক বাদ দেওয়ার কারণ আছে। Android-এ Theft Protection, Private Space আর Find My Device আগে থেকেই আছে। Device Admin চাইলে তোমার অ্যাপ নিজেই স্টকারওয়্যারের মতো দেখাবে।

---

## ৩. মডিউলভিত্তিক সম্ভাব্যতা

### ৩.১ Android নীতি ও API

| বিষয় | যাচাইকৃত তথ্য | রায় |
|---|---|---|
| QUERY_ALL_PACKAGES | Play-এর অনুমোদিত ব্যবহারের মধ্যে "antivirus apps" আছে। Declaration Form লাগে [google](https://support.google.com/googleplay/android-developer/answer/10158779?hl=en) | **সম্ভব** |
| SMS/Call Log | অ্যাপকে "actively registered as the default SMS or Assistant handler" হতে হবে [google](https://support.google.com/googleplay/android-developer/answer/16558241) | **সম্ভব নয়**: শেয়ার-ভিত্তিক চেক করো |
| AccessibilityService | ডিক্লারেশন, প্রমিনেন্ট ডিসক্লোজার ও সম্মতি লাগে। নিরাপত্তা নিয়ন্ত্রণ বাইপাসে ব্যবহার নিষিদ্ধ [google](https://support.google.com/googleplay/android-developer/answer/16558241) [google](https://support.google.com/googleplay/android-developer/answer/16909972?hl=en) | **নিজে ব্যবহার কোরো না**। অন্যদের সার্ভিস তালিকা (getEnabledAccessibilityServiceList) দেখা যায় |
| VpnService | VPN মূল কাজ হলে বা device security/network tools-এর মতো ব্যতিক্রমে অনুমোদিত; ডিক্লারেশন লাগে [google](https://support.google.com/googleplay/android-developer/answer/12564964?hl=en) [google](https://support.google.com/googleplay/android-developer/answer/16585319?hl=en) [bitdefender](https://www.bitdefender.com/en-us/blog/hotforsecurity/google-plans-to-bar-android-vpn-apps-from-blocking-or-interfering-with-ads) | **পরে** |
| অন্য অ্যাপের ক্যামেরা/মাইক | WATCH_APPOPS ছাড়া শুধু নিজের UID [android](https://developer.android.com/reference/android/app/AppOpsManager) [github](https://github.com/a23521745-hub/X-Security/pull/17) | **সম্ভব নয়**। CameraManager.AvailabilityCallback শুধু জানায় "ক্যামেরা ব্যস্ত" |
| ২৪/৭ মনিটরিং | Android 14+-এ FGS type বাধ্যতামূলক, ব্যাটারি খরচও বেশি | WorkManager পর্যায়ক্রমিক স্ক্যান + getChangedPackages |
| টার্গেট API | ৩১ আগস্ট ২০২৬ থেকে নতুন অ্যাপ ও আপডেটকে API 36 টার্গেট করতে হবে [google](https://support.google.com/googleplay/android-developer/answer/11926878?hl=en) [median](https://median.co/blog/google-plays-target-api-level-requirement-for-android-apps) [newly](https://newly.app/guides/android-target-sdk-deadline) | targetSdk 36 |
| ডেভেলপার ভেরিফিকেশন | ৩০ সেপ্টেম্বর ২০২৬ থেকে ব্রাজিল, ইন্দোনেশিয়া, সিঙ্গাপুর, থাইল্যান্ডে কার্যকর; ২০২৭-এ বিশ্বব্যাপী। ছাত্রদের "limited distribution" অ্যাকাউন্ট ID/ফি ছাড়া সর্বোচ্চ ২০টি ডিভাইসে শেয়ার করতে দেয় [helpnetsecurity](https://www.helpnetsecurity.com/2026/06/19/android-developer-verification-rollout-markets/) | এখনই প্যাকেজ নাম রেজিস্টার করো |
| অন-ডিভাইস ML | LiteRT ও ML Kit | QR এখনই, বাংলা ক্লাসিফায়ার মাস ৪ |

**Android মডিউল রায়:** 01 মনিটরিং **আংশিক** (অন্য প্রসেস দেখা যায় না) · 02 অ্যালার্ম **সম্ভব** (full-screen intent নয়) · 03 প্রাইভেসি **আংশিক** (পারমিশন অডিট হয়, লাইভ ব্যবহার দেখা যায় না) · 04 অনুপ্রবেশ **প্রায় সম্ভব নয়** (তবে নতুন Device Admin/Accessibility যুক্ত হলে সতর্কতা দেওয়া যায়) · 05 মালওয়্যার **আংশিক-ভালো** (হ্যাশ + সার্ট + IOC + পারমিশন হিউরিস্টিক; কোয়ারেন্টাইন নয়, ACTION_DELETE দিয়ে আনইনস্টল স্ক্রিনে পাঠানো) · 06 NIDS **ফোনে Zeek/Suricata সম্ভব নয়** · 07 অ্যাকাউন্ট **আংশিক** · 08 USB **আংশিক** (ADB_ENABLED) · 09 আচরণ **আংশিক** · 10 র‍্যানসমওয়্যার **সীমিত** (scoped storage) · 11 ওয়েব **আংশিক** · 12 কনফিগ **সম্ভব** (SECURITY_PATCH, isDeviceSecure, DEVELOPMENT_SETTINGS_ENABLED) · 13 AI **পরে** · 14 ফরেনসিক **আংশিক** (নিজের লগ) · 15 কমান্ড সেন্টার **পরে** (ফোনে রিমোট আইসোলেশন সম্ভব নয়)।

### ৩.২ Windows

| বিষয় | যাচাইকৃত তথ্য | রায় |
|---|---|---|
| কার্নেল ড্রাইভার | Windows Resiliency Initiative-এর লক্ষ্য ভেন্ডরদের "run outside the Windows kernel" করানো (David Weston, ২৬ জুন ২০২৫)। নতুন endpoint security platform-এর প্রিভিউ জুলাই ২০২৫ থেকে, শুধু MVI পার্টনারদের জন্য | **বাস্তবসম্মত নয়**। পুরোটা ইউজার-মোডে করো |
| Sysmon | Windows 11-এ বিল্ট-ইন অপশনাল ফিচার; "disabled by default and must be explicitly enabled" [windows](https://blogs.windows.com/windows-insider/2026/02/17/releasing-windows-11-builds-26100-7918-and-26200-7918-to-the-release-preview-channel/) | বান্ডল কোরো না। "Advanced মোড"-এ চালু করার গাইড দাও |
| ETW | TraceEvent (C#) / krabsetw দিয়ে পড়া যায়; kernel session-এ অ্যাডমিন লাগে | মাস ২ |
| Event Log | 4624, 4625, 4720, 4732, 4740, 7045, 4698 (অডিট পলিসি লাগে), Defender 1116/1117 | **সম্ভব**। LocalSystem সার্ভিস লাগবে |
| Defender | WMI MSFT_MpComputerStatus; SecurityCenter2 | **সম্ভব** |
| Security Center-এ AV রেজিস্ট্রেশন | MVI সম্পর্ক লাগে | **সম্ভব নয়**। অ্যাপটি "কম্প্যানিয়ন" হবে |
| Npcap | npcap.com অনুযায়ী ফ্রি সংস্করণ সর্বোচ্চ ৫টি সিস্টেমে চলে (শুধু Nmap/Wireshark/Defender for Identity-এর সাথে ব্যবহার হলে সীমা নেই), redistribute করা যায় না। OEM লাইসেন্স $৩৯,৯৮০ বা প্রতি ৩ মাসে $৬,৯৮০ | Zeek/Suricata বান্ডল **সম্ভব নয়**। GetExtendedTcpTable + IP রেপুটেশন ব্যবহার করো |
| UI | — | **WinUI 3** (নেটিভ Fluent 2) অথবা সহজ পথ **WPF + WPF-UI**। Electron ভারী |

**আর্কিটেকচার:** .NET 8 Worker Service (LocalSystem) ↔ ACL-সুরক্ষিত Named Pipe ↔ ইউজার UI + ট্রে। লোকাল SQLite, কী DPAPI দিয়ে সুরক্ষিত।

**Windows মডিউল রায়:** 01 **সম্ভব** (Win32_Process) · 02 **সম্ভব** (AppNotification) · 03 **আংশিক** (CapabilityAccessManager ConsentStore টাইমস্ট্যাম্প, অনথিভুক্ত) · 04 **সম্ভব-ভালো** (4625 থ্রেশহোল্ড, RDP চালু কি না) · 05 **আংশিক** (SHA-256 + WinVerifyTrust + পরে YARA-X + Start-MpScan) · 06 **আংশিক** (সংযোগ-প্রসেস ম্যাপ, Firewall লগ, ARP টেবিলে গেটওয়ে MAC পরিবর্তন) · 07 **সম্ভব** · 08 **সতর্কতা সম্ভব**, ব্লকিং পরে · 09 **আংশিক** (4104, ETW-এ LOLBAS রুল) · 10 **আংশিক** (canary + Controlled Folder Access গাইড) · 11 **আংশিক** · 12 **সম্ভব** (WUA, BitLocker, INetFwPolicy2) · 14 **সম্ভব** · 13/15 **পরে**।

### ৩.৩ থ্রেট ইন্টেল ও AI

| সোর্স | শর্ত | সুপারিশ |
|---|---|---|
| VirusTotal Public API | দিনে ৫০০, মিনিটে ৪টি রিকোয়েস্ট। "must not be used in commercial products or services" [virustotal](https://docs.virustotal.com/reference/public-vs-premium-api) | শুধু ব্যবহারকারীর নিজের key দিয়ে অপশনাল ফিচার |
| Google Safe Browsing | ফ্রি, "non-commercial use only"। সতর্কবার্তায় "suspected" জাতীয় শব্দ + attribution লাগে। বাণিজ্যিক হলে Web Risk [google](https://developers.google.com/safe-browsing/reference) [google](https://console.cloud.google.com/marketplace/product/google/webrisk.googleapis.com) [alphasec](https://alphasec.io/safe-browsing-with-google-cloud-web-risk/) [google](https://developers.google.com/safe-browsing/reference/Appropriate.Usage) [google](https://developers.google.com/safe-browsing/v4/usage-limits?authuser=5) [google](https://developers.google.com/safe-browsing/v4/usage-limits) | MVP-তে Update API (লোকাল হ্যাশ-প্রিফিক্স) |
| abuse.ch URLhaus/MalwareBazaar/ThreatFox | ফ্রি ফিড | অফলাইন ক্যাশ |
| HIBP Pwned Passwords | ফ্রি, key লাগে না, k-anonymity। ইমেইল সার্চে পেইড key [haveibeenpwned](https://haveibeenpwned.com/API/v3) [haveibeenpwned](https://haveibeenpwned.com/NIST) [packagist](https://packagist.org/packages/elliotjreed/haveibeenpwned) [haveibeenpwned](https://support.haveibeenpwned.com/hc/en-au/articles/15316377846671-I-wish-to-use-the-Pwned-Passwords-API-How-can-I-get-started) [tech-insider](https://tech-insider.org/have-i-been-pwned-breach-monitoring-setup-2026/) [haveibeenpwned](https://support.haveibeenpwned.com/hc/en-au/articles/13262081649935-What-services-do-you-offer-and-how-are-they-priced) | MVP |
| ClamAV/YARA-X | ওপেন-সোর্স | মাস ২ |
| LLM API | ইভেন্টে PII থাকতে পারে | মাস ৬, অপ্ট-ইন, PII মুছে পাঠাও। AI কখনো "নিশ্চিত আক্রমণ" বলবে না |

---

## ৪. ডিজাইন সিস্টেম ও অ্যানিমেশন

**মূলনীতি:** ভয় নয়, আস্থা। স্কেয়ারওয়্যার বা লাল ফ্ল্যাশিং ব্যবহার করবে না। স্ক্রিনে একটাই প্রধান স্ট্যাটাস আর একটাই প্রধান বোতাম থাকবে। প্রতিটি সতর্কতায় থাকবে: কী হয়েছে → কেন গুরুত্বপূর্ণ → কী করবেন। ভাষায় "সম্ভাব্য/সন্দেহজনক" ব্যবহার করো। [google](https://developers.google.com/safe-browsing/reference/Appropriate.Usage) অ্যানিমেশন শুধু অবস্থা বা পরিবর্তন বোঝানোর জন্য।

| টোকেন | Light | Dark |
|---|---|---|
| Primary "Aegis Teal" | `#0F766E` | `#5EEAD4` |
| Secondary "Night Navy" | `#1E3A5F` | `#93C5FD` |
| Background / Surface | `#F8FAFC` / `#FFFFFF` | `#0B1220` / `#131C2E` |
| টেক্সট | `#0F172A` | `#E2E8F0` |
| Excellent ৯০–১০০ | `#15803D` | `#4ADE80` |
| Good ৭৫–৮৯ | `#0E7490` | `#67E8F9` |
| Needs Attention ৫০–৭৪ | `#B45309` | `#FBBF24` |
| High Risk ২৫–৪৯ | `#C2410C` | `#FB923C` |
| Critical ০–২৪ (স্থির, ফ্ল্যাশ নয়) | `#B91C1C` | `#F87171` |

প্রতিটি রঙ জোড়া WebAIM-এ যাচাই করো, সাধারণ টেক্সটে অন্তত ৪.৫:১ (WCAG AA) লাগবে। রঙের সাথে আইকন (✓ ! ✕) ও লেখাও দাও।

**টাইপোগ্রাফি:** UI-তে Hind Siliguri। কনজাংক্ট সাপোর্টের জন্য বিকল্প Noto Sans Bengali, শিরোনামে Anek Bangla। এগুলো Google Fonts-এ OFL লাইসেন্সে পাওয়া যায়। ইংরেজির জন্য Inter, অথবা প্ল্যাটফর্ম ডিফল্ট (Roboto / Segoe UI Variable)। স্কেল (sp): 36/24/18/16/14। বাংলায় লাইন-হাইট ~১.৫× রাখো। font scale ২০০% পর্যন্ত লেআউট ভাঙা চলবে না।

| স্ক্রিন | অ্যানিমেশন | ইমপ্লিমেন্টেশন |
|---|---|---|
| হোম "শ্বাস নেওয়া শিল্ড" | ৪ সেকেন্ডে ১.০→১.০৩ স্কেল, শুধু স্ক্রিন দেখা গেলে | Compose `rememberInfiniteTransition`; WinUI Composition KeyFrame |
| স্কোর গেজ | ~৮০০ms-এ arc ভরে ওঠা, সংখ্যা গুনে ওঠা | `Animatable` + `drawArc` + `spring(0.8f)` |
| স্ক্যান "রাডার" | ঘুরন্ত sweep, অ্যাপ আইকন একে একে ✓ হওয়া | Compose Canvas |
| সমস্যার কার্ড | fade + slide; সমাধানে ✓ হয়ে সরে যায় | `AnimatedVisibility` |
| Fix all | স্কোর বেড়ে ওঠা + হ্যাপটিক | `HapticFeedback` |
| অনবোর্ডিং | ৩ পেজ, shared শিল্ড | `HorizontalPager` + `SharedTransitionLayout` |

**Lottie বনাম Rive:** Lottie সবচেয়ে প্রচলিত। Rive-এর state machine ইন্টারঅ্যাকটিভ শিল্ডে ভালো, কিন্তু Windows-এ এর সাপোর্ট সীমিত। পরামর্শ: শিল্ড, গেজ আর রাডার নিজে Canvas/Composition দিয়ে আঁকো। এতে সাইজ ও ব্যাটারি খরচ কম থাকে আর দুই প্ল্যাটফর্মে একই চেহারা আসে। শুধু অনবোর্ডিং-এ ১–২টি Lottie ব্যবহার করো। প্রতিটি LottieFiles অ্যাসেটের লাইসেন্স আলাদাভাবে পড়ে নাও।

**অ্যাক্সেসিবিলিটি/ব্যাটারি:** ANIMATOR_DURATION_SCALE == 0 হলে, বা Windows-এ `UISettings.AnimationsEnabled` false হলে, লুপ বন্ধ রাখো। TalkBack/Narrator-এর জন্য লেবেল দাও, যেমন "নিরাপত্তা স্কোর ৮৭, ভালো"।

**অনবোর্ডিং/সম্মতি (Play prominent disclosure):** ধাপগুলো হবে: স্বাগতম ("মেসেজ, ছবি, কল আমরা দেখি না") → ভাষা ও সহজ মোড → কী ডেটা, কেন আর কোথায় যায় ("সম্মত"/"না" সমান গুরুত্বে) → প্রেক্ষাপটে ঐচ্ছিক পারমিশন → প্রথম স্ক্যান।

**এক পরিচয়:** একটি `design-tokens.json` রাখো (রঙ, স্পেসিং ৪/৮/১২/১৬/২৪, রেডিয়াস ১২/২০, মোশন ১৫০/৩০০/৮০০ms)। সেখান থেকে Kotlin আর XAML ResourceDictionary জেনারেট করো। Android-এ Material 3, Windows-এ Fluent 2 (Mica)। শিল্ড, গেজ, রঙ আর ফন্ট দুই জায়গায় এক থাকবে।

---

## ৫. ৩০ দিনের প্ল্যান

**অনুমান:** ৩ জন। **A** = Android (Kotlin/Compose/Room+SQLCipher/WorkManager), **W** = Windows (.NET 8/WinUI 3), **D** = ডিজাইন/বাংলা/থ্রেট-ডেটা/QA/রিলিজ। ৩০ দিনে ব্যাকএন্ড থাকবে না, শুধু একটি সাইন করা স্ট্যাটিক থ্রেট-ফিড JSON। Play-এর নিয়মে ১৩ নভেম্বর ২০২৩-এর পরে খোলা পার্সোনাল অ্যাকাউন্টে "at least 12 testers who have been opted in continuously for at least 14 days" লাগে। তাই দিন ১৬-এ ক্লোজড টেস্ট শুরু করতে হবে। ১৬–২০ জন টেস্টার রাখো। [vmobify](https://vmobify.com/blog/google-play-closed-testing-requirement)

| দিন | Android (A) | Windows (W) | D (ডিজাইন/QA) |
|---|---|---|---|
| ১ | প্রজেক্ট সেটআপ, targetSdk 36 | Worker Service + UI সলিউশন | রিপো, CI, STRIDE থ্রেট মডেল |
| ২ | মডিউল কাঠামো | Named Pipe + SQLite | টোকেন, wireframe |
| ৩ | অনবোর্ডিং + সম্মতি | অনবোর্ডিং, সার্ভিস ইনস্টলার | বাংলা কপি, প্রাইভেসি পলিসি খসড়া |
| ৪ | অ্যাপ ইনভেন্টরি, ইনস্টলার সোর্স, সার্ট হ্যাশ | Defender/SecurityCenter2/Firewall | অফিসিয়াল MFS অ্যাপের সার্ট হ্যাশ সংগ্রহ |
| ৫ | বিপজ্জনক ক্ষমতা অডিট | Update, BitLocker, UAC, Secure Boot | Echap IOC ইমপোর্ট |
| ৬ | রিস্ক ইঞ্জিন (রুল → স্কোর) | স্টার্টআপ/টাস্ক/সার্ভিস অডিট | প্রথম ৩০টি রুল |
| ৭ | **বাফার** + টেস্ট | **বাফার** + টেস্ট | সপ্তাহ ১ রিভিউ |
| ৮ | ভুয়া MFS ডিটেক্টর | 4625/4720/4732/4740 সতর্কতা | নিরীহ ডামি "bKash" অ্যাপ |
| ৯ | নতুন ইনস্টল ডিটেকশন | 7045/4698/Defender 1116 | বাংলা অ্যালার্ট টেক্সট |
| ১০ | কনফিগ চেক + রুট হিউরিস্টিক | প্রসেস + SHA-256 + সাইনার | URLhaus/MalwareBazaar সাইন করা ফিড |
| ১১ | নোটিফিকেশন চ্যানেল | টোস্ট + ট্রে | প্রায়োরিটি ম্যাট্রিক্স |
| ১২ | হ্যাশ-চেইনড লোকাল লগ | একই লগ + JSON এক্সপোর্ট | ইভেন্ট স্কিমা |
| ১৩ | Play অ্যাকাউন্ট/প্যাকেজ রেজিস্ট্রেশন | কোড সাইনিং অর্ডার | Data safety, ডিক্লারেশন টেক্সট |
| ১৪ | **বাফার** | **বাফার** | টেস্টার তালিকা |
| ১৫ | শিল্ড + গেজ | শিল্ড + গেজ | মোশন স্পেক |
| ১৬ | **ক্লোজড টেস্টে AAB আপলোড** | বিটা ইনস্টলার | **১৪ দিনের ঘড়ি শুরু** |
| ১৭ | স্ক্যাম লিংক চেকার | লিংক চেকার | ৫০+ টেস্ট লিংক |
| ১৮ | QR স্ক্যানার | USB/HID সতর্কতা | QR টেস্ট কার্ড |
| ১৯ | বাংলা মেসেজ চেকার | Ransomware canary | স্ক্যাম কিওয়ার্ড তালিকা |
| ২০ | Fix all | Fix all (CFA, Firewall) | ১০টি মাইক্রো-লেসন |
| ২১ | **বাফার** | **বাফার** | বিটা ফিডব্যাক |
| ২২ | HIBP চেক | HIBP চেক | সহজ মোড |
| ২৩ | TalkBack, font 200%, reduce motion | Narrator, হাই কনট্রাস্ট | a11y রিপোর্ট |
| ২৪ | ডামি ঝুঁকিপূর্ণ APK টেস্ট | EICAR, AMTSO পেজ, 4625 সিমুলেশন | টেস্ট রিপোর্ট |
| ২৫ | ব্যাটারি প্রোফাইল, ৫টি ফোন (Android 10–16) | idle CPU <১% | পারফরম্যান্স নোট |
| ২৬ | প্রাইভেসি/নেটওয়ার্ক রিভিউ | সার্ভিস হার্ডেনিং | প্রাইভেসি পলিসি লাইভ |
| ২৭ | স্টোর লিস্টিং, QUERY_ALL_PACKAGES ডিক্লারেশন | সাইন + টাইমস্ট্যাম্প | ডেমো ভিডিও |
| ২৮ | বাগ ফিক্স | GitHub Release + SHA-256 | বাংলা ইউজার গাইড |
| ২৯ | **বাফার** | **বাফার** | ব্যাকলগ |
| ৩০ | প্রোডাকশন অ্যাক্সেসের আবেদন | **Windows v1.0 রিলিজ** | লঞ্চ |

**একা (solo) হলে:** প্রস্তাবিত পথ হলো ৩০ দিনে শুধু Android, Windows মাস ২-এ। বিকল্প হিসেবে দুই প্ল্যাটফর্মই করা যায়, তবে স্কোপ অর্ধেক রেখে: Android-এ অ্যাপ অডিট, ভুয়া MFS, কনফিগ আর লিংক চেকার; Windows-এ Defender, লগইন আর স্টার্টআপ। **২ জন হলে:** A ও W, আর D-এর কাজ দুজনে ভাগ করে নেবে।

**ঝুঁকি:** ডিক্লারেশন রিজেক্ট হতে পারে (লিস্টিং-এ "সিকিউরিটি স্ক্যানার" স্পষ্ট লেখো, ডেমো ভিডিও দাও)। টেস্টার ঝরে পড়তে পারে (১৬–২০ জন রাখো)। ফলস পজিটিভ হতে পারে ("সম্ভাব্য" ভাষা, "এটা আমি চিনি" বোতাম, কখনো অটো-আনইনস্টল নয়)। সাইনিং-এ দেরি হতে পারে (দিন ১৩-এ অর্ডার দাও)। SmartScreen সতর্কতা আসবে (একই আইডেন্টিটি দিয়ে রেপুটেশন গড়ো)। [microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) ফিড পয়জনিং হতে পারে (Ed25519 সাইন + পিন করা কী)।

---

## ৬. মাস ২–৬ রোডম্যাপ

| মাস | Android | Windows | ব্যাকএন্ড |
|---|---|---|---|
| ২ | ট্র্যাকার শনাক্তকরণ, Wi-Fi চেক | ETW প্রসেস ট্রি/নেটওয়ার্ক, YARA-X, Sysmon Advanced মোড | — |
| ৩ | VpnService DNS ফিল্টার, SIM সতর্কতা | LOLBAS/Sigma রুল, 4104, এক্সটেনশন অডিট | অপ্ট-ইন FastAPI + PostgreSQL, হার্টবিট |
| ৪ | বাংলা স্ক্যাম LiteRT মডেল | ARP সতর্কতা, পোর্ট স্ক্যান, রোলব্যাকসহ আইসোলেশন | React ড্যাশবোর্ড + WebSocket |
| ৫ | PDF ফরেনসিক, স্ন্যাপশট | ফরেনসিক টাইমলাইন, AMSI (পরীক্ষামূলক) | Celery, RBAC |
| ৬ | অপ্ট-ইন AI ব্যাখ্যা, সম্মতিভিত্তিক পরিবার মোড | কোরিলেশন, থ্রেট হান্টিং | পলিসি, অডিট লগ |

পরিবার মোড স্টকারওয়্যার থেকে এক ধাপ দূরে। তাই মনিটর করা ডিভাইসে স্থায়ী নোটিফিকেশন থাকবে আর যেকোনো সময় বন্ধ করার সুযোগ থাকবে।

---

## ৭. খরচ, আইন, বিশ্বাস

| আইটেম | USD | BDT (≈১২২ টাকা/$) |
|---|---|---|
| Play ডেভেলপার অ্যাকাউন্ট | $২৫ একবার | ~৩,০৫০ |
| Certum Open Source Code Signing (Cloud; অফিসিয়াল শপ shop.certum.eu / certum.store) | $৫৮ / €৪৯ | ~৭,১০০ |
| বিকল্প SSL.com IV (ক্লোজড-সোর্স) | $১২৯/বছর + YubiKey $৩৭৯ বা eSigner [ssl](https://www.ssl.com/products/software-integrity/code-signing/iv/) [onesign](https://onesign.sg/blog/industry-news/code-signing-certificate-prices-2026) | ~১৫,৭০০+ |
| Azure Artifact Signing | $৯.৯৯/মাস | ব্যক্তি শুধু USA/Canada, **প্রযোজ্য নয়** [microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) |
| SignPath Foundation | ফ্রি (যোগ্য OSS) [microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) | ০ |
| ডোমেইন (অনুমান) | ~$১০–১৫ | ~১,২০০–১,৮০০ |
| VPS মাস ৩+ (অনুমান) | ~$৫–১০/মাস | — |
| থ্রেট API | $০ (শর্তসাপেক্ষে) | ০ |

**কোড সাইনিং:** Microsoft Learn অনুযায়ী CA/B Forum-এর নিয়মে প্রাইভেট কী HSM/টোকেনে রাখতে হয়। [microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) একই সূত্রে বলা আছে "EV certificates no longer bypass SmartScreen"। তাই EV কেনার দরকার নেই। [microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation) প্রথম দিকে "Windows protected your PC" বার্তা আসা স্বাভাবিক। Certum OSS-এর যোগ্যতা (শুধু ব্যক্তি, অ-বাণিজ্যিক ওপেন-সোর্স) রিসেলারদের তথ্য থেকে নেওয়া, কেনার আগে যাচাই করো। [sslcertshop](https://sslcertshop.com/certum-open-source-code-signing) [my-ssl](https://my-ssl.com/learn/open-source-code-signing-certificate)

**বাংলাদেশের আইন (আইনজীবীর সাথে যাচাই করো):**
- **সাইবার নিরাপত্তা অধ্যাদেশ ২০২৫:** ২১ মে ২০২৫-এ জারি, ২০২৩-এর আইন রহিত। [Wikipedia](https://en.wikipedia.org/wiki/National_Cyber_Security_Council_%28Bangladesh%29) [Wikipedia](https://en.wikipedia.org/wiki/Cyber_Security_Act,_2023) ইন্টারনেট অ্যাক্সেস নাগরিক অধিকার হিসেবে স্বীকৃত। [tbsnews](https://www.tbsnews.net/bangladesh/govt-approves-cyber-security-ordinance-2025-repeals-9-sections-previous-law-1135181) [prothomalo](https://en.prothomalo.com/bangladesh/government/5gj5obvmuw) জাতীয় সাইবার নিরাপত্তা এজেন্সি/কাউন্সিল, CII সুরক্ষা আর হ্যাকিং অপরাধের বিধান আছে। [researchgate](https://www.researchgate.net/publication/398270759_The_Cyber_Security_Ordinance_2025_An_Unofficial_English_Translation_1) [mondaq](https://www.mondaq.com/new-technology/1659100/cyber-security-ordinance-2025-implications-for-businesses-in-bangladesh) তোমার "consent-only" নিয়ম আইনগতভাবেও জরুরি। লিখিত অনুমতি ছাড়া পেনটেস্ট নয়।
- **ব্যক্তিগত উপাত্ত সুরক্ষা:** অধ্যাদেশ নং ৬১/২০২৫ গেজেট হয় ৬ নভেম্বর ২০২৫-এ, সংশোধনী গেজেট ৫ ফেব্রুয়ারি ২০২৬-এ। [tbsnews](https://www.tbsnews.net/thoughts/personal-data-protection-ordinance-law-protects-you-everyone-except-state-1416106) [anuragverma](https://anuragverma.co/worldwatch/bangladesh/data-privacy) সেকেন্ডারি সূত্র অনুযায়ী সংসদ ৯ এপ্রিল ২০২৬-এ বিল পাস করে আইনে রূপ দিয়েছে। [semanticscholar](https://pdfs.semanticscholar.org/f4fe/9049104e124d7f5a8a7f56d4fae089a12ee8.pdf) [nhimg](https://nhimg.org/south-and-southeast-asia-emerging-data-laws-guide) মূল কপি থেকে যাচাই করো। মূল নীতি: স্পষ্ট সম্মতি, ব্যবহারকারী তথ্যের মালিক, অ্যাক্সেস/সংশোধন/মুছে ফেলার অধিকার, সংবেদনশীল ডেটা স্থানান্তরে কড়াকড়ি। [thedailystar](https://www.thedailystar.net/tech-startup/news/bangladeshs-personal-data-protection-ordinance-2025-key-takeaways-4015401) [thedailystar](https://www.thedailystar.net/news/data-frontiers-where-does-bangladesh-fit-the-global-privacy-debate-4085556) [anuragverma](https://anuragverma.co/worldwatch/bangladesh/data-privacy) কিছু ধারার জন্য ১৮ মাস সময় দেওয়া হয়েছিল (≈ মে ২০২৭)। [thedailystar](https://www.thedailystar.net/tech-startup/news/bangladeshs-personal-data-protection-ordinance-2025-key-takeaways-4015401) [bd-scl](https://bd-scl.com/insights/personal-data-protection-ordinance-2025-compliance.html) লোকাল-ফার্স্ট ডিজাইনই সবচেয়ে বড় সুরক্ষা।
- **GDPR (বিদেশি ব্যবহারকারী থাকলে):** আইনি ভিত্তি, ডেটা মিনিমাইজেশন, ব্যবহারকারীর অধিকার, প্রসেসর তালিকা, ৭২ ঘণ্টায় লঙ্ঘন নোটিফিকেশন।
- **প্রাইভেসি পলিসিতে থাকবে:** কী পড়া হয়, ডিভাইসে কী প্রক্রিয়া হয়, কী বাইরে যায় (লিংক যাচাই), কার কাছে যায় (Google, abuse.ch), ধারণকাল আর যোগাযোগ। এটি Data safety ফর্মের সাথে হুবহু মিলতে হবে।

**বিশ্বাস ও পোর্টফোলিও:** GPLv3/Apache 2.0 লাইসেন্সে ওপেন-সোর্স করো। "এই অ্যাপ কী দেখে না" নামে একটি পাতা রাখো। SHA-256 প্রকাশ করো, শিক্ষক বা কমিউনিটিকে দিয়ে কোড রিভিউ করাও, আর Exodus রিপোর্টে ট্র্যাকার শূন্য দেখাও। AV-TEST/AV-Comparatives কয়েক বছর পরের বিষয়। আলাদা হতে হলে বলো: "SikkahBot-এর চারটি কৌশলের প্রতিটির সংকেত আমার নন-রুট অ্যাপ ধরে।" সাথে প্ল্যাটফর্ম সীমাবদ্ধতা নিয়ে টেকনিক্যাল ব্লগ লেখো, OWASP MASVS-ভিত্তিক স্ব-পেনটেস্ট রিপোর্ট রাখো, হ্যাকাথনে অংশ নাও, আর Echap-এ দায়িত্বশীলভাবে IOC অবদান রাখো।

---

## ৮. উৎস ও সতর্কতা

- **অফিসিয়াল:** Play Console Help (QUERY_ALL_PACKAGES, SMS/Call Log, Accessibility, VpnService, ক্লোজড টেস্টিং, টার্গেট API), Android Developers (AppOpsManager, default handlers), Microsoft Learn (কোড সাইনিং, SmartScreen), Windows Insider ও Windows Experience ব্লগ, VirusTotal, Google Safe Browsing ও HIBP ডকুমেন্টেশন, npcap.com, Google Security ব্লগ।
- **সংবাদ/গবেষণা:** Android Authority, Help Net Security, BleepingComputer, Cyble-এর SikkahBot বিশ্লেষণ (Cyber Express/GBHackers), TBS (Dismislab), The Daily Star, Prothom Alo।
- **অনিশ্চিত:** PDP "আইন ২০২৬" (সেকেন্ডারি সূত্র), Certum OSS যোগ্যতা, Android 17-এর Accessibility বিধিনিষেধ (শুধু Canary বিল্ড), VPS/ডোমেইন খরচ (অনুমান)। Play নীতি আর সাইনিং-এর দাম বদলায়, রিলিজের আগে আবার দেখে নাও।