using System.Text;

namespace KhmerDateTimeTray.Core;

public enum CopyFormat
{
    Full,
    WithEvent,
    LunarOnly,
    SolarOnly,
    Custom
}

public enum LeapType
{
    Normal,
    Adhikavara,
    Adhikameas
}

public readonly record struct KhmerDayInfo(
    DateOnly GregorianDate,
    string DayOfWeekKm,
    int LunarDay,
    bool IsWaxing,
    string LunarMonthKm,
    int MonthDays,
    string AnimalYearKm,
    string SakKm,
    int BuddhistEra,
    bool IsSilDay,
    string? EventName)
{
    public string MoonPhaseKm => IsWaxing ? "កើត" : "រោច";

    public string ShortLunar(bool useKhmerDigits) =>
        KhmerCalendarEngine.ConvertDigits($"{LunarDay}{MoonPhaseKm} ខែ{LunarMonthKm}", useKhmerDigits);

    public string Format(CopyFormat format, bool useKhmerDigits, string? customTemplate = null)
    {
        if (format == CopyFormat.Custom)
        {
            string template = string.IsNullOrWhiteSpace(customTemplate)
                ? KhmerCalendarEngine.DefaultCustomTemplate
                : customTemplate;
            return FormatTemplate(template, useKhmerDigits);
        }

        string solarPart =
            $"ថ្ងៃទី{GregorianDate.Day} ខែ{KhmerCalendarEngine.SolarMonthsKm[GregorianDate.Month - 1]} ឆ្នាំ{GregorianDate.Year}";

        string lunarPart =
            $"ថ្ងៃ{DayOfWeekKm} {LunarDay}{MoonPhaseKm} ខែ{LunarMonthKm} ឆ្នាំ{AnimalYearKm} {SakKm} ពុទ្ធសករាជ {BuddhistEra}";

        string raw = format switch
        {
            CopyFormat.Full => $"{lunarPart} ត្រូវនឹង{solarPart}",
            CopyFormat.WithEvent => string.IsNullOrEmpty(EventName)
                ? $"{lunarPart} ត្រូវនឹង{solarPart}"
                : $"{lunarPart} ត្រូវនឹង{solarPart}\n{EventName}",
            CopyFormat.LunarOnly => lunarPart,
            CopyFormat.SolarOnly => solarPart,
            _ => $"{lunarPart} ត្រូវនឹង{solarPart}"
        };

        return KhmerCalendarEngine.ConvertDigits(raw, useKhmerDigits);
    }

    public string FormatTemplate(string template, bool useKhmerDigits)
    {
        string normalized = template.Replace("\r\n", "\n").Replace("\r", "\n");
        string[] lines = normalized.Split('\n');
        var sb = new StringBuilder(normalized.Length + 64);

        string solarMonthKm = KhmerCalendarEngine.SolarMonthsKm[GregorianDate.Month - 1];
        string eventText = EventName ?? string.Empty;
        string silText = IsSilDay ? "ថ្ងៃសីល" : string.Empty;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            bool hadOptionalToken =
                line.Contains("{Event}", StringComparison.Ordinal) ||
                line.Contains("{SilDay}", StringComparison.Ordinal);

            string rendered = line
                .Replace("{DayOfWeek}", DayOfWeekKm, StringComparison.Ordinal)
                .Replace("{LunarDay}", LunarDay.ToString(), StringComparison.Ordinal)
                .Replace("{WaxingOrWaning}", MoonPhaseKm, StringComparison.Ordinal)
                .Replace("{LunarMonth}", LunarMonthKm, StringComparison.Ordinal)
                .Replace("{AnimalYear}", AnimalYearKm, StringComparison.Ordinal)
                .Replace("{Sak}", SakKm, StringComparison.Ordinal)
                .Replace("{BE}", BuddhistEra.ToString(), StringComparison.Ordinal)
                .Replace("{SolarDay}", GregorianDate.Day.ToString(), StringComparison.Ordinal)
                .Replace("{SolarMonth}", solarMonthKm, StringComparison.Ordinal)
                .Replace("{SolarMonthNum}", GregorianDate.Month.ToString("00"), StringComparison.Ordinal)
                .Replace("{SolarYear}", GregorianDate.Year.ToString(), StringComparison.Ordinal)
                .Replace("{Event}", eventText, StringComparison.Ordinal)
                .Replace("{SilDay}", silText, StringComparison.Ordinal);

            // Omit lines that only held optional tokens (like {Event} or {SilDay}) when empty
            if (hadOptionalToken && string.IsNullOrWhiteSpace(rendered))
                continue;

            if (sb.Length > 0)
                sb.Append('\n');

            sb.Append(rendered.TrimEnd());
        }

        return KhmerCalendarEngine.ConvertDigits(sb.ToString(), useKhmerDigits);
    }
}

public static class KhmerCalendarEngine
{
    public const string DefaultCustomTemplate =
        "ថ្ងៃ{DayOfWeek} {LunarDay}{WaxingOrWaning} ខែ{LunarMonth} ឆ្នាំ{AnimalYear} {Sak} ពុទ្ធសករាជ {BE} ត្រូវនឹងថ្ងៃទី{SolarDay} ខែ{SolarMonth} ឆ្នាំ{SolarYear}\n{Event}";

    public const string ShortCustomTemplate =
        "ថ្ងៃ{DayOfWeek} {LunarDay}{WaxingOrWaning} ខែ{LunarMonth} ព.ស.{BE} ({SolarDay}/{SolarMonthNum}/{SolarYear}) {SilDay}";

    public const string FormalDocCustomTemplate =
        "ថ្ងៃ{DayOfWeek} {LunarDay}{WaxingOrWaning} ខែ{LunarMonth} ឆ្នាំ{AnimalYear} {Sak} ពុទ្ធសករាជ {BE} ត្រូវនឹងថ្ងៃទី{SolarDay} ខែ{SolarMonth} ឆ្នាំ{SolarYear}";

    private static readonly DateOnly AnchorDate = new(2025, 11, 21);
    private const int AnchorCycleBe = 2570;

    private static readonly string[] WeekdaysKm =
        ["អាទិត្យ", "ចន្ទ", "អង្គារ", "ពុធ", "ព្រហស្បតិ៍", "សុក្រ", "សៅរ៍"];

    public static readonly string[] SolarMonthsKm =
        ["មករា", "កុម្ភៈ", "មីនា", "មេសា", "ឧសភា", "មិថុនា",
         "កក្កដា", "សីហា", "កញ្ញា", "តុលា", "វិច្ឆិកា", "ធ្នូ"];

    private static readonly string[] AnimalYearsKm =
        ["ជូត", "ឆ្លូវ", "ខាល", "ថោះ", "រោង", "ម្សាញ់",
         "មមី", "មមែ", "វក", "រកា", "ច", "កុរ"];

    private static readonly string[] SakNamesKm =
        ["សំរឹទ្ធិស័ក", "ឯកស័ក", "ទោស័ក", "ត្រីស័ក", "ចត្វាស័ក",
         "បញ្ចស័ក", "ឆស័ក", "សប្តស័ក", "អដ្ឋស័ក", "នព្វស័ក"];

    private static readonly (string Name, int Days, bool BeforePisak)[] NormalMonths =
    [
        ("មិគសិរ", 29, true), ("បុស្ស", 30, true), ("មាឃ", 29, true),
        ("ផល្គុន", 30, true), ("ចេត្រ", 29, true), ("ពិសាខ", 30, false),
        ("ជេស្ឋ", 29, false), ("អាសាឍ", 30, false), ("ស្រាពណ៍", 29, false),
        ("ភទ្របទ", 30, false), ("អស្សុជ", 29, false), ("កត្តិក", 30, false)
    ];

    private static readonly (string Name, int Days, bool BeforePisak)[] AdhikavaraMonths =
    [
        ("មិគសិរ", 29, true), ("បុស្ស", 30, true), ("មាឃ", 29, true),
        ("ផល្គុន", 30, true), ("ចេត្រ", 29, true), ("ពិសាខ", 30, false),
        ("ជេស្ឋ", 30, false), ("អាសាឍ", 30, false), ("ស្រាពណ៍", 29, false),
        ("ភទ្របទ", 30, false), ("អស្សុជ", 29, false), ("កត្តិក", 30, false)
    ];

    private static readonly (string Name, int Days, bool BeforePisak)[] AdhikameasMonths =
    [
        ("មិគសិរ", 29, true), ("បុស្ស", 30, true), ("មាឃ", 29, true),
        ("ផល្គុន", 30, true), ("ចេត្រ", 29, true), ("ពិសាខ", 30, false),
        ("ជេស្ឋ", 29, false), ("បឋមាសាឍ", 30, false), ("ទុតិយាសាឍ", 30, false),
        ("ស្រាពណ៍", 29, false), ("ភទ្របទ", 30, false), ("អស្សុជ", 29, false),
        ("កត្តិក", 30, false)
    ];

    private static readonly Dictionary<(int Month, int Day), string> SolarEvents = new()
    {
        [(1, 1)] = "ទិវាចូលឆ្នាំសកល (International New Year)",
        [(1, 7)] = "ទិវាជ័យជម្នះលើរបបប្រល័យពូជសាសន៍ (Victory Day)",
        [(3, 8)] = "ទិវាអន្តរជាតិនារី (International Women's Day)",
        [(4, 14)] = "ពិធីបុណ្យចូលឆ្នាំថ្មីប្រពៃណីជាតិ (Khmer New Year)",
        [(4, 15)] = "ពិធីបុណ្យចូលឆ្នាំថ្មីប្រពៃណីជាតិ (Khmer New Year)",
        [(4, 16)] = "ពិធីបុណ្យចូលឆ្នាំថ្មីប្រពៃណីជាតិ (Khmer New Year)",
        [(5, 1)] = "ទិវាពលកម្មអន្តរជាតិ (International Labor Day)",
        [(5, 14)] = "ព្រះរាជពិធីបុណ្យចម្រើនព្រះជន្មព្រះមហាក្សត្រ (King's Birthday)",
        [(6, 18)] = "ព្រះរាជពិធីបុណ្យចម្រើនព្រះជន្មសម្តេចព្រះមហាក្សត្រី (Queen Mother's Birthday)",
        [(9, 24)] = "ទិវាប្រកាសរដ្ឋធម្មនុញ្ញ (Constitution Day)",
        [(10, 15)] = "ទិវាគោរពព្រះវិញ្ញាណក្ខន្ធព្រះបរមរតនកោដ្ឋ (King Father Commemoration)",
        [(10, 29)] = "ព្រះរាជពិធីគ្រងព្រះបរមរាជសម្បត្តិ (Coronation Day)",
        [(11, 9)] = "ពិធីបុណ្យឯករាជ្យជាតិ (Independence Day)",
        [(12, 22)] = "សែននំអ៉ី (Winter Solstice Festival)"
    };

    public static KhmerDayInfo FromDate(DateOnly date)
    {
        int cycleBe = AnchorCycleBe;
        DateOnly cycleStart = AnchorDate;

        while (date >= cycleStart.AddDays(GetCycleLength(cycleBe)))
        {
            cycleStart = cycleStart.AddDays(GetCycleLength(cycleBe));
            cycleBe++;
        }

        while (date < cycleStart)
        {
            cycleBe--;
            cycleStart = cycleStart.AddDays(-GetCycleLength(cycleBe));
        }

        int dayOffset = date.DayNumber - cycleStart.DayNumber;
        var months = GetCycleMonths(cycleBe);

        int monthIdx = 0;
        while (dayOffset >= months[monthIdx].Days)
        {
            dayOffset -= months[monthIdx].Days;
            monthIdx++;
        }

        var (monthName, monthDays, isBeforePisakWaning) = months[monthIdx];
        bool isWaxing = dayOffset < 15;
        int lunarDay = isWaxing ? dayOffset + 1 : dayOffset - 14;

        bool beforeBeIncrement = isBeforePisakWaning || (monthName == "ពិសាខ" && isWaxing);
        int beYear = beforeBeIncrement ? cycleBe - 1 : cycleBe;

        int effectiveYear = date < new DateOnly(date.Year, 4, 16) ? date.Year - 1 : date.Year;
        int animalIdx = ((effectiveYear - 4) % 12 + 12) % 12;
        int chulasakarat = effectiveYear - 638;
        int sakIdx = ((chulasakarat % 10) + 10) % 10;

        bool isSilDay = isWaxing
            ? lunarDay is 8 or 15
            : lunarDay == 8 || lunarDay == (monthDays - 15);

        string? ev = ResolveEvent(date, monthName, lunarDay, isWaxing, monthDays);

        return new KhmerDayInfo(
            GregorianDate: date,
            DayOfWeekKm: WeekdaysKm[(int)date.DayOfWeek],
            LunarDay: lunarDay,
            IsWaxing: isWaxing,
            LunarMonthKm: monthName,
            MonthDays: monthDays,
            AnimalYearKm: AnimalYearsKm[animalIdx],
            SakKm: SakNamesKm[sakIdx],
            BuddhistEra: beYear,
            IsSilDay: isSilDay,
            EventName: ev);
    }

    public static string ConvertDigits(string input, bool toKhmer)
    {
        if (toKhmer)
        {
            return string.Create(input.Length, input, static (span, src) =>
            {
                for (int i = 0; i < src.Length; i++)
                    span[i] = src[i] is >= '0' and <= '9' ? (char)('០' + (src[i] - '0')) : src[i];
            });
        }

        return string.Create(input.Length, input, static (span, src) =>
        {
            for (int i = 0; i < src.Length; i++)
                span[i] = src[i] is >= '០' and <= '៩' ? (char)('0' + (src[i] - '០')) : src[i];
        });
    }

    private static long GetAharkun(int beYear) =>
        ((long)beYear * 292207 + 499) / 800 + 4;

    private static int GetKromthupul(int beYear) =>
        800 - (int)(((long)beYear * 292207 + 499) % 800);

    private static bool IsKhmerSolarLeap(int beYear) =>
        GetKromthupul(beYear) <= 207;

    private static int GetAvoman(int beYear) =>
        (int)((GetAharkun(beYear) * 11 + 25) % 692);

    private static int GetBodithey(int beYear)
    {
        long a = GetAharkun(beYear);
        long temp = (a * 11 + 25) / 692;
        return (int)((temp + a + 29) % 30);
    }

    private static (bool IsLeapMonth, bool IsLeapDay) GetBoditheyLeap(int beYear)
    {
        int bodithey = GetBodithey(beYear);
        int avoman = GetAvoman(beYear);

        bool isLeapMonth = bodithey > 24 || bodithey < 6;
        if (bodithey == 25 && GetBodithey(beYear + 1) == 5) isLeapMonth = false;
        if (bodithey == 24 && GetBodithey(beYear + 1) == 6) isLeapMonth = true;

        bool isLeapDay;
        if (IsKhmerSolarLeap(beYear))
            isLeapDay = avoman < 127;
        else if (avoman == 137 && GetAvoman(beYear + 1) == 0)
            isLeapDay = false;
        else
            isLeapDay = avoman < 138;

        return (isLeapMonth, isLeapDay);
    }

    public static LeapType GetProtetinLeapType(int beYear)
    {
        var (leapMonth, leapDay) = GetBoditheyLeap(beYear);
        if (leapMonth) return LeapType.Adhikameas;
        if (leapDay) return LeapType.Adhikavara;

        var (prevMonth, prevDay) = GetBoditheyLeap(beYear - 1);
        if (prevMonth && prevDay) return LeapType.Adhikavara;

        return LeapType.Normal;
    }

    private static int GetCycleLength(int beYear) => GetProtetinLeapType(beYear) switch
    {
        LeapType.Adhikameas => 384,
        LeapType.Adhikavara => 355,
        _ => 354
    };

    private static (string Name, int Days, bool BeforePisak)[] GetCycleMonths(int beYear) =>
        GetProtetinLeapType(beYear) switch
        {
            LeapType.Adhikameas => AdhikameasMonths,
            LeapType.Adhikavara => AdhikavaraMonths,
            _ => NormalMonths
        };

    private static string? ResolveEvent(DateOnly date, string month, int lunarDay, bool isWaxing, int monthDays)
    {
        if (month == "មាឃ" && isWaxing && lunarDay == 15) return "ពិធីបុណ្យមាឃបូជា (Meak Bochea)";
        if (month == "ពិសាខ" && isWaxing && lunarDay == 15) return "ពិធីបុណ្យវិសាខបូជា (Visakha Bochea)";
        if (month == "ពិសាខ" && !isWaxing && lunarDay == 4) return "ព្រះរាជពិធីច្រត់ព្រះនង្គ័ល (Royal Ploughing)";
        if (month is "អាសាឍ" or "ទុតិយាសាឍ" && !isWaxing && lunarDay == 1) return "ពិធីបុណ្យចូលព្រះវស្សា (Buddhist Lent)";
        if (month == "ភទ្របទ" && !isWaxing && lunarDay == monthDays - 15) return "ពិធីបុណ្យភ្ជុំបិណ្ឌ (Pchum Ben Day)";
        if (month == "អស្សុជ" && isWaxing && lunarDay == 15) return "ពិធីបុណ្យចេញព្រះវស្សា (End of Lent)";
        if (month == "កត្តិក" && ((isWaxing && lunarDay is 14 or 15) || (!isWaxing && lunarDay == 1)))
            return "ព្រះរាជពិធីបុណ្យអុំទូក (Water Festival)";

        return SolarEvents.TryGetValue((date.Month, date.Day), out string? solarEvent) ? solarEvent : null;
    }
}
