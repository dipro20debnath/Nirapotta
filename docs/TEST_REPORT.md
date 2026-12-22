# টেস্ট রিপোর্ট (দিন ২৪, হালনাগাদ দিন ২৮)

এই রিপোর্টে আছে নিরাপত্তা অ্যাপ আসলে কী কী ধরে, তা কীভাবে প্রমাণ করা হয়, আর কোনটা এখনো শুধু মানুষের হাতে পরীক্ষা করা যায়। প্রতিটা দাবির পাশে লেখা আছে কোন পরীক্ষা সেটা দেখায় আর শেষবার কবে পাস করেছে।

তারিখ: ২১ নভেম্বর ২০২৬। কোড: `ccr-c99941eb-o44sz7` শাখা।

নীতি: আসল ম্যালওয়্যার কোথাও ব্যবহার করা হয় না। প্রতিটা "ঝুঁকিপূর্ণ" জিনিস বানানো, নিরীহ, আর আসলটার শুধু চেহারা নকল করে: bKash-এর মতো নাম, কিছু-না-করা Accessibility সার্ভিস, EICAR পরীক্ষার ফাইল (সব অ্যান্টিভাইরাস যাকে "পরীক্ষার ভাইরাস" বলে, কিন্তু যা কিছুই করে না), ভুল পাসওয়ার্ডে লগইন।

## সংক্ষেপে

| | সংখ্যা | কোথায় চলে |
|---|---|---|
| Windows unit test | ৪৭৯ | প্রতি push-এ CI, আর এখানে |
| Android unit + স্ক্রিন test | ২২৬ (তার ৭৫টা স্ক্রিনের অ্যাক্সেসিবিলিটি) | প্রতি push-এ CI, আর এখানে |
| Windows: আসল মেশিনে ইনস্টল করে আক্রমণের অনুকরণ | ১৫টা ধাপ (নিচের টেবিল) | GitHub-এর আসল Windows রানার, প্রতি push-এ |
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
| রিয়েল-টাইম পাহারা | Downloads-এ নতুন নামের সাইনহীন প্রোগ্রাম চালানো, কোনো স্ক্যান ছাড়া | ১০ সেকেন্ডের মধ্যে WIN-008 সতর্কতা; সরাসরি স্কোর আছে (`Test-LiveWatch.ps1`) | পাস: ০.৯ আর ০.৭ সেকেন্ডে (দুই রান) |
| থামানো ও কোয়ারেন্টাইন | সাইনহীন প্রোগ্রাম চালু, তারপর অ্যাপের `--quarantine`/`--restore` | ভুল হ্যাশ আর Windows ফোল্ডার প্রত্যাখ্যান (প্রোগ্রাম চলতেই থাকে); ঠিক হ্যাশে প্রসেস শেষ, ফাইল সরানো, কপি চলার অযোগ্য; ফেরত আনলে হুবহু একই আর চলছে না; জায়গা দখল থাকলে ফেরত আনে না (`Test-Quarantine.ps1`) | পাস, ৭টা যাচাইই (রান 0de5ea2) |
| Administrator অনুমতিতে সরানো | সার্ভিসের helper `--admin-quarantine`/`--admin-restore`/`--admin-delete` (রানার আগে থেকেই Administrator) | চিহ্নিত না হওয়া কপি, ভুল হ্যাশ, Windows ফোল্ডার আর junction-এ বদলানো ফোল্ডার প্রত্যাখ্যান, কিছু মোছা হয় না; চলমান প্রোগ্রাম থামিয়ে সুরক্ষিত কোয়ারেন্টাইনে, পাইপের তালিকায় চাবি ছাড়া; শুধু-স্ক্যানে ধরা ProgramData প্রোগ্রামও; ফেরত আনা হুবহু, ওপরে লেখে না; মোছা (`Test-AdminQuarantine.ps1`) | পাস, ১১টা যাচাইই (রান 0efd061) |
| লুকানো PowerShell আর স্ক্রিপ্ট ফাইল (সিদ্ধান্ত ০৪২) | কমান্ড-লাইন নজর আর `--admin-stop` (`Test-CommandWatch.ps1`) | লুকানো+এনকোড করা PowerShell (শুধু ঘুমায়) কোনো স্ক্যান ছাড়া **১.১ সেকেন্ডে** WIN-012 উচ্চ সতর্কতা, কোয়ারেন্টাইন পথ ছাড়া; একই সময়ে চালানো সাধারণ PowerShell-এ সতর্কতা নেই; Downloads-এর .js (শুধু ঘুমায়) WIN-015; চলমান অবস্থায় স্ক্যানেও একই ফল; ভুল চালুর মুহূর্তে helper প্রত্যাখ্যান (exit 20, প্রসেস চলছে), ঠিকটায় থামায় (exit 0), তারপর "শেষ" (exit 11); অন্য PowerShell অক্ষত | পাস, ৮টা যাচাইই (রান 9de283d) |
| ক্যামেরা, মাইক ও লোকেশন (সিদ্ধান্ত ০৪৩) | `SensorWatcher` আর পপ-আপ, `--sensor-watch` (`Test-SensorWatch.ps1`; রানারে ক্যামেরা নেই, তাই Windows যে রেকর্ড লেখে হুবহু সেটা লেখা হয়) | একটা প্রোগ্রাম একসাথে ক্যামেরা আর মাইক চালু করলে একটাই খবর আর পপ-আপ ("ক্যামেরা ও মাইক ব্যবহার করছে · এখন চালু"), **২.২ সেকেন্ডে** (রানারে ConsentStore কী আগে ছিল না, তাই ২ সেকেন্ডের খোঁজার পথ); বন্ধ করলে **০.৩২ সেকেন্ডে** "বন্ধ · ২৭ মিনিট চালু ছিল"; দু-সেকেন্ডের ব্যবহার **০.৩৫ সেকেন্ডে** একটাই খবর; লোকেশন তালিকায়, পপ-আপ নয়; কোনো দুবার খবর নেই। প্রথম দুই রানে CI আসল বাগ ধরেছে (জমাট Geometry-তে লেখা, যা মূল জানালা খুললেই অ্যাপ বন্ধ করত; আর নতুন প্রোফাইলে কী না থাকায় ৩০ সেকেন্ড দেরি), দুটোই ঠিক করা | পাস, ১০টা যাচাইই (রান d80e4a1) |
| কোন প্রোগ্রাম কত ইন্টারনেট খরচ করছে (সিদ্ধান্ত ০৪৭) | Windows 11 (ARM64) রানারে `curl.exe` দিয়ে ৩০,২৮৯,৯২০ বাইটের ফাইল নামানো, তারপর অ্যাপের `--data-list` আর জানালা (`Test-DataUse.ps1`) | ১০০–১১০% গোনা, জানালায় সারি; Windows Server-এ "হিসাব রাখে না" | পাস: ১০০.৭% ৫০ সেকেন্ডে, ১০০.৯% ৬২ সেকেন্ডে (দুই রান); জানালায় "The curl executable (curl.exe): 29.2 MB" |
| জানালা থেকে স্ক্যান আর তার অ্যানিমেশন (সিদ্ধান্ত ০৪৮) | ইনস্টল করা অ্যাপে পরপর দুবার স্ক্যান বোতাম টেপা, স্ক্যান সত্যিই শুরু ও শেষ হলো কি না আর তখন জানালা সাড়া দেয় কি না দেখা (`Test-ScanWindow.ps1`) | ৬০ সেকেন্ডে স্কোর; প্রতিটি সাড়া ২ সেকেন্ডের কমে | পাস: ৫.৬ সেকেন্ডে (সার্ভিস সদ্য ইনস্টল), দ্বিতীয়বার ১.২ সেকেন্ডে; সবচেয়ে ধীর সাড়া ২৩৪ ms; ছবিতে রাডার স্ক্যানের সময় ঘোরে, শেষে নেই |
| Security লগ মুছে ফেলা (1102), তারপর আরও আক্রমণ | লগ clear, তারপর ভুল পাসওয়ার্ড | "লগ মোছা হয়েছে" + পরের ঘটনাও পড়া | পাস |
| নিরাপত্তার নিজের লগে কারসাজি | ডেটাবেস নষ্ট করা | "লগ বদলানো হয়েছে" সতর্কতা | পাস |
| নতুন কীবোর্ড (USB আক্রমণের ধাঁচ) | সার্ভিসকে চেনা ডিভাইস ভুলিয়ে দেওয়া | Hyper-V-এর কীবোর্ড "নতুন" হিসেবে ধরা | পাস |
| র‍্যানসমওয়্যার | ফাঁদ-ফাইল একটা এনক্রিপ্ট, একটা `.locked` নামে | দুটো গুরুতর সতর্কতা | পাস |
| দুর্বল সেটিং ঠিক করা | Firewall বন্ধ করে "Fix" | Firewall, UAC, Controlled folder access আবার চালু, Windows থেকে পড়ে যাচাই | পাস |
| EICAR (Defender-এর আবিষ্কার, event 1116/1117) | পরীক্ষার ফাইল লিখে Defender দিয়ে স্ক্যান | Defender-এর 1116 থেকে "ম্যালওয়্যার পেয়েছে", 1117 থেকে "ব্যবস্থা নিয়েছে" | পাস (রান ৪৫), নিচে বিস্তারিত |
| ভুল সতর্কতা নয় | পরিষ্কার ইনস্টল, আবার ইনস্টল, Setup-এর নিজের ফাইল | কোনো "কারসাজি", "নতুন ডিভাইস" বা নিজের Setup নিয়ে সতর্কতা নয় | পাস |
| Narrator আর কনট্রাস্ট থিম | UI Automation দিয়ে পড়া, থিম চালু | সব বোতামের নাম, শিরোনাম, থিমের রং (docs/A11Y_REPORT.md) | পাস |
| ইনস্টল, আপডেট, আনইনস্টল | স্ক্রিপ্ট আর Setup.exe দুই পথে | সব মুছে যায়, সার্ভিস থাকে না | পাস (রান ৪৯; রান ৪৮-এ স্ক্রিপ্ট-আনইনস্টলারের একটা বাগ ধরা পড়েছিল, নিচে) |
| Defender থেকে বাদ দেওয়া ড্রাইভ (দিন ২৬) | GitHub-এর মেশিনে C:\ আর D:\ আগে থেকেই বাদ; তারপর সরানো | আগে "Fail: পুরো ড্রাইভ বাদ (C:\, D:\)", পরে "Pass" | পাস (রান ৪৭) |
| সাধারণ ইউজার জাল চেকপয়েন্ট লিখতে চায় (দিন ২৬) | নতুন সাধারণ ইউজার Nirapotta লগে লেখার চেষ্টা করে, একই ইউজার Application লগে (নিয়ন্ত্রণ) | জাল লেখা আটকায়, নিয়ন্ত্রণ লেখা যায় | পাস (রান ৪৮) |
| সই করা রিলিজ (দিন ২৭) | ফেলে-দেওয়া পরীক্ষার সার্টিফিকেট দিয়ে `Build-Nirapotta.ps1 -SignThumbprint`, তারপর setup ইনস্টল | প্রোগ্রাম, স্ক্রিপ্ট, setup, ইনস্টল হওয়া uninstaller সব সই করা ও timestamp করা; checksum মেলে | পাস (রান ৫২), নিচে লগ |

### সই করা রিলিজ (রান ৫২)

ফেলে-দেওয়া পরীক্ষার সার্টিফিকেট (শুধু ওই রানারে বিশ্বস্ত, শেষে মোছা), timestamp Certum-এর আসল সার্ভার থেকে; লগ থেকে হুবহু:

```
Setup signed by CN="Nirapotta CI test only, not a release certificate", timestamped by CN=Certum Timestamp 2026, O=Asseco Data Systems S.A., C=PL
[OK  ] Nirapotta-Setup-0.1.0-signtest.52-x64.exe: Valid, timestamp CN=Certum Timestamp 2026, O=Asseco Data Systems S.A., C=PL
[OK  ] Nirapotta.exe: Valid, timestamp CN=Certum Timestamp 2026, ...
[OK  ] Nirapotta.Service.exe: Valid, timestamp CN=Certum Timestamp 2026, ...
[OK  ] Test-Nirapotta.ps1: Valid, timestamp CN=Certum Timestamp 2026, ...
[OK  ] unins000.exe: Valid, timestamp CN=Certum Timestamp 2026, ...
Signed build: programs, scripts, setup and uninstaller signed and timestamped; checksums match.
```

`Install.cmd` আর `Uninstall.cmd` সই করা যায় না (batch ফাইলে Authenticode নেই); এগুলো শুধু সই করা PowerShell স্ক্রিপ্ট চালায়, আর `SHA256SUMS.txt`-এ আছে।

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

4. (সিদ্ধান্ত ০৪১) "Screen helper"-এর বিস্তারিত → "Uninstall Screen helper…" চাপা → Android-এর নিজের প্রশ্নে OK → "was uninstalled" লেখা আর প্যাকেজ সত্যিই নেই → হোমে "Removed: Screen helper…" স্কোর কার্ড → অ্যাপ খোলা রেখে adb দিয়ে আবার বসানো → package broadcast থেকে "Newly installed: Screen helper…" কার্ড।

রান 943c3f8-এর লগ থেকে হুবহু:

```
tap  'Uninstall Screen helper (Nirapotta test)' at 160,228
tap  'OK' at 260,381
uninstalled through Android's own confirmation
home says 'Removed: Screen helper (Nirapotta test)'
home says 'Newly installed: Screen helper (Nirapotta test)'
```

5. (সিদ্ধান্ত ০৪৪) ক্যামেরা ও মাইক পাহারা চালু → Usage Access দেওয়া → "Sensor user (Nirapotta test)" সত্যিই ক্যামেরা, তারপর মাইক খোলে (কিছু রাখে না) → নোটিফিকেশনে ঠিক যন্ত্র আর "Probably" সহ ঠিক নাম → বন্ধ হলে কতক্ষণ → ৭ দিনের তালিকায় আছে → অ্যাপ আপডেটের পরে পাহারা নিজে চালু → সুইচ বন্ধ করলে সার্ভিস নেই।

রান 5d4e1b9-এর লগ থেকে হুবহু:

```
camera: 'Camera in use', 'Probably Sensor user (Nirapotta test) · since 10:05 PM', 611 ms after it was opened; 'Camera off', 'Probably Sensor user (Nirapotta test) · was on for under a minute', 2114 ms after it was closed; pop-up seen in Android's event log: True
microphone: 'Microphone in use', 'Probably Sensor user (Nirapotta test) · since 10:06 PM', 615 ms after it was opened; 'Microphone off', 'Probably Sensor user (Nirapotta test) · was on for under a minute', 2110 ms after it was closed; pop-up seen in Android's event log: True
the watch with nothing happening: 3 ms of CPU in 30 s
the watch went on by itself after an app update
turned off: the service is gone
```

দেরিটা ইচ্ছাকৃত (চালুতে ০.৬ s, বন্ধে ২.১ s; DECISIONS ০৪৪)। আগের চারটা রান ব্যর্থ হয়েছিল পরীক্ষার স্ক্রিপ্টের কারণে (লম্বা হওয়া হোম পাতায় স্ক্রল, `install -g`-তে আগে থেকেই Usage Access), অ্যাপের ভুলে নয়। যা এতে প্রমাণ হয় না: ফোন রিস্টার্টের পরে চালু হওয়া, পেছনে চলা অ্যাপের নাম অনুমান (শুধু unit test-এ), অ্যানিমেশনের চেহারা (এমুলেটরে অ্যানিমেশন বন্ধ), আর Xiaomi বা Oppo-র মতো ফোনের ব্যাটারি সেভার।

6. (সিদ্ধান্ত ০৪৫) "Data user (Nirapotta test)" ঠিক ২০,০০,০০০ বাইট পাঠায় আর ৫০,০০,০০০ নেয়, শুধু পরীক্ষা চালানো কম্পিউটারের সাথে → তালিকায় সেই পরিমাণ → আবার একই, এবার Nirapotta সামনে খোলা রেখে → "Just now" আর "while not on screen"-এ ধরা পড়ে।

রান ea112e3-এর লগ থেকে হুবহু:

```
data: 2,000,000 sent and 5,000,000 received by the dummy; Nirapotta shows DataLine(total=7300000, sent=2100000, background=0, just_now=None)
data: the same again behind Nirapotta; it shows DataLine(total=15000000, sent=4300000, background=7300000, just_now=7300000), at most 7548 ms after it ended
```

বাড়তি প্রায় ৪–৫% নেটওয়ার্কের প্যাকেটের নিজের অংশ, Android সেটাও গোনে; ১০ MB-র ওপরে পর্দায় দশমিক থাকে না, তাই ১৪.৬ দেখায় "15 MB"। আগের দুটো রান ব্যর্থ হয়েছিল পরীক্ষার স্ক্রিপ্টের কারণে (সারিটা স্ক্রলে পার হয়ে যাওয়া, লেখাহীন উপাদান গোনা); দুবারই পর্দায় সংখ্যা ঠিক ছিল। যা এতে প্রমাণ হয় না: মোবাইল ডেটা (এমুলেটরে শুধু Wi-Fi-তে মাপা), ৭ আর ৩০ দিনের যোগফল আসল ফোনে, আর মোবাইল কোম্পানির বিলের সাথে মিল।

পেছনের চেকের খরচ (দিন ২৫–২৭, রান ৪৩): প্রতিটা চেকের আগে ঘড়ি ১৬ মিনিট এগিয়ে, কাজ জোর করে চালিয়ে, WorkManager-এর লগে প্রতিটা চেক নিশ্চিত করে: প্রক্রিয়া চালু থাকলে প্রতি চেকে ২৬ ms CPU, নতুন চালু হলে ৯৭ ms, Android-এর অপটিমাইজেশনের পরে ৫৩ ms (docs/PERFORMANCE.md)।

```
background check measured (app CPU, batterystats; each check confirmed by WorkManager's log): process already there 26 ms per check, with a process start 97 ms, after optimisation 53 ms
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
- **কোড সাইন**: সই করার পুরো পথ CI-তে পরীক্ষার সার্টিফিকেট দিয়ে যাচাই হয়; কিন্তু আসল সার্টিফিকেটে সই করা build-এর SmartScreen আচরণ দেখা যাবে শুধু সার্টিফিকেট এলে (আর SmartScreen-এর সুনাম ধীরে জমে)।

## পরীক্ষায় ধরা পড়া বাগ (দিন ২৬–২৮)

| কোথায় | কী ছিল | কীভাবে ধরা | ঠিক করা |
|---|---|---|---|
| Windows স্ক্রিপ্ট-আনইনস্টলার | চেকপয়েন্ট নিজের লগে সরানোর পরে `DeleteEventSource` ব্যর্থ (.NET লগের নামের সাথে মেলা উৎস মুছতে দেয় না), আনইনস্টল মাঝপথে থামত | CI রান ৪৮ | উৎসের রেজিস্ট্রি কী সরাসরি মোছা, লগ রাখা (রান ৪৯-এ পাস) |
| Android পেছনের চেকের মাপ | আগের পদ্ধতি চেক আসলে না চালিয়ে "২০৫৮ ms" দেখাত | রান ৩৮–৩৯ বিশ্লেষণ | ঘড়ি এগিয়ে, WorkManager-এর লগে নিশ্চিত করে মাপা (রান ৪৩) |
| Android লিংক পাতা | ফেরার বোতামে তীর নেই; ইংরেজিতে দুটো QR বোতাম অসমান উঁচু | দোকানের স্ক্রিনশট দেখে | ঠিক করা, স্ক্রিনশটে যাচাই |
| Windows বার্তা | "সার্ভিস চলছে না" setup-ব্যবহারকারীদের এমন Install.cmd দেখাত যা তাদের নেই | ইউজার গাইড লেখার সময় | রিস্টার্ট, তারপর আবার ইনস্টল বলা |
| সই করা setup | setup বানানো হতো সইহীন ফাইল থেকে, uninstaller কখনো সই হতো না | দিন ২৭-এর পর্যালোচনা | এক কমান্ডে সই করা বিল্ড, Inno Setup-এর SignTool |
| Windows লিংক যাচাই | থ্রেট-লিস্ট মেয়াদোত্তীর্ণ হলেও (ফিড বন্ধ, secret শেষ) লিখত "লিংকটি যায়…", পুরনো তালিকার কথা বলত না | দিন ২৯-এ public রিপোর নিয়ম দেখার সময় | তালিকার তারিখ বলে, নতুন সাইট না-ও থাকতে পারে বলে; ২টি নতুন টেস্ট |
| চাবি থাকা workflow | ফিড আর Play-এর চাবি পুরো job-এর সব ধাপে খোলা; `cryptography` সংস্করণ ছাড়া বসত | দিন ২৯-এর যাচাই ([PUBLIC_REPO_CHECK.md](PUBLIC_REPO_CHECK.md)) | চাবি শুধু দরকারি ধাপে, হ্যাশ মিলিয়ে বসানো, `persist-credentials: false` |
| Windows অ্যাপ (খরচ) | রিয়েল-টাইম পাহারার ৫ সেকেন্ডের প্রশ্নে জানালা খোলা অবস্থায় এক কোরের ২% CPU | CI-এর CPU মাপ (রান ১) | সার্ভার যাচাই এক প্রসেস দেখে, পাতা বদলায় শুধু বদল হলে; রান ২-এ ০.২৯% |
| Windows স্ক্যান | ফিড বন্ধ বা পুরনো হলেও স্ক্যান কিছু বলত না; পরিচিত ম্যালওয়্যারের সাথে মেলানো হয়েছে কিনা বোঝা যেত না | দিন ৩০-এর লঞ্চ-প্রস্তুতি (এখনো পাবলিক কী নেই, তাই প্রতিটা স্ক্যানই তালিকা ছাড়া) | স্টার্টআপ অডিটের নিচে এক লাইনে জানায়; ২টি নতুন টেস্ট |
| Windows সার্ভিস | চারটা সংযোগ একসাথে খোলা থাকলেই সার্ভিস আর উত্তর দিত না, অথচ "চলছে" দেখাত, তাই Windows আবার চালুও করত না | একটা টেস্ট একবার ফেল করায় কারণ খোঁজা (সিদ্ধান্ত ০৫০) | চারটা দরজা, ১৬ জন পর্যন্ত, আর ভাঙলে সত্যিই শেষ হওয়া; ২টি টেস্ট আর CI-তে `Test-ManyClients.ps1`, `Test-PipeTaken.ps1` |

## চালানো

```
cd windows && dotnet test Nirapotta.Windows.slnx -c Release
cd android && ./gradlew test
python3 tools/android_e2e.py --app <release.apk> --fixture <testapp-fakemfs-debug.apk> --risky <testapp-riskyaccess-debug.apk> --sensor <testapp-sensoruse-debug.apk> --data <testapp-datause-debug.apk>   # এমুলেটর বা ফোন, adb দিয়ে
```

সূত্র: [AMTSO drive-by download check](https://www.amtso.org/feature-settings-check-drive-by-download/), [AMTSO compressed malware check](https://www.amtso.org/feature-settings-check-download-of-compressed-malware/), [AMTSO desktop phishing page](https://www.amtso.org/check-desktop-phishing-page/); SikkahBot-এর বিবরণ: Cyble CRIL, ২৮ আগস্ট ২০২৫ (docs/AEGIS_GUARD_MVP_PLAN.md-এ উদ্ধৃত)।
