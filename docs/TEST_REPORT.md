# টেস্ট রিপোর্ট (দিন ২৪)

এই রিপোর্টে আছে নিরাপত্তা অ্যাপ আসলে কী কী ধরে, তা কীভাবে প্রমাণ করা হয়, আর কোনটা এখনো শুধু মানুষের হাতে পরীক্ষা করা যায়। প্রতিটা দাবির পাশে লেখা আছে কোন পরীক্ষা সেটা দেখায় আর শেষবার কবে পাস করেছে।

তারিখ: ২১ নভেম্বর ২০২৬। কোড: `ccr-c99941eb-o44sz7` শাখা।

নীতি: আসল ম্যালওয়্যার কোথাও ব্যবহার করা হয় না। প্রতিটা "ঝুঁকিপূর্ণ" জিনিস বানানো, নিরীহ, আর আসলটার শুধু চেহারা নকল করে: bKash-এর মতো নাম, কিছু-না-করা Accessibility সার্ভিস, EICAR পরীক্ষার ফাইল (সব অ্যান্টিভাইরাস যাকে "পরীক্ষার ভাইরাস" বলে, কিন্তু যা কিছুই করে না), ভুল পাসওয়ার্ডে লগইন।

## সংক্ষেপে

| | সংখ্যা | কোথায় চলে |
|---|---|---|
| Windows unit test | ৩৫২ | প্রতি push-এ CI, আর এখানে |
| Android unit + স্ক্রিন test | ১৫২ (তার ৪৮টা স্ক্রিনের অ্যাক্সেসিবিলিটি) | প্রতি push-এ CI, আর এখানে |
| Windows: আসল মেশিনে ইনস্টল করে আক্রমণের অনুকরণ | ১৩টা ধাপ (নিচের টেবিল) | GitHub-এর আসল Windows রানার, প্রতি push-এ |
| Android: আসল এমুলেটরে (Android 14) হাত দিয়ে চালানোর মতো পরীক্ষা | ১টা পুরো যাত্রা: onboarding → সম্মতি → স্ক্যান → দুটো ডামি অ্যাপ ধরা | GitHub-এর Linux রানার, KVM এমুলেটর |
| দুই অ্যাপের ভাগ করা পরীক্ষার ডেটা | ৬০টা লিংক, ২৫টা মেসেজ, ৯টা QR | দুই অ্যাপই একই উত্তর দিতে বাধ্য |

## Windows: আসল মেশিনে যা প্রমাণ হয়

`.github/workflows/windows.yml`, প্রতিবার: অ্যাপ বানানো → Windows PowerShell 5.1 দিয়ে ইনস্টল (ব্যবহারকারী যেভাবে করবেন) → তারপর নিচের প্রতিটা ঘটনা ঘটানো, আর সার্ভিসের কাছে পাইপে জিজ্ঞেস করে মেলানো (`Test-Nirapotta.ps1`)।

| ঘটনা (অনুকরণ) | যা ঘটানো হয় | যা হতেই হবে | অবস্থা |
|---|---|---|---|
| পাসওয়ার্ড আন্দাজের চেষ্টা (event 4625) | পরীক্ষার অ্যাকাউন্টে ৬ বার ভুল পাসওয়ার্ডে লগইন | "বারবার ভুল পাসওয়ার্ড" সতর্কতা | পাস (রান ৪৩) |
| নতুন অ্যাকাউন্ট, Administrator-এ যোগ (4720, 4732) | পরীক্ষার অ্যাকাউন্ট বানিয়ে Administrators-এ যোগ | দুটো সতর্কতা | পাস |
| সন্দেহজনক সার্ভিস আর লুকানো টাস্ক (7045, 4698) | ইউজার ফোল্ডারের প্রোগ্রামের সার্ভিস; লুকানো, encoded PowerShell-এর টাস্ক | দুটো সতর্কতা | পাস |
| স্বাক্ষরহীন আর কারসাজি করা প্রোগ্রাম স্টার্টআপে | দুটো প্রোগ্রাম বসানো | স্টার্টআপ অডিটে দুটোই | পাস |
| Security লগ মুছে ফেলা (1102), তারপর আরও আক্রমণ | লগ clear, তারপর ভুল পাসওয়ার্ড | "লগ মোছা হয়েছে" + পরের ঘটনাও পড়া | পাস |
| নিরাপত্তার নিজের লগে কারসাজি | ডেটাবেস নষ্ট করা | "লগ বদলানো হয়েছে" সতর্কতা | পাস |
| নতুন কীবোর্ড (USB আক্রমণের ধাঁচ) | সার্ভিসকে চেনা ডিভাইস ভুলিয়ে দেওয়া | Hyper-V-এর কীবোর্ড "নতুন" হিসেবে ধরা | পাস |
| র‍্যানসমওয়্যার | ফাঁদ-ফাইল একটা এনক্রিপ্ট, একটা `.locked` নামে | দুটো গুরুতর সতর্কতা | পাস |
| দুর্বল সেটিং ঠিক করা | Firewall বন্ধ করে "Fix" | Firewall, UAC, Controlled folder access আবার চালু, Windows থেকে পড়ে যাচাই | পাস |
| EICAR (Defender-এর আবিষ্কার, event 1116/1117) | পরীক্ষার ফাইল লিখে Defender দিয়ে স্ক্যান | Defender-এর 1116 থেকে "ম্যালওয়্যার পেয়েছে", 1117 থেকে "ব্যবস্থা নিয়েছে" | পাস (রান ৪৫), নিচে বিস্তারিত |
| ভুল সতর্কতা নয় | পরিষ্কার ইনস্টল, আবার ইনস্টল, Setup-এর নিজের ফাইল | কোনো "কারসাজি", "নতুন ডিভাইস" বা নিজের Setup নিয়ে সতর্কতা নয় | পাস |
| Narrator আর কনট্রাস্ট থিম | UI Automation দিয়ে পড়া, থিম চালু | সব বোতামের নাম, শিরোনাম, থিমের রং (docs/A11Y_REPORT.md) | পাস |
| ইনস্টল, আপডেট, আনইনস্টল | স্ক্রিপ্ট আর Setup.exe দুই পথে | সব মুছে যায়, সার্ভিস থাকে না | পাস |

### EICAR

পাস, তিন দফায় (Windows রান ৪৩ → ৪৫):

- রান ৪৩: Defender-এর অ্যান্টিভাইরাস চালু, real-time বন্ধ, এক মিনিটে কোনো ঘটনা নেই। ধাপটা সতর্কবার্তা দিয়েছে, পাস দাবি করেনি।
- রান ৪৪: কারণ: GitHub-এর Windows ছবিতে পুরো `C:\` আর `D:\` Defender-এর স্ক্যান থেকে বাদ। এই ফেলে-দেওয়া মেশিনে বাদ তুলতেই Defender ধরল, কিন্তু `-DisableRemediation` দেওয়ায় ইভেন্ট লগে কিছু লেখেনি।
- রান ৪৫: সাধারণ স্ক্যান, ব্যবহারকারীর কম্পিউটারের মতো। লগ থেকে হুবহু:

```
MpCmdRun: Scanning C:\ProgramData\NirapottaEicar\eicar-test.txt found 1 threats.
Defender event 1116 at 11/21/2026 4:28:48 PM:  Name: Virus:DOS/EICAR_Test_File |  Path: file:_C:\ProgramData\NirapottaEicar\eicar-test.txt
[OK  ] Alerts: 9 in the last 7 days
         malware-action   Medium  threat=Virus:DOS/EICAR_Test_File, action=Quarantine
         malware-detected High    threat=Virus:DOS/EICAR_Test_File, path=file:_C:\ProgramData\NirapottaEicar\eicar-test.txt, severity=Severe
```

অর্থাৎ Defender যা পায়, Nirapotta তা নিজের সতর্কতায় দেখায়: কী পাওয়া গেল, কোথায়, আর Defender কী করল (এখানে quarantine)। Nirapotta নিজে ফাইল স্ক্যান করে না, এটা Defender-এর কাজ; Nirapotta নিশ্চিত করে ব্যবহারকারী সেটা জানেন, বাংলায়।

একটা শিক্ষা, ব্যবহারকারীদের জন্যও: কেউ পুরো ড্রাইভ Defender থেকে বাদ রাখলে (কিছু "গেম বুস্টার" বা "PC স্পিড-আপ" টিউটোরিয়াল এটা বলে), Defender কিছুই ধরবে না। Nirapotta-র Defender চেক এখন real-time বন্ধ থাকলে সতর্ক করে; বাদ দেওয়া ফোল্ডার দেখানো পরের কাজের তালিকায় (দিন ২৬, সার্ভিস হার্ডেনিং)।

## Android: আসল এমুলেটরে যা প্রমাণ হয়

`tools/android_e2e.py`, Android 14 এমুলেটরে, R8 দিয়ে ছোট করা release build (যেটা Play-তে যাবে), মানুষ যেভাবে চাপে সেভাবে:

1. দুটো নিরীহ পরীক্ষার অ্যাপ বসানো, Play-এর বাইরে থেকে (`android/testapp`):
   - **"bKash (Nirapotta test)"**: শুধু bKash-এর মতো নাম, কোনো পারমিশন নেই।
   - **"Screen helper (Nirapotta test)"** (দিন ২৪): একটা Accessibility সার্ভিস যা কিছুই করে না, কোনো পারমিশন নেই। SikkahBot-জাতীয় অ্যাপ ঠিক এই চেহারায় Accessibility চায়। ব্যবহারকারী যেভাবে Settings থেকে চালু করেন, পরীক্ষাও সেভাবে চালু করে।
2. onboarding, সম্মতি, স্ক্যান।
3. যা পাওয়া চাই: **"Possible fake bKash / Nagad / bank app"** আর **"App from outside Play controls your screen"** (নিয়ম AND-004, গুরুতর), অ্যাপের নামসহ; লগের চেইন অক্ষত; অ্যাপ crash করে না।

রান ৩১-এর লগ থেকে হুবহু:

```
accessibility on for: io.github.dipro20debnath.nirapotta.testfixture.riskyaccess/...NoopAccessibilityService
found 'Possible fake bKash / Nagad / bank app'
found 'App from outside Play controls your screen'
OK: onboarding, consent, scan, fake bKash flagged, screen-control app flagged, log intact, no crash
```

আরও (unit test, প্রতি push-এ): নিয়মের ইঞ্জিন (নজরদারি-অ্যাপের তালিকা, ভুয়া MFS, পারমিশনের ধরন), ৬০টা লিংক আর ২৫টা মেসেজ (Windows আর Python-এর সাথে হুবহু এক ফল), ৯টা QR কোড, হ্যাশ-চেইন লগ (Python রেফারেন্সের সাথে মেলে), আর ৮টা পর্দা ৫ অবস্থায় অ্যাক্সেসিবিলিটি নিয়মে।

## AMTSO: আপনার হাতে করার পরীক্ষা

AMTSO (Anti-Malware Testing Standards Organization) নিরাপত্তা সফটওয়্যার ঠিকমতো চালু আছে কিনা দেখার জন্য নিরীহ পরীক্ষার পাতা রাখে। এগুলো Nirapotta-র কাজ নয়, Defender আর ব্রাউজারের কাজ পরীক্ষা করে; আর Nirapotta দেখায় Defender কী পেল। CI-তে এগুলো চালানো যায় না (ব্রাউজার লাগে), তাই আপনার কম্পিউটারে:

1. Edge-এ খুলুন: [drive-by download পরীক্ষা](https://www.amtso.org/feature-settings-check-drive-by-download/)। Defender বা SmartScreen ফাইলটা আটকানোর কথা। তারপর Nirapotta খুলুন: **"Defender ম্যালওয়্যার পেয়েছে"** সতর্কতা আসার কথা (Defender-এর 1116 থেকে), Windows-এর টোস্টসহ।
2. [compressed (zip) পরীক্ষা](https://www.amtso.org/feature-settings-check-download-of-compressed-malware/): একই।
3. [phishing পাতার পরীক্ষা](https://www.amtso.org/check-desktop-phishing-page/): এটা ব্রাউজার/SmartScreen-এর কাজ। এরপর এই ঠিকানা Nirapotta-র লিংক যাচাইয়ে পেস্ট করুন। Nirapotta শুধু **ঠিকানা** দেখে (কোনো ব্র্যান্ডের নকল, অদ্ভুত অক্ষর, অ্যাপ ডাউনলোড…); amtso.org কোনো ব্যাংক বা MFS-এর নকল নয়, তাই "চেনা বিপদচিহ্ন নেই" দেখানোর কথা। এটাই সৎ সীমা: পাতার ভেতরের জিনিস Nirapotta খোলে না, দেখে না।

যা দেখলেন (সতর্কতা এল কি না, কত সেকেন্ডে, কী লেখা), জানান।

## যা এখনো প্রমাণ হয়নি

- **আসল ফোন**: সব Android পরীক্ষা এমুলেটরে। নির্মাতার নিজের Settings (Samsung, Xiaomi, Walton, Symphony), Doze-এ ব্যাকগ্রাউন্ড পরীক্ষা, ব্যাটারি: দিন ২৫-এ, আসল ফোনে।
- **আসল ম্যালওয়্যার নমুনা**: ইচ্ছা করে ব্যবহার করা হয়নি। SikkahBot-এর আসল APK শনাক্ত হবে কিনা নির্ভর করে তার উৎস (Play-এর বাইরে) আর Accessibility চাওয়ার ওপর, যা ডামি দিয়ে প্রমাণিত; তার নিজস্ব সই বা প্যাকেজ নাম তালিকায় না থাকলে "নজরদারি অ্যাপ" নয়, "ঝুঁকিপূর্ণ ক্ষমতা" হিসেবে ধরা পড়বে।
- **Windows-এর আসল ব্যবহারকারীর কম্পিউটার**: CI রানার একটা সার্ভার-ধরনের Windows; সাধারণ Windows 11 Home-এ টেস্টারদের পরীক্ষা (u20, u23, u24) বাকি।
- **কোড সাইন**: সাইন করা build-এর SmartScreen আচরণ দিন ২৭-এ, সার্টিফিকেট এলে।

## চালানো

```
cd windows && dotnet test Nirapotta.Windows.slnx -c Release
cd android && ./gradlew test
python3 tools/android_e2e.py --app <release.apk> --fixture <testapp-fakemfs-debug.apk> --risky <testapp-riskyaccess-debug.apk>   # এমুলেটর বা ফোন, adb দিয়ে
```

সূত্র: [AMTSO drive-by download check](https://www.amtso.org/feature-settings-check-drive-by-download/), [AMTSO compressed malware check](https://www.amtso.org/feature-settings-check-download-of-compressed-malware/), [AMTSO desktop phishing page](https://www.amtso.org/check-desktop-phishing-page/); SikkahBot-এর বিবরণ: Cyble CRIL, ২৮ আগস্ট ২০২৫ (docs/AEGIS_GUARD_MVP_PLAN.md-এ উদ্ধৃত)।
