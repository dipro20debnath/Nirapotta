# রিপোজিটরি public করার আগে যাচাই (দিন ২৯)

**হালনাগাদ:** রিপো ৯ ডিসেম্বর ২০২৬-এ public হয়েছে। `tools/check_public_links.py` চালিয়ে দেখা গেছে, লগইন ছাড়া সব দরকারি লিংক খোলে (200); শুধু থ্রেট ফিডের লিংক এখনো 404, কারণ ফিডের secret বসানো হয়নি।

২২ নভেম্বর ২০২৬-এ পুরো ইতিহাস (১০৪টি commit, সব branch) দেখা হয়েছে। সিদ্ধান্ত তোমার (ড্যাশবোর্ডের u29); এখানে শুধু তথ্য।

## কী দেখা হয়েছে আর কী পাওয়া গেছে

| কী খোঁজা হয়েছে | কীভাবে | ফল |
|---|---|---|
| প্রাইভেট চাবি, টোকেন (GitHub, Google, AWS, Slack, OpenAI ধরনের), কোডে লেখা পাসওয়ার্ড | সব commit-এর পুরো diff (`git log --all -p`) প্যাটার্ন মিলিয়ে | **কিছু নেই।** একমাত্র মিল `RUNNING.md`-এর নির্দেশনার লাইন, যেখানে `-----BEGIN PRIVATE KEY-----` কথাটা লেখা আছে, কোনো চাবি নয় |
| চাবি বা সার্টিফিকেটের ফাইল (`.jks`, `.keystore`, `.p12`, `.pfx`, `.pem`, `.env`, `signing.properties`, `google-services.json`) | ইতিহাসে কখনো যোগ হওয়া সব ফাইলের নাম | **কোনোটাই কখনো commit হয়নি।** `.gitignore`-এ এখন `*.pem` আর `.env`-ও আছে, যাতে ফিডের চাবি ভুল করে রিপোর ফোল্ডারে বানালেও commit না হয় |
| ব্যক্তিগত তথ্য | ফাইলে ইমেইল আর বাংলাদেশি ফোন নম্বরের প্যাটার্ন | ফোন নম্বর সব নকল (`01700000000`, `01300000000`); ইমেইল শুধু `example`-এর বা পরীক্ষার |
| লেখক | সব commit-এর author আর committer | ১০৪টিই `dipro20debnath`; কোনো co-author বা অন্য লেখক নেই। **জেনে রাখো:** public হলে commit-এ লেখা ইমেইলটাও (`diprodebnath200@…`) সবাই দেখতে পাবে, এটাই git-এর নিয়ম |
| বড় ফাইল | ইতিহাসের সবচেয়ে বড় blob | সবচেয়ে বড়টি ১৬৬ KB (দোকানের স্ক্রিনশট); পুরো রিপো প্রায় ১৩.৫ MB |
| Workflow-এর নিরাপত্তা | ছয়টি workflow-এর trigger, permission, secret | `pull_request_target` নেই; secret শুধু হাতে চালানো বা সময়মতো চলা workflow-এ, যা অন্যের pull request চালাতে পারে না; সবখানে ডিফল্ট permission `contents: read` |

## এই যাচাইয়ে যা শক্ত করা হলো

- **Secret শুধু যে ধাপের দরকার, সেই ধাপে।** আগে Threat feed আর Android release-এ চাবিগুলো পুরো job-এর সব ধাপ দেখতে পেত (checkout, Gradle, টেস্টসহ)। এখন ফিডের সই করার চাবি শুধু "Build, sign and verify" ধাপে, abuse.ch-এর চাবি শুধু ডাউনলোডের ধাপে। Upload key-এর পাসওয়ার্ড পায় শুধু AAB বানানোর ধাপ; টেস্ট চলে চাবি ছাড়া, আলাদা ধাপে।
- **`persist-credentials: false`** দেওয়া হয়েছে যে তিনটি workflow-এ secret বা লেখার অনুমতি আছে, সেগুলোর checkout-এ। তাতে GitHub-এর টোকেন `.git/config`-এ থেকে যায় না, যেখান থেকে বিল্ডের যেকোনো ধাপ পড়তে পারত।
- **ফিডের job-এ `cryptography` এখন নির্দিষ্ট সংস্করণে আর SHA-256 হ্যাশ মিলিয়ে** বসে (`tools/requirements-feed.txt`: cryptography 50.0.2, cffi 2.1.1, pycparser 3.12; হ্যাশ pypi.org থেকে)। PyPI-তে কেউ প্যাকেজ বদলে দিলেও pip সেটা বসাবে না, তাই চাবি থাকা job-এ অচেনা কোড চলবে না। এখানে hash-checking মোডে বসিয়ে ফিডের ৮টি টেস্ট পাস।

## Public হলে যা বদলাবে

- **যা চালু হবে:** প্রাইভেসি পলিসির লিংক (Play-এর জন্য জরুরি), Windows-এর থ্রেট-লিস্ট ডাউনলোড, GitHub Release থেকে setup নামানো, ইউজার গাইড আর SECURITY.md-এর লিংক।
- **CI খরচ:** public রিপোতে GitHub-এর সাধারণ runner বিনামূল্যে ([GitHub Docs](https://docs.github.com/en/billing/managing-billing-for-github-actions/about-billing-for-github-actions))। এখন private রিপোতে প্রতিটি রান তোমার অ্যাকাউন্টের মিনিট খরচ করে।
- **Private vulnerability reporting (u18)** শুধু public রিপোতেই চালু করা যায় ([GitHub Docs](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/configure-vulnerability-reporting/configuring-private-vulnerability-reporting-for-a-repository)); তাই u18 এখন u29-এর ওপর নির্ভর করে।
- **৬০ দিনের নিয়ম:** public রিপোতে ৬০ দিন কোনো কাজ (activity) না হলে GitHub নির্ধারিত সময়ের workflow নিজে থেকে বন্ধ করে দেয় ([GitHub Docs](https://docs.github.com/en/actions/reference/usage-limits-billing-and-administration))। তখন Threat feed প্রতিদিন আর চলবে না। ফিরিয়ে আনতে: Actions → Threat feed → **Enable workflow**। একটা commit-ও ঘড়ি নতুন করে শুরু করে। অ্যাপ তখনো পুরনো তালিকা রাখে (পুরনো খারাপ হ্যাশ খারাপই থাকে), আর আজ থেকে Windows-এর লিংক যাচাই স্পষ্ট বলে, তালিকাটা কোন তারিখের আর এরপর হালনাগাদ হয়নি।
- **অন্যের pull request:** যে কেউ কোড কপি (fork) করে pull request পাঠাতে পারবে (লাইসেন্স GPL-3.0)। তাদের workflow secret পায় না। তবু Settings → Actions → General → "Fork pull request workflows"-এ সবচেয়ে কড়া বিকল্পটা (বাইরের সবার জন্য অনুমোদন লাগবে) বেছে নেওয়া নিরাপদ।

## কীভাবে করবে (ঠিক করলে)

1. GitHub → repo → **Settings → General** → একদম নিচে "Danger Zone" → **Change repository visibility → Make public**।
2. **Settings → Advanced Security** (বা "Code security") → **Private vulnerability reporting → Enable** (u18)।
3. **Settings → Actions → General → Fork pull request workflows** → বাইরের সবার জন্য অনুমোদন।
4. আমাকে জানাও: আমি `python3 tools/check_public_links.py` চালাব। এটা দুই অ্যাপের পলিসির লিংক, ফিড, গাইড, SECURITY.md, Issues আর Releases লগইন ছাড়া (অচেনা মানুষ যেভাবে দেখে) খুলে দেখে। private থাকা অবস্থায় সবগুলো 404 দেয় (৯ ডিসেম্বর ২০২৬-এ যাচাই করা)।

জেনে রাখো: রিপোর ডিফল্ট branch-এর নাম এখন `ccr-c99941eb-o44sz7` (আমার কাজের branch)। অ্যাপের লিংকগুলো `blob/HEAD` ব্যবহার করে, তাই নাম যাই হোক কাজ করবে। পরে `main` নাম দিতে চাইলে আগে আমাকে বলো, কারণ আমি এই branch-এই push করি।

Public না করতে চাইলে বিকল্প: প্রাইভেসি পলিসি আর থ্রেট-লিস্টের জন্য আলাদা ছোট public repo (বা নিজের ওয়েবসাইট)। তখন দুই অ্যাপের পলিসির লিংক, `FeedUpdater.FeedUrl` আর feed workflow বদলাতে হবে; বললে আমি করে দেব।
