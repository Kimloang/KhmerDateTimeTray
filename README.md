# Minimal Khmer Date & Time — v1.3.0 (ប្រតិទិនចន្ទគតិ)

Ultra-lightweight Windows 11/10 system tray utility for the Khmer Lunar Calendar (Chhankitek).

## What's New in v1.3.0
- **Custom Copy Template Editor (`ផ្ទាល់ខ្លួន` / `⚙`):** Customize your copied Khmer date format inline inside the flyout with zero extra windows. Supports clickable token chips (`{DayOfWeek}`, `{LunarDay}`, `{WaxingOrWaning}`, `{LunarMonth}`, `{AnimalYear}`, `{Sak}`, `{BE}`, `{SolarDay}`, `{SolarMonth}`, `{SolarMonthNum}`, `{SolarYear}`, `{Event}`, `{SilDay}`), quick presets, and real-time preview on the copy card above.
- **Smart Optional Lines:** Lines containing only `{Event}` or `{SilDay}` automatically omit themselves on days without an event/holy day so copied text stays clean.
- **Local Preference Persistence:** Automatically saves your selected copy format, Khmer/Arabic numeral preference, and custom template to `%LocalAppData%\KhmerDateTimeTray\settings.json`.
- **Includes All v1.2 Features:** Embedded Noto Sans Khmer UI font (with Kantumruy Pro priority), Year → Month → Day picker, 90 ms open delay + Fluent slide-up animation, pure Win32 tray icon, and idle working-set RAM trimming.

## Run & Build
```powershell
# Run immediately
dotnet run

# Build WinGet installer & refresh SHA256
.\build-winget.ps1 -ReleaseUrl "https://github.com/<YOUR_USER>/KhmerDateTimeTray/releases/download/v1.3.0/KhmerDateTime-Setup.exe"
```
