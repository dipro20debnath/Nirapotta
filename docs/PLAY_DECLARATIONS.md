# Google Play: App content-এর উত্তর (দিন ১৩)

Play Console → **Policy and programs → App content**-এর ফর্মগুলোর জন্য প্রস্তুত উত্তর। ইংরেজি অংশ সরাসরি কপি করা যায়। প্রতিটা উত্তর অ্যাপ এখন যা করে তার সাথে মেলে (০.১, ইন্টারনেট পারমিশন নেই); দিন ১৭-এ লিংক যাচাই এলে Data safety আবার দেখতে হবে।

শেষ যাচাই: ১৬ নভেম্বর ২০২৬। Play-এর ফর্ম মাঝে মাঝে বদলায়; জমা দেওয়ার দিন প্রশ্নগুলো মিলিয়ে নিও।

## Privacy policy

URL: `https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/PRIVACY_POLICY.md` (দুই অ্যাপের ভেতরেও এই লিংক আছে)। **জমার আগে পলিসিতে যোগাযোগের ইমেইল বসাতে হবে** (তোমার কাজ u06); Play ঠিকানা ছাড়া পলিসি মানবে না বলে ধরে নাও।

## Data safety

Google-এর সংজ্ঞায় শুধু ফোনের ভেতরে প্রক্রিয়া হওয়া, বাইরে না যাওয়া ডেটা "collected" নয়। Nirapotta (Android ০.১) কিছুই বাইরে পাঠায় না (ইন্টারনেট পারমিশনই নেই), কোনো SDK বা অ্যানালিটিক্সও নেই। তাই:

| প্রশ্ন | উত্তর |
|---|---|
| Does your app collect or share any of the required user data types? | **No** |
| Is all of the user data collected by your app encrypted in transit? | (প্রযোজ্য নয়, কারণ কিছু সংগ্রহ হয় না) |
| Do you provide a way for users to request that their data is deleted? | (প্রযোজ্য নয়) ফোনের ডেটা অ্যাপ মুছলেই মুছে যায় |

বিস্তারিত ব্যাখ্যা চাইলে (ফর্মে নোট রাখার জায়গা থাকলে):

> Nirapotta reads the list of installed apps, their signing certificates and granted capabilities, and a few device settings, only on the device, to detect fake banking apps and stalkerware. Nothing is transmitted off the device: the app has no INTERNET permission and contains no third-party SDKs. Exported logs are written only to a location the user picks.

## Permissions declaration: QUERY_ALL_PACKAGES

Play-এর নিয়মে "antivirus apps" অনুমোদিত কাজের তালিকায় আছে, শর্ত হলো অ্যাপের মূল কাজই ইনস্টল করা অ্যাপ যাচাই করা। ফর্মে লিখিত কারণ চায়; তৃতীয় পক্ষের গাইড বলে কখনো ছোট ভিডিওও চায়, আর রিভিউতে কয়েক সপ্তাহ লাগতে পারে। **ভিডিও লাগলে:** ফোনের স্ক্রিন রেকর্ড, ৩০–৬০ সেকেন্ড: অ্যাপ খোলা → সম্মতি → "এখন স্ক্যান করুন" → ডামি bKash-কে "সম্ভাব্য ভুয়া" দেখানো → অ্যাপের তালিকায় উৎস আর সার্টিফিকেট।

Core feature: **Antivirus / security: scanning installed apps for malware and fraud**

> Nirapotta is a security app for users in Bangladesh. Its core feature is scanning every installed app to detect (1) fake mobile-money and banking apps that imitate bKash, Nagad, Rocket and banks, by comparing app names, package names, installer source and signing certificates with the genuine apps; (2) known stalkerware, by matching package names and certificate fingerprints against the public Echap indicator list; and (3) apps holding dangerous capabilities (Accessibility, device admin, notification access, SMS, overlay) that scammers use to steal PINs and one-time passwords. A fake app can have any package name, so the scan must see all installed apps; a fixed <queries> list cannot find them. The scan runs only after the user's explicit consent, all processing happens on the device, and the app list is never transmitted (the app has no INTERNET permission).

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

স্ক্রিনশট (তোমার কাজ, দিন ১৫-এর ডিজাইনের পরে): ফোনের অন্তত ২টা, ১০৮০×১৯২০-এর কাছাকাছি; হোম (স্কোর), অ্যাপের তালিকা, ভুয়া bKash সতর্কতা, অনবোর্ডিংয়ের সম্মতির পাতা।
