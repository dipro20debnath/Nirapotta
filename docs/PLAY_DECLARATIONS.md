# Google Play: App content-এর উত্তর (দিন ১৩)

Play Console → **Policy and programs → App content**-এর ফর্মগুলোর জন্য প্রস্তুত উত্তর। ইংরেজি অংশ সরাসরি কপি করা যায়। প্রতিটা উত্তর অ্যাপ এখন যা করে তার সাথে মেলে (০.১, ইন্টারনেট পারমিশন নেই)। দিন ২৭-এ আবার মিলিয়ে দেখা হয়েছে: লিংক, মেসেজ আর QR যাচাইও ফোনের ভেতরেই হয়, লিংক খোলা হয় না, manifest-এ এখনো INTERNET নেই; তাই Data safety-র উত্তর বদলায়নি।

শেষ যাচাই: ২১ নভেম্বর ২০২৬। Play-এর ফর্ম মাঝে মাঝে বদলায়; জমা দেওয়ার দিন প্রশ্নগুলো মিলিয়ে নিও।

## Privacy policy

URL: `https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/PRIVACY_POLICY.md` (দুই অ্যাপের ভেতরেও এই লিংক আছে)। পলিসিতে যোগাযোগের ইমেইল আছে (diprodebnath200@gmail.com); Play Console-এর "Contact details"-এও একই ঠিকানা দিও।

## Data safety

Google-এর সংজ্ঞায় শুধু ফোনের ভেতরে প্রক্রিয়া হওয়া, বাইরে না যাওয়া ডেটা "collected" নয়। Nirapotta (Android ০.১) কিছুই বাইরে পাঠায় না (ইন্টারনেট পারমিশনই নেই), কোনো SDK বা অ্যানালিটিক্সও নেই। তাই:

| প্রশ্ন | উত্তর |
|---|---|
| Does your app collect or share any of the required user data types? | **No** |
| Is all of the user data collected by your app encrypted in transit? | (প্রযোজ্য নয়, কারণ কিছু সংগ্রহ হয় না) |
| Do you provide a way for users to request that their data is deleted? | (প্রযোজ্য নয়) ফোনের ডেটা অ্যাপ মুছলেই মুছে যায় |

বিস্তারিত ব্যাখ্যা চাইলে (ফর্মে নোট রাখার জায়গা থাকলে):

> Nirapotta reads the list of installed apps, their signing certificates and granted capabilities, and a few device settings, only on the device, to detect fake banking apps and stalkerware. Nothing is transmitted off the device: the app has no INTERNET permission and contains no third-party SDKs. If the user turns on the optional camera and microphone watch, the times of use and the likely app are kept on the device for 7 days. Exported logs are written only to a location the user picks.

## Permissions declaration: QUERY_ALL_PACKAGES

Play-এর নিয়মে "antivirus apps" অনুমোদিত কাজের তালিকায় আছে, শর্ত হলো অ্যাপের মূল কাজই ইনস্টল করা অ্যাপ যাচাই করা। ফর্মে লিখিত কারণ চায়; তৃতীয় পক্ষের গাইড বলে কখনো ছোট ভিডিওও চায়, আর রিভিউতে কয়েক সপ্তাহ লাগতে পারে।

**ভিডিও (দিন ২৭):** GitHub → Actions → **Android** → **Run workflow** চালালে "demo" job রিলিজ বিল্ড থেকে দুটো ভিডিও বানায় (Pixel 6-এর মাপের এমুলেটর, Android 14, প্রতি ভাষা আলাদা এমুলেটরে), artifact **Nirapotta-demo-video-en** (`Nirapotta-demo-en.mp4`, রিভিউয়ারদের জন্য এটাই) আর **Nirapotta-demo-video-bn** (`Nirapotta-demo-bn.mp4`)। তৈরি আছে: Android রান ৫৮-এ দুটোই (GitHub রাখবে ১৯ ফেব্রুয়ারি ২০২৭ পর্যন্ত; তার আগে নামিয়ে রাখো)। এমুলেটরের সীমা: অ্যানিমেশন বন্ধ রেখে রেকর্ড (চালু রাখলে CI-র এমুলেটর রেকর্ডের চাপে আটকে যেত), তাই পর্দা বদল হঠাৎ; চাইলে নিজের ফোনে Android-এর Screen record দিয়ে একই ধাপে আরও মসৃণ ভিডিও করা যায়। ভিডিওতে: অ্যাপ খোলা → সম্মতির পাতা → "Scan now" → ডামি "bKash (Nirapotta test)"-কে সম্ভাব্য ভুয়া বলা → তার উৎস (Play-এর বাইরে) আর সাইনিং সার্টিফিকেট → একটা নকল bKash লিংক (`bkash-bonus.example`) "খুলবেন না"। সবই নিরীহ টেস্ট অ্যাপ আর সংরক্ষিত `.example` ঠিকানা, কারো আসল তথ্য নেই। ফর্ম সাধারণত YouTube বা Drive-এর লিংক চায়: ভিডিওটা YouTube-এ **Unlisted** করে তুলে লিংক দাও (তোমার কাজ)। স্ক্রিপ্ট: `tools/android_demo.py`।

Core feature: **Antivirus / security: scanning installed apps for malware and fraud**

> Nirapotta is a security app for users in Bangladesh. Its core feature is scanning every installed app to detect (1) fake mobile-money and banking apps that imitate bKash, Nagad, Rocket and banks, by comparing app names, package names, installer source and signing certificates with the genuine apps; (2) known stalkerware, by matching package names and certificate fingerprints against the public Echap indicator list; and (3) apps holding dangerous capabilities (Accessibility, device admin, notification access, SMS, overlay) that scammers use to steal PINs and one-time passwords. A fake app can have any package name, so the scan must see all installed apps; a fixed <queries> list cannot find them. The scan runs only after the user's explicit consent, all processing happens on the device, and the app list is never transmitted (the app has no INTERNET permission).

## REQUEST_DELETE_PACKAGES (সিদ্ধান্ত ০৪১)

"আনইনস্টল করুন" বোতাম শুধু Android-এর নিজের আনইনস্টল প্রশ্ন খোলে; Android 9+-এ এই সাধারণ পারমিশন ছাড়া সেটা আসে না। এর জন্য Play-তে আলাদা ঘোষণা ফর্ম আছে বলে খুঁজে পাইনি (REQUEST_INSTALL_PACKAGES-এর আছে)। জমা দেওয়ার সময় Play Console কিছু চাইলে:

> Nirapotta shows an "Uninstall" button on apps it flags as fake banking apps, stalkerware or apps abusing dangerous capabilities. The button only opens Android's own uninstall confirmation (Intent.ACTION_DELETE); the app never removes anything by itself, and the user confirms every time.

## Foreground service: specialUse (সিদ্ধান্ত ০৪৪)

Play Console → App content → **Foreground service permissions**। `specialUse` ধরন হাতে রিভিউ হয়, আর ফর্ম ভিডিওর লিংক চাইতে পারে (অ্যাপে পাহারা চালু করা → ক্যামেরা অ্যাপ খোলা → পপ-আপ → "পাহারা বন্ধ করুন"; নিজের ফোনের Screen record-এই হবে)। Play না মানলে কী করব, DECISIONS ০৪৪-এ।

> Type: Special use. The user can turn on "Camera and microphone watch" (off by default). While it is on, Nirapotta tells the user at once when any app starts using the camera or microphone. Android delivers CameraManager.AvailabilityCallback and AudioManager.AudioRecordingCallback only to a running process, so the watch must keep running while the user is in other apps; a deferred or periodic job would miss the use or report it too late, which defeats a security warning. No other foreground service type describes this: the app does not itself use the camera, microphone or location, and has no permission to. The service is started by the user's switch, shows a lasting notification with a "Turn off" button, does no work until Android reports a use, and stops at once when turned off.

## PACKAGE_USAGE_STATS / Usage Access (সিদ্ধান্ত ০৪৪, ০৪৫)

ব্যবহারকারী নিজে Settings থেকে দেন; তার আগে অ্যাপ পুরো কারণ লেখে (prominent disclosure)। এই পারমিশনের জন্য Play-র আলাদা ফর্ম আছে কি না খুঁজে নিশ্চিত হতে পারিনি; Console চাইলে:

> Optional. Used for two features. (1) The camera and microphone watch: only at the moment a use begins, to name the app that was on the screen or running a foreground service ("Probably X"). (2) A page the user opens that lists how much internet data each app used, read from NetworkStatsManager while that page is on the screen. Usage history is not stored, not used for anything else and never leaves the device (the app has no INTERNET permission). The app explains this on screen before it opens the system's Usage Access settings, and the watch works without it.

## অন্য ফর্ম

| ফর্ম | উত্তর | কেন |
|---|---|---|
| Ads | **No, my app does not contain ads** | কোনো বিজ্ঞাপন SDK নেই |
| App access | **All functionality is available without special access** | কোনো লগইন নেই |
| Content rating (IARC) | Category: **Utility, productivity, communication, or other**; সহিংসতা, যৌনতা, জুয়া, ব্যবহারকারীর মধ্যে যোগাযোগ, অবস্থান শেয়ার: সব **No** | প্রত্যাশিত রেটিং: সবার জন্য (Everyone / 3+) |
| Target audience | **18 and over** (প্রথম সংস্করণে) | ১৮-র নিচে বেছে নিলে Families নীতির বাড়তি শর্ত আসে; পলিসিও বলে অ্যাপ শিশুদের জন্য নয় |
| News app | **No** | |
| COVID-19 / health | **No** | |
| Financial features | **My app doesn't provide any financial features** | টাকা লেনদেন করে না, শুধু ভুয়া অ্যাপ চেনায় |
| Government app | **No** | |
| Data deletion | (Data safety-তে "No data collected" হলে আলাদা লিংক লাগে না) | |

## দোকানের লেখা

`fastlane/metadata/android/{en-US,bn-BD}/`: শিরোনাম, ছোট বর্ণনা, পুরো বর্ণনা, প্রথম রিলিজ নোট। `tools/check_store.py` Play-এর সীমা (৩০ / ৮০ / ৪০০০ / ৫০০ অক্ষর) আর মেটাডেটা নীতি (শিরোনামে "best", "#1", "free" বা ইমোজি নয়) যাচাই করে; CI-তেও চলে।

ব্র্যান্ডের নাম: বর্ণনায় bKash/Nagad ইত্যাদি লেখা আছে, কারণ অ্যাপ এদের ভুয়া কপি খোঁজে। নিচে স্পষ্ট লেখা আছে যে আমরা এদের সাথে যুক্ত নই। শিরোনামে বা আইকনে এদের নাম বা লোগো কখনো ব্যবহার করা যাবে না (Play-এর impersonation নীতি)।

## ছবি (দিন ২৭)

`fastlane/metadata/android/{en-US,bn-BD}/images/`: অ্যাপের আসল পর্দা থেকে আঁকা, একটা বানানো ফোনের তথ্যে (`SamplePhone`: Play-এর বাইরের "Screen Helper", ভুয়া "bKash", Play থেকে "Notes"; প্যাকেজ নাম `com.example`, সার্টিফিকেট বানানো hash)।

| ফাইল | মাপ | কী |
|---|---|---|
| `phoneScreenshots/1_home.png` … `5_consent.png` | ১০৮০ × ১৯২০, PNG, alpha নেই | হোম (স্কোর ০, ভুয়া bKash), ভুয়া অ্যাপের বিস্তারিত (উৎস), নকল লিংক "খুলবেন না", অ্যাপের তালিকা, সম্মতির পাতা (কী দেখি, কী দেখি না) |
| `featureGraphic.png` | ১০২৪ × ৫০০, PNG, alpha নেই | লঞ্চার আইকনের শিল্ড, নাম, এক লাইন; অন্য কারো নাম বা লোগো নেই |
| `icon.png` | ৫১২ × ৫১২, PNG | লঞ্চার আইকন, পুরো বর্গ (কোণ Play নিজে গোল করে) |

আবার বানাতে: `cd android && ./gradlew :app:testDebugUnitTest --tests '*StoreAssets*' -PstoreAssets` (`StoreAssetsTest.kt`)। প্রতি CI রানেও সেগুলো আঁকা হয় আর মাপ মেলানো হয়; `tools/check_store.py` জমা থাকা ছবির মাপ, alpha আর সংখ্যা যাচাই করে।

মাপের উৎস নিয়ে সৎ কথা: Google-এর নিজের পাতা (support.google.com, "Add preview assets") এই বিল্ড মেশিন থেকে খোলা যায়নি। ২০২৬-এর গাইডগুলো যা বলে, তার কড়া দিকটা মানা হয়েছে: স্ক্রিনশট JPEG বা ২৪-বিট PNG (alpha নয়), প্রতি দিক ৩২০–৩৮৪০ px, লম্বা দিক ছোট দিকের দ্বিগুণের বেশি নয়; ফিচার গ্রাফিক ১০২৪ × ৫০০; আইকন ৫১২ × ৫১২, ৩২-বিট PNG, ১ MB পর্যন্ত। ১০৮০ px-এর অন্তত ৪টা স্ক্রিনশট থাকলে listing সুপারিশে আসার যোগ্য হয় বলেও গাইডগুলো বলে। জমার দিন Play Console যা বলে সেটাই চূড়ান্ত।

বিচারের বিষয় (তোমার সিদ্ধান্ত): স্ক্রিনশটে "bKash" নাম আছে, কারণ অ্যাপটা ভুয়া bKash ধরে, আর পর্দায় সেটা সতর্কতা হিসেবেই আছে; লোগো নেই, শিরোনাম বা আইকনে নাম নেই, বর্ণনায় "সম্পর্ক নেই" লেখা। তবু Play-এর impersonation রিভিউ কড়া হলে প্রথম ছবি হিসেবে সম্মতির পাতা বা অ্যাপের তালিকা দেওয়া নিরাপদ বিকল্প।

বর্ণনার GitHub লিংক রিপো public না হওয়া পর্যন্ত বাইরের কেউ খুলতে পারবে না (ড্যাশবোর্ডের u29)।
