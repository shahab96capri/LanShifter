"""Interface strings for LanShifter in English and Persian.

    python tools/strings.py

writes src/LanShifter/Strings/en.xaml and fa.xaml. Every key must have both languages.
"""
# key: (english, persian)
S = {
"LanguageCode": ("en", "fa"),
"Settings": ("Settings", "تنظیمات"),
"Updates": ("Updates", "به‌روزرسانی"),
"Close": ("Close", "بستن"),
"Add": ("Add", "افزودن"),
"Never": ("Never", "هرگز"),
"Quit": ("Quit LanShifter", "خروج از LanShifter"),
"HideWidget": ("Hide the floating key", "پنهان کردن کلید شناور"),
"ShowWidgetMenu": ("Show the floating key", "نمایش کلید شناور"),
"StillRunning": ("LanShifter is still running", "LanShifter همچنان در حال اجراست"),
"StillRunningDetail": ("The shortcut keeps working. Click the tray icon to bring the key back.", "میانبر همچنان کار می‌کند. برای برگرداندن کلید روی آیکون کنار ساعت کلیک کنید."),

# Dashboard
"StatusNeedKeyboards": ("Add a second keyboard language", "یک زبان صفحه‌کلید دیگر اضافه کنید"),
"StatusNeedKeyboardsDetail": ("Windows Settings › Time & language › Language & region. LanShifter needs two keyboards to switch between.", "تنظیمات ویندوز › زمان و زبان › زبان و منطقه. LanShifter برای جابه‌جایی به دو صفحه‌کلید نیاز دارد."),
"ShortcutEnabled": ("Keyboard shortcut", "میانبر صفحه‌کلید"),

# Settings
"SwitchKeyboard": ("Switch keyboard after fixing", "تغییر زبان صفحه‌کلید پس از اصلاح"),
"SwitchKeyboardShort": ("Switch keyboard", "تغییر زبان کیبورد"),
"StartWithWindows": ("Start with Windows", "اجرا همراه با ویندوز"),
"AutoCheckUpdates": ("Check for updates automatically", "بررسی خودکار به‌روزرسانی"),
"AutoCheckUpdatesDetail": ("Once a day, LanShifter asks GitHub whether a new version is out. It never installs without you.", "روزی یک بار از GitHub بررسی می‌شود. بدون اجازه شما چیزی نصب نمی‌شود."),
"InterfaceLanguage": ("Interface language", "زبان برنامه"),
"WidgetTransparency": ("Floating key opacity", "شفافیت کلید شناور"),
"WidgetTransparencyDetail": ("How visible the key is when the mouse is away. It's fully visible under the mouse.", "میزان دیده‌شدن کلید وقتی ماوس روی آن نیست. با رفتن ماوس روی آن کاملاً دیده می‌شود."),
"YourKeyboards": ("Your keyboards", "صفحه‌کلیدهای شما"),

# Dictionary

# History

# Shortcuts

# Updates
"NotCheckedYet": ("Not checked yet", "هنوز بررسی نشده"),
"CheckForUpdates": ("Check for updates", "بررسی به‌روزرسانی"),
"UpdateNow": ("Update now", "به‌روزرسانی"),
"TryAgain": ("Try again", "تلاش دوباره"),
"UpdateChecking": ("Checking for updates...", "در حال بررسی به‌روزرسانی..."),
"UpdateUpToDate": ("You are using the latest version.", "از آخرین نسخه استفاده می‌کنید."),
"UpdateAvailable": ("A new version is available.", "نسخه جدیدی در دسترس است."),
"UpdateAvailableDetail": ("LanShifter {0} is ready to install. Your settings are kept.", "LanShifter {0} آماده نصب است. تنظیمات شما حفظ می‌شوند."),
"UpdateDownloading": ("Downloading update...", "در حال دانلود به‌روزرسانی..."),
"UpdateVerifying": ("Verifying update package...", "در حال بررسی بسته به‌روزرسانی..."),
"UpdateVerifyingDetail": ("Checking its SHA-256 checksum and contents.", "بررسی کد SHA-256 و محتوای بسته."),
"UpdateInstalling": ("Installing update...", "در حال نصب به‌روزرسانی..."),
"UpdateInstallingDetail": ("LanShifter will close and reopen in a moment.", "LanShifter چند لحظه بسته و دوباره باز می‌شود."),
"UpdateCompleted": ("Update completed.", "به‌روزرسانی انجام شد."),
"UpdateCompletedDetail": ("You're now running LanShifter {0}.", "اکنون LanShifter {0} اجرا می‌شود."),
"UpdateFailed": ("Update failed.", "به‌روزرسانی ناموفق بود."),
"UpdateFailedDetail": ("Version {0} wasn't installed: {1}", "نسخه {0} نصب نشد: {1}"),
"UpdateErrorNetwork": ("GitHub couldn't be reached. Check your internet connection and try again.", "دسترسی به GitHub ممکن نشد. اتصال اینترنت را بررسی کنید و دوباره تلاش کنید."),
"UpdateErrorRateLimited": ("GitHub is limiting update checks from your network for now. Try again in an hour.", "GitHub فعلاً تعداد بررسی‌ها را از شبکه شما محدود کرده است. یک ساعت دیگر تلاش کنید."),
"UpdateErrorInterrupted": ("The download was interrupted. Try again to continue where it stopped.", "دانلود قطع شد. دوباره تلاش کنید تا از همان‌جا ادامه یابد."),
"UpdateErrorNoPackage": ("This release has no Windows package, so it can't be installed automatically.", "این نسخه بسته ویندوز ندارد و به‌صورت خودکار نصب نمی‌شود."),
"UpdateErrorNoChecksum": ("This release has no checksum, so it can't be verified and wasn't installed.", "این نسخه کد بررسی ندارد، پس قابل تأیید نیست و نصب نشد."),
"UpdateErrorChecksum": ("The download didn't match its published checksum. It was deleted and nothing was installed.", "فایل دانلودشده با کد بررسی منتشرشده مطابقت نداشت. حذف شد و چیزی نصب نشد."),
"UpdateErrorUntrusted": ("The update didn't come from LanShifter's official GitHub releases, so it was refused.", "به‌روزرسانی از انتشارهای رسمی LanShifter در GitHub نبود و رد شد."),
"UpdateErrorInvalidPackage": ("The update package is damaged or not a LanShifter package. Nothing was installed.", "بسته به‌روزرسانی خراب است یا متعلق به LanShifter نیست. چیزی نصب نشد."),
"UpdateErrorSignature": ("The update isn't signed by LanShifter's publisher. Nothing was installed.", "به‌روزرسانی امضای ناشر LanShifter را ندارد. چیزی نصب نشد."),
"UpdateErrorAdminDeclined": ("LanShifter's folder needs administrator permission to update, and it wasn't given.", "پوشه LanShifter برای به‌روزرسانی به اجازه مدیر نیاز دارد که داده نشد."),
"UpdateErrorCancelled": ("The update was cancelled.", "به‌روزرسانی لغو شد."),
"UpdateErrorInstallFailed": ("The new files couldn't be installed, so the previous version was kept.", "فایل‌های جدید نصب نشدند و نسخه قبلی حفظ شد."),
"ReleaseNotesFor": ("What's new in {0}", "تازه‌های نسخه {0}"),
"ReleaseNotesNone": ("This release has no notes.", "این نسخه یادداشتی ندارد."),
"ViewOnGitHub": ("View on GitHub", "مشاهده در GitHub"),

# About

# Widget
"FixSelectedText": ("Fix selected text", "اصلاح متن انتخاب‌شده"),
"KeyTooltipHint": ("Drag to move. Right-click for settings.", "برای جابه‌جایی بکشید. کلیک راست برای تنظیمات."),
"KeyboardLanguage": ("Keyboard language", "زبان صفحه‌کلید"),
"FixedOk": ("Text corrected successfully", "متن با موفقیت اصلاح شد"),
"FixedDirection": ("{0} → {1}", "{0} \u200f←\u200f {1}"),  # RLMs keep the order right-to-left even for two Latin names
"LooksRight": ("Looks right already", "متن درست به نظر می‌رسد"),
"LooksRightDetail": ("Nothing was changed.", "چیزی تغییر نکرد."),
"SelectFirst": ("Select some text first", "ابتدا متنی را انتخاب کنید"),
"SelectFirstDetail": ("Then click the key again.", "سپس دوباره روی کلید کلیک کنید."),
"SwitchToYourApp": ("Switch to the app you typed in", "به برنامه‌ای که در آن تایپ کرده‌اید بروید"),
"SwitchToYourAppDetail": ("Then select the text and press the shortcut.", "سپس متن را انتخاب کنید و میانبر را بزنید."),
"FixFailed": ("The text couldn't be fixed", "متن اصلاح نشد"),
"FixFailedDetail": ("The app you're typing in didn't respond. Try again.", "برنامه‌ای که در آن تایپ می‌کنید پاسخ نداد. دوباره تلاش کنید."),
"GreetTitle": ("Select mistyped text, then press this key", "متن اشتباه را انتخاب کنید و این کلید را بزنید"),
"GreetDetail": ("Right-click the key for settings.", "برای تنظیمات روی کلید کلیک راست کنید."),
"PanelHint": ("Select text anywhere, then press the key. With nothing selected, it fixes the line you're typing.", "متن را در هر جایی انتخاب کنید و کلید را بزنید. اگر چیزی انتخاب نشده باشد، خطی را که تایپ می‌کنید اصلاح می‌کند."),
"LastFixEmpty": ("Your last fix will show up here.", "آخرین اصلاح شما اینجا نمایش داده می‌شود."),
"ShortcutTakenPanel": ("Another app already uses {0}. The key still works.", "برنامه دیگری از {0} استفاده می‌کند. کلید شناور همچنان کار می‌کند."),
"Opacity": ("Opacity", "شفافیت"),
"AutoCheckShort": ("Check daily", "بررسی روزانه"),
"UpdateAvailableShort": ("Version {0} is ready to install.", "نسخه {0} آماده نصب است."),
"UpdateIdleShort": ("Updates", "به‌روزرسانی"),
"VersionsLine": ("Installed {0} · Latest {1} · Checked {2}", "نصب‌شده {0} · جدیدترین {1} · بررسی {2}"),
}

import html
import os

OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "src", "LanShifter", "Strings")
def xml(s):
    return html.escape(s, quote=False)

for idx, lang in enumerate(["en", "fa"]):
    lines = ['<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
             '                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
             '                    xmlns:sys="clr-namespace:System;assembly=mscorlib">',
             f'    <!-- {"English" if lang=="en" else "Persian"} interface strings. Generated from tools/strings.py; edit there and run it. -->']
    for k, v in S.items():
        lines.append(f'    <sys:String x:Key="s.{k}">{xml(v[idx])}</sys:String>')
    lines.append('</ResourceDictionary>')
    open(os.path.join(OUT, f"{lang}.xaml"), "w", encoding="utf-8").write("\n".join(lines) + "\n")
print(len(S), "strings")
