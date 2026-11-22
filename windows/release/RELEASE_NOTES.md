**নিরাপত্তা (Nirapotta) for Windows {VERSION}**{KIND}

কম্পিউটারের নিরাপত্তা সেটিং দেখে, দরকারি কয়েকটা এক চাপে ঠিক করে দেয়, আর কেউ ঢোকার চেষ্টা করলে বা গোপনে কিছু বদলালে সঙ্গে সঙ্গে জানায়। সব যাচাই এই কম্পিউটারেই হয়; Microsoft Defender-এর পাশে কাজ করে, অ্যান্টিভাইরাস নয়।

### কোন ফাইল নেবেন / Which file

| আপনার কম্পিউটার | ফাইল |
|---|---|
| বেশিরভাগ ল্যাপটপ/ডেস্কটপ (Intel বা AMD) | `Nirapotta-Setup-{VERSION}-x64.exe` |
| Snapdragon (ARM) ল্যাপটপ | `Nirapotta-Setup-{VERSION}-arm64.exe` |
| Setup ছাড়া হাতে ইনস্টল (PowerShell) | `Nirapotta-{VERSION}-windows-*.zip` |

নিশ্চিত না হলে: Settings > System > About > "System type"। "x64-based processor" হলে x64, "ARM-based processor" হলে arm64।

### যা করে / What it does

- **১০টা নিরাপত্তা চেক:** অ্যান্টিভাইরাস, Microsoft Defender, Defender থেকে বাদ দেওয়া ড্রাইভ/ফোল্ডার, Firewall, Windows সংস্করণ, Windows Update, BitLocker, User Account Control, Secure Boot, র‍্যানসমওয়্যার সুরক্ষা (Controlled folder access)। ০–১০০ স্কোর।
- **এক চাপে ঠিক করা:** Firewall, Defender real-time protection, User Account Control, Controlled folder access (Windows অনুমতি চায়; "না" বললে কিছু বদলায় না)।
- **পাহারা, সব সময়:** বারবার ভুল পাসওয়ার্ডে লগইনের চেষ্টা; নতুন অ্যাকাউন্ট, নতুন Administrator বা Remote Desktop ব্যবহারকারী; Windows-এর নিরাপত্তা লগ মোছা; Nirapotta-র নিজের লগে কারসাজি; সন্দেহজনক সার্ভিস বা নির্ধারিত কাজ; নতুন USB ড্রাইভ, কিবোর্ড বা নেটওয়ার্ক অ্যাডাপ্টার; Defender ম্যালওয়্যার পেলে।
- **স্টার্টআপ প্রোগ্রামের অডিট:** Temp বা Downloads থেকে নিজে চালু হওয়া, সইহীন বা সই করার পরে বদলানো প্রোগ্রাম, লুকানো PowerShell।
- **র‍্যানসমওয়্যার আগাম সতর্কতা** (চাইলে চালু): Documents, Pictures, Desktop-এ ফাঁদ-ফাইল; কেউ বদলালেই সতর্কতা।
- **লিংক বা মেসেজ যাচাই** (লিংক খোলা হয় না) আর **পাসওয়ার্ড ফাঁস হয়েছে কিনা** (Have I Been Pwned; পাসওয়ার্ডের হ্যাশের শুধু প্রথম ৫ অক্ষর বাইরে যায়)।
- বাংলা ও English, Narrator আর Windows-এর কনট্রাস্ট থিমে পরীক্ষিত। বিশ্রামে সার্ভিস প্রায় ০% CPU।

### ইনস্টল / Install

1. Setup ফাইল চালান, Windows অনুমতি চাইলে "Yes" দিন।
{SIGNING}
3. ফাইল আসল কিনা মেলাতে চাইলে PowerShell-এ: `Get-FileHash .\Nirapotta-Setup-{VERSION}-x64.exe` চালিয়ে ফলটা `SHA256SUMS.txt`-এর সাথে মেলান।

আনইনস্টল: Settings > Apps > Installed apps > Nirapotta > Uninstall। রেকর্ড করা ঘটনাও মুছবেন কিনা জিজ্ঞেস করবে।

ব্যবহারের পুরো নির্দেশিকা (বাংলায়): [USER_GUIDE.md](https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/USER_GUIDE.md)

### গোপনীয়তা / Privacy

সব যাচাই এই কম্পিউটারেই। ইন্টারনেট লাগে শুধু দুটো কাজে: বিপজ্জনক লিংক আর ম্যালওয়্যারের তালিকা আপডেট (সই করা ফাইল, ১২ ঘণ্টায় একবার), আর আপনি নিজে চাপলে পাসওয়ার্ড যাচাই। কোনো অ্যাকাউন্ট, বিজ্ঞাপন বা ট্র্যাকার নেই। [প্রাইভেসি পলিসি](https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/PRIVACY_POLICY.md)

### জানা সীমা / Known limits

- অ্যাপ নিজে থেকে কোনো প্রোগ্রাম মোছে না, শুধু জানায়। নতুন ধরনের বিপদ এড়িয়ে যেতে পারে।
- Windows 10 বা 11, 64-bit লাগে। ইনস্টলারের ধাপগুলো ইংরেজিতে, অ্যাপ বাংলায় বা English-এ।
- নতুন উচ্চ-ঝুঁকির ঘটনা ট্রে-তে আসতে ~১ মিনিট পর্যন্ত লাগে; নতুন স্টার্টআপ প্রোগ্রাম ধরা পড়ে ৩০ মিনিটের স্ক্যানে।
- ARM64 সংস্করণ CI-তে বানানো ও পরীক্ষিত, কিন্তু আসল ARM ল্যাপটপে এখনো চালিয়ে দেখা হয়নি।

### সমস্যা জানান / Report a problem

- বাগ: [GitHub Issues](https://github.com/dipro20debnath/Nirapotta/issues), সাথে `C:\Program Files\Nirapotta\Test-Nirapotta.ps1`-এর ফল দিন।
- নিরাপত্তা দুর্বলতা হলে প্রকাশ্যে নয়, গোপনে: [SECURITY.md](https://github.com/dipro20debnath/Nirapotta/blob/HEAD/SECURITY.md)।

GPL-3.0 · Source: https://github.com/dipro20debnath/Nirapotta
