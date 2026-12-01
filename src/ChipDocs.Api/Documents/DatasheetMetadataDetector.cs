using System.Text.RegularExpressions;
using ChipDocs.Core.Entities;

namespace ChipDocs.Api.Documents;

/// <summary>Best guesses about a PDF, shown to the user to check before a chip is created.</summary>
public sealed record DetectedMetadata(
    string Title,
    DocumentType Type,
    string? DocNumber,
    string? Revision,
    string? Manufacturer,
    string? Family,
    IReadOnlyList<string> PartNumbers);

/// <summary>
/// Heuristics for reading chip metadata from a datasheet or manual. Looks at the title, the PDF
/// properties and the first few pages. Wrong guesses are expected; the user confirms everything.
/// </summary>
public static partial class DatasheetMetadataDetector
{
    private const int PagesToScan = 3;
    private const int MaxPartNumbers = 6;

    /// <summary>Canonical name and the spellings that identify it in a document.</summary>
    private static readonly (string Name, string[] Aliases)[] KnownManufacturers =
    [
        ("STMicroelectronics", ["STMicroelectronics", "ST Microelectronics"]),
        ("Texas Instruments", ["Texas Instruments"]),
        ("Microchip Technology", ["Microchip Technology", "Microchip"]),
        ("NXP Semiconductors", ["NXP Semiconductors", "NXP"]),
        ("Nordic Semiconductor", ["Nordic Semiconductor"]),
        ("Espressif Systems", ["Espressif Systems", "Espressif"]),
        ("Analog Devices", ["Analog Devices"]),
        ("Infineon Technologies", ["Infineon Technologies", "Infineon"]),
        ("Renesas Electronics", ["Renesas Electronics", "Renesas"]),
        ("Silicon Labs", ["Silicon Laboratories", "Silicon Labs"]),
        ("Raspberry Pi", ["Raspberry Pi Ltd", "Raspberry Pi"]),
        ("Ai-Thinker", ["Ai-Thinker", "AI-Thinker"]),
        ("onsemi", ["ON Semiconductor", "onsemi"]),
        ("Bosch Sensortec", ["Bosch Sensortec"]),
        ("TDK InvenSense", ["TDK InvenSense", "InvenSense"]),
        ("Maxim Integrated", ["Maxim Integrated"]),
        ("Cypress Semiconductor", ["Cypress Semiconductor"]),
        ("GigaDevice", ["GigaDevice"]),
        ("WCH", ["Nanjing Qinheng", "WCH"]),
        ("Semtech", ["Semtech"]),
        ("u-blox", ["u-blox"]),
        ("Quectel", ["Quectel"]),
        ("Allegro MicroSystems", ["Allegro MicroSystems"]),
        ("Diodes Incorporated", ["Diodes Incorporated"]),
        ("Monolithic Power Systems", ["Monolithic Power Systems"]),
        ("ROHM Semiconductor", ["ROHM Semiconductor", "ROHM"]),
        ("Toshiba", ["Toshiba"]),
        ("Nexperia", ["Nexperia"]),
        ("Vishay", ["Vishay"]),
        ("Melexis", ["Melexis"]),
        ("ams OSRAM", ["ams OSRAM", "ams-OSRAM"]),
        ("Sensirion", ["Sensirion"]),
        ("Lattice Semiconductor", ["Lattice Semiconductor"]),
        ("Winbond", ["Winbond"]),
        ("Macronix", ["Macronix"]),
        ("Realtek", ["Realtek"]),
        ("Bouffalo Lab", ["Bouffalo Lab"]),
        ("Hi-Link", ["Hi-Link"]),
    ];

    /// <summary>Earliest keyword in the text decides the type.</summary>
    private static readonly (string Keyword, DocumentType Type)[] TypeKeywords =
    [
        ("errata sheet", DocumentType.Errata),
        ("errata", DocumentType.Errata),
        ("reference manual", DocumentType.ReferenceManual),
        ("programming manual", DocumentType.ProgrammingManual),
        ("application note", DocumentType.ApplicationNote),
        ("user manual", DocumentType.UserGuide),
        ("user guide", DocumentType.UserGuide),
        ("user's guide", DocumentType.UserGuide),
        ("datasheet", DocumentType.Datasheet),
        ("data sheet", DocumentType.Datasheet),
    ];

    private static readonly string[] CityPrefixes =
        ["Shenzhen", "Shanghai", "Beijing", "Hangzhou", "Nanjing", "Guangzhou", "Suzhou", "Xiamen", "Wuhan", "Chengdu"];

    private static readonly string[] GenericSuffixes =
        ["Technology", "Technologies", "Electronics", "Electronic", "Microelectronics"];

    public static DetectedMetadata Detect(
        PdfExtraction pdf,
        string fileName,
        IEnumerable<string> knownManufacturers,
        IEnumerable<(string Manufacturer, string Family)> knownFamilies)
    {
        var title = ChooseTitle(pdf, fileName);
        var firstPage = pdf.Pages.Count > 0 ? pdf.Pages[0].Text : "";
        var scope = string.Join('\n', pdf.Pages.Take(PagesToScan).Select(p => p.Text));
        var headline = $"{title}\n{pdf.InfoTitle}";
        var front = $"{headline}\n{firstPage}";

        var manufacturer = DetectManufacturer(scope, knownManufacturers.ToList());
        var partNumbers = DetectPartNumbers(scope, headline, firstPage);
        var family = partNumbers.Count > 0 ? SuggestFamily(partNumbers[0], manufacturer, knownFamilies) : null;

        return new DetectedMetadata(
            title,
            DetectType(title) ?? DetectType(firstPage) ?? DocumentType.Datasheet,
            DetectDocNumber(front),
            DetectRevision(front),
            manufacturer,
            family,
            partNumbers);
    }

    private static string ChooseTitle(PdfExtraction pdf, string fileName)
    {
        if (Collapse(pdf.FirstPageHeading) is { } heading && heading.Contains(' '))
        {
            return heading;
        }

        if (Collapse(pdf.InfoTitle) is { } info &&
            !info.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) &&
            !FileNameLike().IsMatch(info))
        {
            return info;
        }

        return Collapse(Path.GetFileNameWithoutExtension(fileName).Replace('_', ' ')) ?? "Untitled document";
    }

    private static string? DetectManufacturer(string text, List<string> knownManufacturers)
    {
        var candidates = KnownManufacturers
            .Concat(knownManufacturers.Select(name => (Name: name, Aliases: new[] { name })));

        var best = candidates
            .Select(c => (c.Name, Count: c.Aliases.Sum(alias => CountWord(text, alias))))
            .Where(c => c.Count > 0)
            .OrderByDescending(c => c.Count)
            .Select(c => c.Name)
            .FirstOrDefault();

        best ??= CompanyFromCopyright(text);

        // Prefer the spelling already used in the library.
        return best is null
            ? null
            : knownManufacturers.FirstOrDefault(k => k.Equals(best, StringComparison.OrdinalIgnoreCase)) ?? best;
    }

    /// <summary>"© 2023 Shenzhen Ai-Thinker Technology Co., Ltd" → "Ai-Thinker".</summary>
    private static string? CompanyFromCopyright(string text)
    {
        var match = CopyrightCompany().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var words = match.Groups["name"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count > 1 && CityPrefixes.Contains(words[0], StringComparer.OrdinalIgnoreCase))
        {
            words.RemoveAt(0);
        }

        while (words.Count > 1 && GenericSuffixes.Contains(words[^1], StringComparer.OrdinalIgnoreCase))
        {
            words.RemoveAt(words.Count - 1);
        }

        return words.Count == 0 ? null : string.Join(' ', words);
    }

    private static List<string> DetectPartNumbers(string scope, string headline, string firstPage)
    {
        var stats = new Dictionary<string, (int Count, Dictionary<string, int> Spellings)>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Token().Matches(scope))
        {
            var token = m.Value;
            if (!IsPlausiblePartNumber(token))
            {
                continue;
            }

            if (!stats.TryGetValue(token, out var entry))
            {
                entry = (0, new Dictionary<string, int>(StringComparer.Ordinal));
            }

            entry.Spellings[token] = entry.Spellings.GetValueOrDefault(token) + 1;
            stats[token] = (entry.Count + 1, entry.Spellings);
        }

        // Things named in the title matter most, then things on the cover page.
        foreach (Match m in Token().Matches(headline))
        {
            if (IsPlausiblePartNumber(m.Value) && !stats.ContainsKey(m.Value))
            {
                stats[m.Value] = (0, new Dictionary<string, int> { [m.Value] = 1 });
            }
        }

        return stats
            .Select(kv => (
                Text: kv.Value.Spellings.MaxBy(s => s.Value).Key,
                Score: kv.Value.Count
                       + (CountWord(headline, kv.Key) > 0 ? 10 : 0)
                       + 2 * CountWord(firstPage, kv.Key)))
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Text, StringComparer.OrdinalIgnoreCase)
            .Take(MaxPartNumbers)
            .Select(x => x.Text)
            .ToList();
    }

    /// <summary>Rules out pin names, peripherals, packages, standards, units and doc numbers.</summary>
    private static bool IsPlausiblePartNumber(string token)
    {
        if (token.Length is < 4 or > 30)
        {
            return false;
        }

        var letters = token.Count(char.IsLetter);
        var digits = token.Count(char.IsDigit);
        return letters >= 2 && digits >= 2
               && !NoisePrefix().IsMatch(token)
               && !PinName().IsMatch(token)
               && !PackageName().IsMatch(token)
               && !StDocNumber().IsMatch(token)
               && !VersionToken().IsMatch(token);
    }

    private static string SuggestFamily(
        string partNumber, string? manufacturer, IEnumerable<(string Manufacturer, string Family)> knownFamilies)
    {
        var existing = knownFamilies
            .Where(f => (manufacturer is null || f.Manufacturer.Equals(manufacturer, StringComparison.OrdinalIgnoreCase)) &&
                        partNumber.StartsWith(f.Family, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.Family.Length)
            .Select(f => f.Family)
            .FirstOrDefault();
        if (existing is not null)
        {
            return existing;
        }

        // STM32F407VGT6 → STM32F4, GD32F303CCT6 → GD32F3
        var series = SeriesPrefix().Match(partNumber);
        if (series.Success)
        {
            return series.Value;
        }

        // Rd-03D → Rd-03, ESP32-S3 → ESP32, ATmega328P → ATmega328
        var lead = UpToFirstNumber().Match(partNumber);
        return lead.Success ? lead.Value : partNumber;
    }

    private static DocumentType? DetectType(string text)
    {
        var lower = text.ToLowerInvariant();
        return TypeKeywords
            .Select(k => (k.Type, Index: lower.IndexOf(k.Keyword, StringComparison.Ordinal)))
            .Where(k => k.Index >= 0)
            .OrderBy(k => k.Index)
            .Select(k => (DocumentType?)k.Type)
            .FirstOrDefault();
    }

    private static string? DetectDocNumber(string text)
    {
        var labelled = LabelledDocNumber().Match(text);
        if (labelled.Success)
        {
            return labelled.Groups[1].Value;
        }

        var st = StDocNumberInText().Match(text);
        return st.Success ? st.Value : null;
    }

    private static string? DetectRevision(string text)
    {
        var labelled = LabelledRevision().Match(text);
        if (labelled.Success)
        {
            var value = labelled.Groups["value"].Value.TrimStart('v', 'V');
            return labelled.Groups["label"].Value.StartsWith("rev", StringComparison.OrdinalIgnoreCase)
                ? $"Rev {value}"
                : $"V{value}";
        }

        var bare = BareVersion().Match(text);
        return bare.Success ? $"V{bare.Groups[1].Value}" : null;
    }

    private static int CountWord(string text, string word) =>
        Regex.Matches(text, $@"(?<![A-Za-z0-9]){Regex.Escape(word)}(?![A-Za-z0-9])", RegexOptions.IgnoreCase).Count;

    private static string? Collapse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return null;
        }

        var collapsed = Whitespace().Replace(s, " ").Trim();
        if (collapsed.Length < 4)
        {
            return null;
        }

        return collapsed.Length > 300 ? collapsed[..300] : collapsed;
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9\-])[A-Za-z][A-Za-z0-9]*(?:-[A-Za-z0-9]+)*(?![A-Za-z0-9\-])")]
    private static partial Regex Token();

    [GeneratedRegex(@"^(?:GPIO|ADC|DAC|PWM|UART|USART|LPUART|SPI|I2C|I2S|TIM|CAN|FDCAN|USB|SDIO|SDMMC|QSPI|OSPI|JTAG|SWD|AIN|VDD|VDDA|VSS|VCC|GND|DDR|LPDDR|PCIE|SATA|HDMI|MIPI|ETH|CLK|OSC|XTAL|LED|EXTI|DMA|IRQ|INT|RTC|LDO|BOOT|RST|RS|ISO|IEC|IEEE|EN|JESD|AEC|ANSI|IPC|IP|RFC|FCC|CE|FIG|FIGURE|TABLE|SECTION|PAGE|REV|REVISION|VER|VERSION|STEP|NOTE|BIT|BITS|BYTE|REG|ADDR|SHA|AES|RSA|CRC|ECC|HMAC|PLL|HSE|HSI|LSE|LSI|AHB|APB)-?\d", RegexOptions.IgnoreCase)]
    private static partial Regex NoisePrefix();

    [GeneratedRegex(@"^P[A-K]\d{1,2}$")]
    private static partial Regex PinName();

    [GeneratedRegex(@"^(?:LQFP|TQFP|QFP|QFN|UFQFPN|VFQFPN|WLCSP|BGA|LFBGA|TFBGA|UFBGA|SOIC|SOP|SSOP|TSSOP|MSOP|SOT|DFN|WSON|SON|LGA|PDIP|DIP|TO)-?\d", RegexOptions.IgnoreCase)]
    private static partial Regex PackageName();

    [GeneratedRegex(@"^(?:DS|RM|AN|ES|PM|UM|TN)\d{3,6}$")]
    private static partial Regex StDocNumber();

    [GeneratedRegex(@"\b(?:DS|RM|AN|ES|PM|UM|TN)\d{3,6}\b")]
    private static partial Regex StDocNumberInText();

    [GeneratedRegex(@"^[Vv]\d+$")]
    private static partial Regex VersionToken();

    [GeneratedRegex(@"^[A-Za-z]+\d+[A-Za-z]\d")]
    private static partial Regex SeriesPrefix();

    [GeneratedRegex(@"^.*?\d+")]
    private static partial Regex UpToFirstNumber();

    [GeneratedRegex(@"(?:Document|Doc\.?|Literature)\s*(?:number|No\.?|#)\s*[:#]?\s*([A-Z0-9][A-Z0-9\-_.]{3,30})", RegexOptions.IgnoreCase)]
    private static partial Regex LabelledDocNumber();

    [GeneratedRegex(@"\b(?<label>Rev(?:ision)?\.?|Version|Ver\.?)\s*:?\s*(?<value>[Vv]?\d+(?:\.\d+){0,3}[A-Za-z]?)(?![A-Za-z0-9.])", RegexOptions.IgnoreCase)]
    private static partial Regex LabelledRevision();

    [GeneratedRegex(@"(?<![A-Za-z0-9.])[Vv](\d+\.\d+(?:\.\d+){0,2})(?![A-Za-z0-9.])")]
    private static partial Regex BareVersion();

    [GeneratedRegex(@"(?:©|\(c\)|Copyright)\s*(?:©\s*)?(?:\d{4}\s*(?:[-–]\s*\d{4}\s*)?)?(?<name>[A-Z][A-Za-z0-9&\-. ]{1,60}?)\s*,?\s*(?:Co\.,?\s*Ltd|Inc\.?|Ltd\.?|GmbH|AG|Corporation|Corp\.?|LLC|B\.V\.|N\.V\.|plc)\b")]
    private static partial Regex CopyrightCompany();

    [GeneratedRegex(@"\.(?:docx?|pdf|indd|txt)$", RegexOptions.IgnoreCase)]
    private static partial Regex FileNameLike();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
