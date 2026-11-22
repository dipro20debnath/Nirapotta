# Google Play: production access-এর আবেদন (দিন ৩০)

২২ নভেম্বর ২০২৬-এ মেলানো। Personal ডেভেলপার অ্যাকাউন্ট (১৩ নভেম্বর ২০২৩-এর পরে খোলা) production-এ যাওয়ার আগে:

- **Closed test-এ অন্তত ১২ জন টেস্টার, আবেদনের আগের টানা ১৪ দিন opt-in থাকা অবস্থায়।** আবেদনের দিনেও তারা opt-in থাকতে হবে। ([Play Console Help](https://support.google.com/googleplay/android-developer/answer/14151465?hl=en))
- আবেদন: Play Console → Dashboard → **Apply for production**। তিন ভাগে প্রশ্ন: closed test নিয়ে, অ্যাপ নিয়ে, production-এর প্রস্তুতি নিয়ে।
- রিভিউ সাধারণত ৭ দিনের মধ্যে, বলে কিছু তৃতীয় পক্ষের গাইড ([Liquid Web](https://www.liquidweb.com/?p=449561)); Google নিজে নির্দিষ্ট সময় বলেনি। ফিরিয়ে দিলে closed test একই টেস্টারদের নিয়ে আবার চলে।

**টাকা দিয়ে "১২ জন টেস্টার" কিনবেন না** (Fiverr-জাতীয় অফার): নিষ্ক্রিয় বা ভুয়া টেস্টার ধরা পড়লে আবেদন বাতিল হয়, আর অ্যাকাউন্টের ঝুঁকি। আসল মানুষ নিন: বন্ধু, পরিবার, সহপাঠী; [TESTERS.md](TESTERS.md)-এ টেস্টার খোঁজা আর কী পরীক্ষা করতে বলবেন তা আছে।

## কী লাগবে আবেদনের আগে

| কী | কোথায় | অবস্থা |
|---|---|---|
| প্রাইভেসি পলিসির খোলা URL | রিপো public, বা অন্য জায়গায় (u29) | বাকি |
| Data safety, content rating, target audience, ads, app access | [PLAY_DECLARATIONS.md](PLAY_DECLARATIONS.md) | উত্তর তৈরি |
| QUERY_ALL_PACKAGES ঘোষণা + ভিডিও | PLAY_DECLARATIONS.md; ভিডিও Android রান ৫৮ | ভিডিও YouTube-এ তোলা বাকি (u30) |
| দোকানের লেখা, স্ক্রিনশট, ফিচার গ্রাফিক, আইকন | `fastlane/metadata/android/` | তৈরি |
| সই করা AAB | Actions → **Android release (Play)** (upload key-এর secret লাগবে) | বাকি |
| ১২+ টেস্টার × ১৪ দিন | Closed testing track | বাকি |

## প্রশ্ন আর খসড়া উত্তর

Play-এর ফর্ম ইংরেজিতে; খসড়াও ইংরেজিতে। **`[ ]` চিহ্নিত জায়গা আপনার closed test-এর আসল তথ্য দিয়ে পূরণ করুন**; বানিয়ে লিখবেন না, Google টেস্টারদের আসল কার্যকলাপ দেখতে পায়। প্রশ্নের হুবহু ভাষা ফর্মে মিলিয়ে নিন, মাঝে মাঝে বদলায়।

### ১. About your closed test

**How easy was it to recruit testers for your app?**

> [Moderately easy / difficult.] I recruited [N] testers from [university classmates, family, a local community group]. Most use low-cost Android phones (Android [10–16]; brands: [Samsung, Xiaomi, Walton, Symphony, …]), which is the audience the app is built for. Some hesitated to install a security app that lists their installed apps, so I explained that everything runs on the phone and the app has no internet permission at all.

**Describe the engagement you received from testers during your closed test.**

> Over [14+] days, [N] testers opened the app [on average X times]; [N] ran at least one scan, [N] used the link and message check, and [N] turned on notifications for new-app warnings. Each tester was asked (docs/TESTERS.md) to scan on the first day and then weekly, to check that their genuine bKash, Nagad or Rocket app was not called fake, to paste a suspicious SMS or link into the link check, and to report any unexpected notification or battery drain. [Add any numbers you have from Play Console's statistics.]

**Provide a summary of the feedback that you received from testers. Include how you collected the feedback.**

> Feedback came through [a WhatsApp group / Google Form / in person] and the app's "copy diagnostics" button, which shares only versions, the phone model and rule IDs, never app names. Main points: [1. …] [2. …] [3. …]. [Example of the kind of item to report honestly: "Two testers found the consent page long", "One Xiaomi phone opened the wrong settings page from 'Fix in settings'".]

### ২. About your app

**Who is the intended audience of your app?**

> Adults in Bangladesh who use mobile financial services (bKash, Nagad, Rocket, Upay) and banking apps, especially first-time smartphone users and students targeted by fake "scholarship" or "update" APKs. The app is in Bengali and English, works fully offline, and is designed for low-cost phones and readers with little technical background (simple mode with larger text, TalkBack support).

**Describe how your app provides value to users.**

> It finds the scams that empty mobile-money accounts in Bangladesh: fake bKash/Nagad/bank apps installed from outside Play, sideloaded apps that hold Accessibility or SMS access (the method used by banking trojans such as SikkahBot), and known stalkerware. It checks links and whole SMS messages for look-alike company names and requests for PINs or OTPs, without opening them. Every finding says in plain Bengali what happened, why it matters and what to tap. All checks run on the device; the app has no internet permission, no ads, no account and no analytics.

**How many installs do you expect your app to have in your first year?**

> [Pick the honest range in the form, e.g. "1,000 – 10,000".] Distribution is through university groups and community organisations in Bangladesh; no paid advertising.

### ৩. Production readiness

**What changes did you make to your app based on what you learned during closed testing?**

> [List the real changes with version numbers, e.g. "1.0.1: shortened the consent page; fixed the settings page opened on Xiaomi phones".] Besides tester feedback, every build is tested automatically: unit and accessibility tests on 8 screens in 5 settings (Bengali and English, 200% text, dark, small phone), and an end-to-end test of the release build on an Android 14 emulator that installs a harmless fake-bKash app and an app with Accessibility, scans, and requires both warnings; it also measures the background check (26 ms of CPU per check).

**How did you decide that your app is ready for production?**

> [N] testers used it for [14+] days on [N] different phone models without a crash [check Play Console → Android vitals]; no tester's genuine bKash, Nagad or Rocket app was called fake [only if true]; the issues they reported are fixed in [version]; the store listing, Data safety form and QUERY_ALL_PACKAGES declaration match what the app does; and the privacy policy is public at [URL].

## পরে কী

- অনুমোদন এলে: Production → Create release → closed test-এর একই AAB প্রথমে, ধাপে ধাপে (staged rollout, যেমন ২০%)।
- না এলে: Google-এর কারণ পড়ে ঠিক করুন; closed test চলতে থাকে, আবার আবেদন করা যায়।
