# নিজের ফোন আর কম্পিউটারে চালিয়ে দেখা

প্রতিবার GitHub-এ push হলে CI নিজে থেকে দুটো জিনিস বানায়: Android-এর জন্য একটা APK, আর Windows-এর জন্য একটা zip ফোল্ডার। তোমাকে কিছু build করতে হবে না, শুধু ডাউনলোড করে ইনস্টল।

## ধাপ ০: ডাউনলোড (দুটোর জন্য একই)

1. ব্রাউজারে GitHub-এ লগইন করো (artifact ডাউনলোড করতে লগইন লাগে)।
2. যাও: https://github.com/dipro20debnath/Nirapotta/actions
3. বাঁ দিক থেকে **Android** বা **Windows** বেছে নাও, তারপর ওপরের সবুজ ✓ চিহ্নের run-টায় ক্লিক করো।
4. পাতার নিচে **Artifacts** অংশে:
   - Android: **Nirapotta-android-debug-apk**
   - Windows: **Nirapotta-windows-x64**
5. ক্লিক করলে একটা `.zip` নামবে। Artifact ৯০ দিন পর্যন্ত থাকে।

## Android ফোনে

**লাগবে:** Android 10 বা নতুন ফোন।

1. ফোনে সরাসরি GitHub খুলে zip নামাও, অথবা কম্পিউটারে নামিয়ে USB/Google Drive দিয়ে ফোনে নাও।
2. **Files** অ্যাপে zip-টা খোলো (Extract)। ভেতরে `Nirapotta-debug-xxxxxxx.apk`।
3. APK-তে ট্যাপ করো। প্রথমবার Android বলবে "এই উৎস থেকে অ্যাপ ইনস্টলের অনুমতি নেই" → **Settings** → **Allow from this source** চালু করো → ফিরে এসে **Install**।
4. **Play Protect** সতর্ক করতে পারে ("Unsafe app blocked" বা "অচেনা ডেভেলপার")। এটা স্বাভাবিক, কারণ debug build Play-তে নেই আর সাইন করা নেই। **More details → Install anyway** চাপো।
5. ইনস্টল শেষে **Files**-কে দেওয়া "Allow from this source" অনুমতিটা আবার বন্ধ করে দাও। আমাদের অ্যাপ নিজেই এই সেটিং-কে ঝুঁকি হিসেবে ধরবে।

**নতুন build এলে:** একইভাবে নতুন APK ইনস্টল করো; আগের ডেটা থেকে যায়।
**মুছতে:** অ্যাপ আইকন চেপে ধরে **Uninstall**।

> বাংলাদেশে এখনো Google-এর ডেভেলপার ভেরিফিকেশন বাধ্যতামূলক হয়নি (প্রথমে ব্রাজিল, ইন্দোনেশিয়া, সিঙ্গাপুর, থাইল্যান্ডে, ৩০ সেপ্টেম্বর ২০২৬ থেকে; বিশ্বব্যাপী ২০২৭-এ)। তাই এখন সাইডলোড কাজ করে। ২০২৭-এ বাংলাদেশে চালু হলে আমাদের প্যাকেজ নাম ভেরিফাই করা Play অ্যাকাউন্টে নিবন্ধিত থাকতে হবে (দিন ১৩-এর কাজ)।

### যা দেখার কথা (০.১)

1. "ধাপ ১ / ৩": স্বাগতম পাতা, শিল্ড, **শুরু করুন**।
2. ধাপ ২: ভাষা (বাংলা / English) আর সহজ মোড। ভাষা বদলালে পর্দা সঙ্গে সঙ্গে সেই ভাষায় চলে যায়, তুমি একই ধাপে থাকো। সহজ মোডে লেখা বড় হয়।
3. ধাপ ৩: আমরা কী দেখি, কী দেখি না; **সম্মত** আর **না** দুটো সমান বোতাম।
4. হোম: শিল্ড, "এখনো স্ক্যান হয়নি", বন্ধ স্ক্যান বোতাম (দিন ৪-এ চালু হবে)। "না" বাছলে হোমে লেখা থাকে স্ক্যান বন্ধ, আর **সম্মতির পাতা আবার দেখুন**।
5. অ্যাপ বন্ধ করে আবার খুললে অনবোর্ডিং আর আসে না।

## Windows কম্পিউটারে

**লাগবে:** Windows 10 বা 11 (64-bit), Administrator অ্যাকাউন্ট। .NET আলাদা করে ইনস্টল করতে হবে না; সব zip-এর ভেতরে আছে (প্রায় ১০০ MB)।

1. `Nirapotta-windows-x64.zip` ডাউনলোড করে **Extract All** করো (যেমন `Downloads\Nirapotta`)।
2. ফোল্ডারে **Install.cmd**-এ ডাবল-ক্লিক।
   - **SmartScreen** দেখাতে পারে "Windows protected your PC" → **More info → Run anyway**। আমরা এখনো কোড সাইন করিনি (দিন ১৩-এ সার্টিফিকেট অর্ডার, দিন ২৭-এ সাইন)।
   - UAC জিজ্ঞেস করবে "Do you want to allow this app to make changes?" → **Yes**। সার্ভিস বসাতে Administrator লাগে।
3. নীল PowerShell জানালায় শেষে লেখা আসবে `Nirapotta installed ... The service is running.` জানালাটা বন্ধ করো।
4. **Start মেনু → Nirapotta** খোলো।

### যা দেখার কথা (০.১)

1. প্রথমবার: ৩ ধাপের অনবোর্ডিং (স্বাগতম → ভাষা ও সহজ মোড → কী দেখি/দেখি না, **সম্মত** / **না**)।
2. মূল জানালার নিচে: **"পর্যবেক্ষণ সার্ভিস চলছে · সংস্করণ 0.1.0 · ১টি ইভেন্ট রেকর্ড হয়েছে"**। প্রতিবার সার্ভিস চালু বা বন্ধ হলে সংখ্যাটা বাড়ে। "সার্ভিস চলছে না" দেখালে নিচের যাচাই চালাও।
3. সিস্টেম Dark mode-এ থাকলে অ্যাপও অন্ধকার রঙে আসে।

### সব ঠিক আছে কি না যাচাই

Start মেনুতে **PowerShell** খুলে চালাও:

```powershell
powershell -ExecutionPolicy Bypass -File "C:\Program Files\Nirapotta\Test-Nirapotta.ps1"
```

তিনটি `[OK  ]` লাইন আসার কথা: সার্ভিস চলছে, pipe উত্তর দিচ্ছে, ডেটা ফোল্ডার সাধারণ ইউজারের জন্য বন্ধ। কোনোটা `[FAIL]` হলে পুরো লেখাটা কপি করে আমাকে পাঠাও।

**Windows-এর নিজস্ব জায়গায় দেখতে চাইলে:** `services.msc` খুলে **Nirapotta Security Monitor** খোঁজো, Status হবে Running, Startup type Automatic।

### মুছে ফেলা

zip ফোল্ডারের **Uninstall.cmd**-এ ডাবল-ক্লিক → **Yes**। রেকর্ড করা ইভেন্ট `C:\ProgramData\Nirapotta`-তে থেকে যায়; সেটাও মুছতে Administrator PowerShell-এ:

```powershell
& "$env:ProgramFiles\Nirapotta\Uninstall-Nirapotta.ps1" -RemoveData
```

(ফাইলটা Program Files থেকে মুছে গেলে zip ফোল্ডার থেকেই চালাও।)

## সমস্যা হলে আমাকে কী পাঠাবে

- কোন ধাপে আটকেছ, আর পর্দার ছবি (screenshot)।
- Windows: `Test-Nirapotta.ps1`-এর পুরো লেখা।
- Android: ফোনের মডেল আর Android সংস্করণ (Settings → About phone)।

## নিজে build করতে চাইলে (ঐচ্ছিক)

- Android: Android Studio (সর্বশেষ সংস্করণ) দিয়ে `android/` ফোল্ডার খোলো → **Run ▶**। ফোনে USB debugging চালু করে ফোন জুড়ে দিলে সরাসরি ফোনে চলবে।
- Windows: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) বসাও, তারপর `windows` ফোল্ডারে `dotnet run --project src/Nirapotta.App`। সার্ভিস ছাড়া চালালে অ্যাপ "সার্ভিস চলছে না" দেখাবে; সেটা স্বাভাবিক।
