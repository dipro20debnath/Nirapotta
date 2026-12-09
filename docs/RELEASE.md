# রিলিজ: সাইন করা থেকে দোকান পর্যন্ত (দিন ১৩)

চাবিগুলো (Android upload key, Windows কোড-সাইনিং সার্টিফিকেট) **শুধু রক্ষণাবেক্ষণকারীর কাছে** থাকে। Claude বা repo কখনো চাবি দেখে না; CI শুধু GitHub secret থেকে নেয়।

## Android → Google Play

### ১. Upload key (একবারই)

Google Play App Signing-এ আসল "app signing key" Google রাখে; আমরা শুধু একটা **upload key** দিয়ে AAB সাইন করে পাঠাই। Upload key হারালে Play Console থেকে নতুন key নিবন্ধন করা যায় (অ্যাপ হারায় না), কিন্তু ফাঁস হলে সঙ্গে সঙ্গে বদলাতে হবে।

নিজের কম্পিউটারে (JDK-এর `keytool` লাগবে; Android Studio-র সাথে আসে):

```
keytool -genkeypair -v -keystore nirapotta-upload.jks -alias upload -keyalg RSA -keysize 4096 -validity 9125
```

পাসওয়ার্ড শক্ত দাও, পাসওয়ার্ড ম্যানেজারে রাখো, আর `.jks` ফাইলের একটা কপি অফলাইনে (USB) রাখো।

### ২. GitHub secret (চারটা)

repo → **Settings → Secrets and variables → Actions → New repository secret**:

| নাম | মান |
|---|---|
| `NIRAPOTTA_UPLOAD_KEYSTORE_BASE64` | `.jks` ফাইলের base64। Windows PowerShell: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("nirapotta-upload.jks")) \| Set-Clipboard` |
| `NIRAPOTTA_UPLOAD_STORE_PASSWORD` | keystore-এর পাসওয়ার্ড |
| `NIRAPOTTA_UPLOAD_KEY_ALIAS` | `upload` |
| `NIRAPOTTA_UPLOAD_KEY_PASSWORD` | key-এর পাসওয়ার্ড (keytool আলাদা না চাইলে একই) |

### ৩. AAB বানানো

**Actions → Android release (Play) → Run workflow**। টেস্ট চালিয়ে `bundleRelease` বানায়, যাচাই করে যে AAB debug key দিয়ে নয় বরং upload key দিয়ে সাইন হয়েছে, তারপর artifact `Nirapotta-play-aab-N` দেয় (AAB + R8 mapping; mapping AAB-এর ভেতরেও থাকে, Play নিজে নেয়)। `versionCode` = workflow-এর run নম্বর, তাই প্রতিবার বাড়ে।

নিজের কম্পিউটারে বানাতে চাইলে `android/signing.properties` (gitignored) লেখো:

```
storeFile=/full/path/nirapotta-upload.jks
storePassword=...
keyAlias=upload
keyPassword=...
```

তারপর `./gradlew :app:bundleRelease -Pnirapotta.versionCode=2`।

### ৪. আগে ফোনে R8 বিল্ড পরীক্ষা

Release বিল্ডে R8 কোড ছোট করে (৩৬ MB → ~৩ MB)। এতে কখনো কখনো কিছু ভাঙে, যা শুধু চালালে বোঝা যায়। তাই প্রতিটি CI run একটা **`Nirapotta-android-release-test-apk`** দেয়: একই release বিল্ড, debug key দিয়ে সাইন করা, ফোনে সরাসরি ইনস্টল করা যায়। Play-তে পাঠানোর আগে এটা দিয়ে অনবোর্ডিং, স্ক্যান, ডামি bKash ধরা, নোটিফিকেশন আর লগ এক্সপোর্ট একবার চালিয়ে দেখো। (debug APK থাকলে আগে মুছতে হবে, কারণ দুটোর সই আলাদা।)

### ৫. Play Console

প্রথমবার দরকার: অ্যাকাউন্ট (personal, $25, পরিচয় যাচাই), অ্যাপ তৈরি (নাম, ভাষা বাংলা, ফ্রি), তারপর **Policy → App content**-এর সব ফর্ম ([PLAY_DECLARATIONS.md](PLAY_DECLARATIONS.md)), দোকানের লেখা (`fastlane/metadata/android/`), স্ক্রিনশট, আর **Testing → Closed testing**-এ AAB। ১৩ নভেম্বর ২০২৩-এর পরে খোলা personal অ্যাকাউন্টে production-এ যেতে আগে অন্তত ১২ জন টেস্টারকে টানা ১৪ দিন closed test-এ রাখতে হয় (পরিকল্পনার দিন ১৬)।

প্যাকেজ নাম `io.github.dipro20debnath.nirapotta`: প্রথম আপলোডের পরে আর বদলানো যায় না।

Target API: ৩১ আগস্ট ২০২৬ থেকে Play-তে নতুন অ্যাপ আর আপডেটকে Android 16 (API 36) target করতে হয় ([developer.android.com](https://developer.android.com/google/play/requirements/target-sdk), ২২ নভেম্বর ২০২৬-এ মেলানো)। অ্যাপ API 36 target করে (compileSdk 37), তাই এখন কিছু বদলাতে হবে না। API 37 (Android 17) সম্ভবত ২০২৭-এর আগস্টে বাধ্যতামূলক হবে; Google এখনো ঘোষণা করেনি।

## Windows → GitHub release

### ১. সার্টিফিকেট

Certum **Open Source Code Signing in the Cloud** (shop.certum.eu; লেখার সময় দাম €৪৯ net, কেনার আগে দোকানে দেখে নাও)। CA/B Forum-এর নিয়মে চাবি হার্ডওয়্যারে (HSM) থাকে; Certum-এর ক্ষেত্রে ক্লাউডে, **SimplySign** মোবাইল অ্যাপ আর **SimplySign Desktop** দিয়ে ব্যবহার করা হয়। ওপেন-সোর্স সার্টিফিকেটে পরিচয় যাচাই লাগে (পরিচয়পত্র, প্রজেক্টের লিংক); কয়েক দিন লাগতে পারে। Certum জানিয়েছে মার্চ ২০২৬ থেকে code-signing সার্টিফিকেটের মেয়াদ ছোট হয়েছে, তাই প্রতি বছরের মতো নবায়ন ধরে রাখো।

সৎভাবে: সই করলে "Unknown publisher"-এর জায়গায় নাম দেখাবে আর আমাদের নিজেদের যাচাই (WinVerifyTrust) "Valid" বলবে। কিন্তু **SmartScreen-এর সতর্কতা সঙ্গে সঙ্গে যায় না**; Microsoft সার্টিফিকেট আর ফাইলের "সুনাম" জমা হলে ধীরে ধীরে কমে।

### ২. সই করা (নিজের কম্পিউটারে, দিন ২৭-এ এক কমান্ডে)

লাগবে: .NET 10 SDK, Inno Setup 6 বা 7, Windows SDK-এর signing tools (signtool), আর SimplySign Desktop-এ লগইন (মোবাইলের কোড দিয়ে; সার্টিফিকেট তখন `Cert:\CurrentUser\My`-তে দেখা যায়)। thumbprint দেখতে: `Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Format-List Subject, Thumbprint, NotAfter`।

```
powershell -ExecutionPolicy Bypass -File windows\release\Build-Nirapotta.ps1 -Arch x64 -Version 1.0.0 -Setup -SignThumbprint <thumbprint>
powershell -ExecutionPolicy Bypass -File windows\release\Build-Nirapotta.ps1 -Arch arm64 -Version 1.0.0 -Setup -SignThumbprint <thumbprint>
```

একবারে যা হয়: অ্যাপ আর সার্ভিস বানানো → দুটো exe আর তিনটা PowerShell স্ক্রিপ্ট সাইন (SHA-256, `time.certum.pl` timestamp; টাইমস্ট্যাম্প সার্ভার সাড়া না দিলে ৩ বার চেষ্টা) → প্রতিটা সই যাচাই → সই করা ফাইলের ওপর `SHA256SUMS.txt` → সেই সই করা ফাইল দিয়ে setup বানানো, যেখানে Inno Setup নিজে uninstaller (`unins000.exe`) আর setup প্রোগ্রাম একই সার্টিফিকেটে সাইন করে → setup-এর সই যাচাই। ফল: `dist\Nirapotta\` (zip করার ফোল্ডার), `dist-setup\Nirapotta-Setup-1.0.0-x64.exe` আর তার `.sha256`। শুধু আগে বানানো ফোল্ডার সাইন করতে চাইলে `Sign-Nirapotta.ps1 -Folder <ফোল্ডার> -Thumbprint <thumbprint>` এখনো চলে।

CI-তে পরীক্ষা: Windows workflow-এর "Signed build, setup and uninstaller" ধাপ প্রতি push-এ ঠিক এই কমান্ড চালায়, রানারেই বানানো একটা ফেলে-দেওয়া পরীক্ষার সার্টিফিকেট দিয়ে (শুধু সেই রানারে বিশ্বস্ত, শেষে মোছা, সই করা কিছুই upload হয় না)। তারপর সই করা setup ইনস্টল করে দেখে: exe, স্ক্রিপ্ট, setup আর ইনস্টল হওয়া uninstaller সব সই করা আর Certum-এর সার্ভারে timestamp করা, checksum মেলে, uninstaller সব মুছে দেয়। তাই আসল সার্টিফিকেট এলে বাকি থাকে শুধু ওপরের কমান্ড।

Timestamp থাকায় সার্টিফিকেটের মেয়াদ শেষ হলেও পুরনো সই বৈধ থাকে। CI নিজে আসল সই করে না: SimplySign প্রতিবার মোবাইলের কোড চায়, আর চাবির নিয়ন্ত্রণ রক্ষণাবেক্ষণকারীর হাতে থাকাই নিরাপদ।

### ৩. setup প্রোগ্রাম আর GitHub release (দিন ১৬, হালনাগাদ দিন ২৮)

`windows/release/Build-Nirapotta.ps1` একবারে বানায় self-contained অ্যাপ ও সার্ভিস, zip-এর ফোল্ডার (PowerShell ইনস্টলারসহ), আর `-Setup` দিলে Inno Setup দিয়ে `Nirapotta-Setup-<version>-<x64|arm64>.exe`। CI প্রতি push-এ দুটো setup বানায় (`Nirapotta-windows-setup` artifact)। আসল Windows-এ CI এগুলো পরীক্ষা করে: script install-এর ওপর আপডেট, Settings > Apps-এ নাম আর সংস্করণ, Start menu, সার্ভিসের path quote করা কিনা, restart-on-failure, `/REMOVEDATA` দিয়ে আনইনস্টলের পর কিছু থেকে যায় কিনা, রিসেট চিহ্ন (ইভেন্ট ১০০১), নতুন ইনস্টলে ভুল "tampered" সতর্কতা নেই, আর `/REMOVEDATA` ছাড়া রেকর্ড থেকে যায়।

প্রকাশ: GitHub → Actions → **Windows release** → Run workflow → version। ভার্সনে `-` থাকলে (যেমন `1.0.0-rc.1`) pre-release, না থাকলে (`1.0.0`) সাধারণ release। প্রথমে **dry run** চালু রেখে চালাও: দুটো setup, দুটো zip, `SHA256SUMS.txt` আর পূরণ করা `RELEASE_NOTES.md` run-এর artifact-এ আসে, কিছু প্রকাশ হয় না। ঠিক থাকলে dry run বন্ধ করে আবার চালাও: `windows-v<version>` tag আর release তৈরি হয়; নোট আসে `windows/release/RELEASE_NOTES.md` থেকে (দিন ২৮-এ হালনাগাদ: এখনকার সব ফিচার, CI বিল্ড সইহীন বলে স্পষ্ট লেখা)।

প্রকাশের আগে মিলিয়ে নাও:

1. ~~রিপোজিটরি public~~ (৯ ডিসেম্বর ২০২৬-এ হয়েছে), নইলে কেউ release নামাতে, নোটের লিংক (ইউজার গাইড, প্রাইভেসি পলিসি, Issues, SECURITY.md) খুলতে, বা থ্রেট-লিস্ট পেতে পারবে না (ড্যাশবোর্ডের u29)। public করার আগের যাচাই আর কী বদলাবে: [PUBLIC_REPO_CHECK.md](PUBLIC_REPO_CHECK.md)।
2. থ্রেট ফিডের দুটো secret (`FEED_SIGNING_KEY`, `ABUSECH_AUTH_KEY`) বসানো আর **Threat feed** workflow অন্তত একবার সফল; নইলে অ্যাপের লিংক যাচাই আর পরিচিত-ম্যালওয়্যার চেক তালিকা ছাড়া চলবে (অ্যাপ সেটা লিখে জানায়)।
3. সই করা release চাইলে: CI নয়, নিজের কম্পিউটারে `-SignThumbprint` দিয়ে বানানো ফাইল (অংশ ২), আর নোটের ধাপ ২ বদলে "সই করা" লিখে GitHub-এর ওয়েবে release তৈরি করে ফাইলগুলো যোগ করা; `SHA256SUMS.txt` তখন সই করা ফাইলের ওপর আবার বানাতে হবে (`Get-FileHash`)।

সার্টিফিকেট আসার পর: CI-এর artifact নয়, নিজের কম্পিউটারে ওপরের `-SignThumbprint` কমান্ডে বানানো ফাইলগুলো release-এ দাও (অংশ ২)।

হাতে চালাতে চাইলে (নিজের কম্পিউটারে): `powershell -ExecutionPolicy Bypass -File windows\release\Build-Nirapotta.ps1 -Arch x64 -Version 0.1.0-beta.1 -Setup` (Inno Setup 6 বা 7 লাগে, jrsoftware.org)। Silent ইনস্টল: `Nirapotta-Setup-….exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`; silent আনইনস্টল: `"C:\Program Files\Nirapotta\unins000.exe" /VERYSILENT [/REMOVEDATA]`।
