**নিরাপত্তা (Nirapotta) for Windows {VERSION}: beta / পরীক্ষামূলক সংস্করণ।** কম্পিউটারের নিরাপত্তা সেটিং আর সন্দেহজনক ঘটনা (ভুল পাসওয়ার্ডে বারবার লগইনের চেষ্টা, নতুন Administrator, অচেনা স্টার্টআপ প্রোগ্রাম) দেখায়। সব তথ্য এই কম্পিউটারেই থাকে, কোথাও পাঠানো হয় না।

### কোন ফাইল নেবেন / Which file

| আপনার কম্পিউটার | ফাইল |
|---|---|
| বেশিরভাগ ল্যাপটপ/ডেস্কটপ (Intel বা AMD) | `Nirapotta-Setup-{VERSION}-x64.exe` |
| Snapdragon (ARM) ল্যাপটপ | `Nirapotta-Setup-{VERSION}-arm64.exe` |
| Setup ছাড়া হাতে ইনস্টল (PowerShell) | `Nirapotta-{VERSION}-windows-*.zip` |

নিশ্চিত না হলে: Settings > System > About > "System type"। "x64-based processor" হলে x64, "ARM-based processor" হলে arm64।

### ইনস্টল / Install

1. Setup ফাইল চালান, Windows অনুমতি চাইলে "Yes" দিন।
2. এই বিটায় এখনো কোড-সাইনিং সার্টিফিকেট নেই, তাই SmartScreen "Windows protected your PC" দেখাতে পারে: **More info → Run anyway**। এটা প্রত্যাশিত; সার্টিফিকেট এলে "Unknown publisher" যাবে।
3. ফাইল আসল কিনা মেলাতে চাইলে PowerShell-এ: `Get-FileHash .\Nirapotta-Setup-{VERSION}-x64.exe` চালিয়ে ফলটা `SHA256SUMS.txt`-এর সাথে মেলান।

আনইনস্টল: Settings > Apps > Installed apps > Nirapotta > Uninstall। রেকর্ড করা ঘটনাও মুছবেন কিনা জিজ্ঞেস করবে।

### জানা সীমা / Known limits

- বিটা: ভুল সতর্কতা বা বাগ থাকতে পারে। অ্যাপ নিজে থেকে কোনো প্রোগ্রাম মুছে না, শুধু জানায়।
- Windows 10 বা 11, 64-bit লাগে। ইনস্টলারের ধাপগুলো এখনো ইংরেজিতে, অ্যাপ বাংলায়।
- নতুন উচ্চ-ঝুঁকির ঘটনা ট্রে-তে আসতে ~১ মিনিট পর্যন্ত লাগে; নতুন স্টার্টআপ প্রোগ্রাম ধরা পড়ে ৩০ মিনিটের স্ক্যানে।

### সমস্যা জানান / Report a problem

- বাগ: [GitHub Issues](https://github.com/dipro20debnath/Nirapotta/issues), সাথে `C:\Program Files\Nirapotta\Test-Nirapotta.ps1`-এর ফল দিন।
- নিরাপত্তা দুর্বলতা হলে প্রকাশ্যে নয়, গোপনে: [SECURITY.md](https://github.com/dipro20debnath/Nirapotta/blob/HEAD/SECURITY.md)।

GPL-3.0 · Source: https://github.com/dipro20debnath/Nirapotta
